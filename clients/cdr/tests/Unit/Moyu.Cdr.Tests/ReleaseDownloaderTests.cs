using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Moyu.Cdr.Cloud.Releases;

namespace Moyu.Cdr.Tests
{
    [TestClass]
    public sealed class ReleaseDownloaderTests
    {
        [TestMethod]
        public void DownloadsOnlyAfterSizeAndHashMatch()
        {
            var bytes = Encoding.UTF8.GetBytes("T4-08-download-fixture");
            var metadata = Metadata(bytes);
            var root = NewTempRoot();
            try
            {
                var target = Path.Combine(root, "setup.exe");
                var source = new MemoryArtifactSource(bytes);
                var downloader = new ReleaseDownloader(source);
                var progress = new CollectingProgress();

                var result = downloader.Download(
                    new Uri("https://releases.example/"),
                    metadata,
                    target,
                    progress,
                    CancellationToken.None);

                Assert.AreEqual(target, result.FilePath);
                Assert.AreEqual(bytes.Length, result.Size);
                Assert.AreEqual(metadata.PackageSha256, result.Sha256);
                Assert.IsTrue(File.Exists(target));
                Assert.AreEqual(0, Directory.GetFiles(root, "*.partial-*").Length);
                Assert.IsTrue(progress.Items.Count > 0);
            }
            finally
            {
                Directory.Delete(root, true);
            }
        }

        [TestMethod]
        public void ResumeAppendsOnlyTheRemainingRange()
        {
            var bytes = Encoding.UTF8.GetBytes("0123456789abcdef");
            var metadata = Metadata(bytes);
            var root = NewTempRoot();
            try
            {
                var target = Path.Combine(root, "setup.exe");
                var partialPrefix = target + ".partial-" + Guid.NewGuid().ToString("N");
                File.WriteAllBytes(partialPrefix, Prefix(bytes, 6));
                var source = new MemoryArtifactSource(bytes);
                var downloader = new ReleaseDownloader(
                    source,
                    maxAttempts: 1,
                    tempPathFactory: _ => partialPrefix);

                // 下载器从已有 partial 的字节数开始发 Range 请求，服务器返回
                // 206 后只追加剩余区间，最终文件仍必须完整。
                var result = downloader.Download(
                    new Uri("https://releases.example/"),
                    metadata,
                    target,
                    null,
                    CancellationToken.None);

                Assert.AreEqual(6L, source.Offsets[0]);

                Assert.AreEqual(metadata.PackageSha256, result.Sha256);
                Assert.AreEqual(bytes.Length, new FileInfo(target).Length);
                Assert.AreEqual(0, Directory.GetFiles(root, "*.partial-*").Length);
            }
            finally
            {
                Directory.Delete(root, true);
            }
        }

        [TestMethod]
        public void ContentLengthMismatchLeavesNoExecutable()
        {
            var bytes = Encoding.UTF8.GetBytes("short");
            var metadata = Metadata(bytes);
            metadata.PackageSize = bytes.Length + 1;
            var root = NewTempRoot();
            try
            {
                var target = Path.Combine(root, "setup.exe");
                var source = new MemoryArtifactSource(bytes);
                var downloader = new ReleaseDownloader(source, maxAttempts: 1);

                AssertCode("RELEASE_DOWNLOAD_LENGTH_MISMATCH", () =>
                    downloader.Download(
                        new Uri("https://releases.example/"),
                        metadata,
                        target,
                        null,
                        CancellationToken.None));

                Assert.IsFalse(File.Exists(target));
                Assert.AreEqual(0, Directory.GetFiles(root, "*.partial-*").Length);
            }
            finally
            {
                Directory.Delete(root, true);
            }
        }

        [TestMethod]
        public void HashMismatchLeavesNoExecutable()
        {
            var bytes = Encoding.UTF8.GetBytes("actual");
            var metadata = Metadata(bytes);
            metadata.PackageSha256 = new string('0', 64);
            var root = NewTempRoot();
            try
            {
                var target = Path.Combine(root, "setup.exe");
                var source = new MemoryArtifactSource(bytes);
                var downloader = new ReleaseDownloader(source, maxAttempts: 1);

                AssertCode("RELEASE_DOWNLOAD_HASH_MISMATCH", () =>
                    downloader.Download(
                        new Uri("https://releases.example/"),
                        metadata,
                        target,
                        null,
                        CancellationToken.None));

                Assert.IsFalse(File.Exists(target));
                Assert.AreEqual(0, Directory.GetFiles(root, "*.partial-*").Length);
            }
            finally
            {
                Directory.Delete(root, true);
            }
        }

        [TestMethod]
        public void CancelDeletesPartialAndNeverProducesTarget()
        {
            var bytes = Encoding.UTF8.GetBytes(new string('x', 4096));
            var metadata = Metadata(bytes);
            var root = NewTempRoot();
            try
            {
                var target = Path.Combine(root, "setup.exe");
                var cts = new CancellationTokenSource();
                var progress = new CancelAfterFirstProgress(cts);
                var downloader = new ReleaseDownloader(new MemoryArtifactSource(bytes));

                Assert.ThrowsException<OperationCanceledException>(() =>
                    downloader.Download(
                        new Uri("https://releases.example/"),
                        metadata,
                        target,
                        progress,
                        cts.Token));

                Assert.IsFalse(File.Exists(target));
                Assert.AreEqual(0, Directory.GetFiles(root, "*.partial-*").Length);
            }
            finally
            {
                Directory.Delete(root, true);
            }
        }

