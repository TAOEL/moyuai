using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace Moyu.Cdr.Cloud.Releases
{
    public sealed class ReleasePackageAcquisitionResult
    {
        public string PackagePath { get; set; }
        public ReleaseMetadataV1 Metadata { get; set; }
        public PackageManifestV1 Manifest { get; set; }
        public AuthenticodeCheck Authenticode { get; set; }
    }

    // T4-08 卡 2 编排层：keyring 根验签 → 下载到不可执行 partial → 大小/SHA/
    // 清单/Authenticode 全部通过后，才把 .exe 交给上层。并发重复下载直接拒绝。
    public sealed class ReleasePackageAcquisitionService
    {
        private readonly IReleaseFeedSource _feedSource;
        private readonly ReleaseTrustStore _trustStore;
        private readonly ReleaseDownloader _downloader;
        private readonly ReleaseIntegrityVerifier _verifier;
        private readonly SemaphoreSlim _gate = new SemaphoreSlim(1, 1);

        public ReleasePackageAcquisitionService(
            IReleaseFeedSource feedSource,
            ReleaseTrustStore trustStore,
            ReleaseDownloader downloader,
            ReleaseIntegrityVerifier verifier)
        {
            if (feedSource == null) throw new ArgumentNullException("feedSource");
            if (trustStore == null) throw new ArgumentNullException("trustStore");
            if (downloader == null) throw new ArgumentNullException("downloader");
            if (verifier == null) throw new ArgumentNullException("verifier");
            _feedSource = feedSource;
            _trustStore = trustStore;
            _downloader = downloader;
            _verifier = verifier;
        }

        public ReleasePackageAcquisitionResult Acquire(
            Uri baseUri,
            ReleaseMetadataV1 metadata,
            string targetDirectory,
            string manifestJson,
            AuthenticodePolicy authenticodePolicy,
            IList<string> allowedSignerThumbprints,
            IProgress<ReleaseDownloadProgress> progress,
            CancellationToken cancellationToken)
        {
            if (metadata == null) throw new ArgumentNullException("metadata");
            if (string.IsNullOrWhiteSpace(targetDirectory))
            {
                throw new ArgumentException("target directory is required", "targetDirectory");
            }
            if (!_gate.Wait(0))
            {
                throw new ReleaseDownloadException(
                    "RELEASE_DOWNLOAD_BUSY",
                    "another release download is already running",
                    null);
            }
            var target = string.Empty;
            try
            {
                var keyring = _trustStore.LoadAndVerify(_feedSource.FetchKeyring());
                var directory = Path.GetFullPath(targetDirectory);
                Directory.CreateDirectory(directory);
                // 包名只能作为单层文件名使用，不能借 .. 或分隔符改写落盘位置。
                if (!string.Equals(
                    Path.GetFileName(metadata.PackageFileName),
                    metadata.PackageFileName,
                    StringComparison.Ordinal))
                {
                    throw new ReleaseDownloadException(
                        "RELEASE_DOWNLOAD_TARGET_INVALID",
                        "package file name must not contain a directory separator",
                        null);
                }
                target = Path.Combine(directory, metadata.PackageFileName);

                _downloader.Download(baseUri, metadata, target, progress, cancellationToken);
                var verified = _verifier.VerifyPackage(
                    metadata,
                    keyring,
                    target,
                    manifestJson,
                    true,
                    authenticodePolicy,
                    allowedSignerThumbprints);
                return new ReleasePackageAcquisitionResult
                {
                    PackagePath = verified.PackagePath,
                    Metadata = metadata,
                    Manifest = verified.Manifest,
                    Authenticode = verified.Authenticode
                };
            }
            catch (Exception)
            {
                // 验证未通过或取消时不能留下可执行文件；调用方只能重试。
                if (target.Length > 0 && File.Exists(target))
                {
                    try
                    {
                        File.Delete(target);
                    }
                    catch (IOException)
                    {
                    }
                    catch (UnauthorizedAccessException)
                    {
                    }
                }
                throw;
            }
            finally
            {
                _gate.Release();
            }
        }
    }
}