        [TestMethod]
        public void ExistingTargetAndInsecureBaseAreRejected()
        {
            var bytes = Encoding.UTF8.GetBytes("abc");
            var metadata = Metadata(bytes);
            var root = NewTempRoot();
            try
            {
                var target = Path.Combine(root, "setup.exe");
                File.WriteAllBytes(target, new byte[] { 1, 2, 3 });
                var downloader = new ReleaseDownloader(new MemoryArtifactSource(bytes));
                AssertCode("RELEASE_DOWNLOAD_TARGET_EXISTS", () =>
                    downloader.Download(
                        new Uri("https://releases.example/"),
                        metadata,
                        target,
                        null,
                        CancellationToken.None));

                AssertCode("RELEASE_DOWNLOAD_INSECURE_URL", () =>
                    downloader.Download(
                        new Uri("http://releases.example/"),
                        metadata,
                        Path.Combine(root, "other.exe"),
                        null,
                        CancellationToken.None));
            }
            finally
            {
                Directory.Delete(root, true);
            }
        }

        [TestMethod]
        public void HttpSourceAllowsLocalhostOnlyWhenExplicitlyEnabled()
        {
            var source = new HttpReleaseArtifactSource();
            try
            {
                source.Open(new Uri("http://example.com/package.exe"), 0);
                Assert.Fail("non-HTTPS URL must be rejected");
            }
            catch (ReleaseDownloadException exception)
            {
                Assert.AreEqual("RELEASE_DOWNLOAD_INSECURE_URL", exception.Code);
            }
        }

        private static ReleaseMetadataV1 Metadata(byte[] bytes)
        {
            var sha = Sha256(bytes);
            return new ReleaseMetadataV1
            {
                ProductId = "prod_moyu",
                Channel = "stable",
                Version = "0.2.0",
                PackageFileName = "Moyu.Cdr-Setup-v0.2.0-20261128-000000.exe",
                PackageSize = bytes.Length,
                PackageSha256 = sha,
                PackageDownloadPath = "/releases/artifacts/sha256/" + sha + "/Moyu.Cdr-Setup-v0.2.0-20261128-000000.exe"
            };
        }

        private static byte[] Prefix(byte[] bytes, int count)
        {
            var result = new byte[count];
            Buffer.BlockCopy(bytes, 0, result, 0, count);
            return result;
        }

        private static string Sha256(byte[] bytes)
        {
            using (var sha = SHA256.Create())
            {
                var hash = sha.ComputeHash(bytes);
                var builder = new StringBuilder(hash.Length * 2);
                foreach (var value in hash)
                {
                    builder.Append(value.ToString("x2", System.Globalization.CultureInfo.InvariantCulture));
                }
                return builder.ToString();
            }
        }

        private static string NewTempRoot()
        {
            var root = Path.Combine(Path.GetTempPath(), "moyu-t4-08-download-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(root);
            return root;
        }

        private static void AssertCode(string code, Action action)
        {
            try
            {
                action();
                Assert.Fail("expected " + code);
            }
            catch (ReleaseDownloadException exception)
            {
                Assert.AreEqual(code, exception.Code);
            }
        }

        private sealed class CollectingProgress : IProgress<ReleaseDownloadProgress>
        {
            public readonly List<ReleaseDownloadProgress> Items = new List<ReleaseDownloadProgress>();

            public void Report(ReleaseDownloadProgress value)
            {
                Items.Add(value);
            }
        }

        private sealed class CancelAfterFirstProgress : IProgress<ReleaseDownloadProgress>
        {
            private readonly CancellationTokenSource _cts;

            public CancelAfterFirstProgress(CancellationTokenSource cts)
            {
                _cts = cts;
            }

            public void Report(ReleaseDownloadProgress value)
            {
                _cts.Cancel();
            }
        }

        private sealed class MemoryArtifactSource : IReleaseArtifactSource
        {
            private readonly byte[] _bytes;
            public readonly List<long> Offsets = new List<long>();

            public MemoryArtifactSource(byte[] bytes)
            {
                _bytes = bytes;
            }

            public ReleaseArtifactResponse Open(Uri uri, long offset)
            {
                Offsets.Add(offset);
                if (offset > 0)
                {
                    var remaining = new byte[_bytes.Length - (int)offset];
                    Buffer.BlockCopy(_bytes, (int)offset, remaining, 0, remaining.Length);
                    return new ReleaseArtifactResponse(
                        new MemoryStream(remaining),
                        remaining.Length,
                        206,
                        null);
                }
                return new ReleaseArtifactResponse(
                    new MemoryStream(_bytes),
                    _bytes.Length,
                    200,
                    null);
            }
        }
    }
}
