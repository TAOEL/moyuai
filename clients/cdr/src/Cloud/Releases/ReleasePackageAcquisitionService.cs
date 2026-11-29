using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading;

namespace Moyu.Cdr.Cloud.Releases
{
    public sealed class ReleasePackageAcquisitionResult
    {
        public string PackagePath { get; set; }
        public ReleaseMetadataV1 Metadata { get; set; }
        public PackageManifestV1 Manifest { get; set; }
        public AuthenticodeCheck Authenticode { get; set; }
    }

    /*
     * T4-08 卡 2 编排层：keyring 根验签 → 按签名 Metadata 的 packageManifestSha256
     * 拉取清单 sidecar → 下载到不可执行 partial → 大小/SHA/清单签名与绑定/
     * Authenticode 全部通过后，才把 .exe 交给上层。并发重复下载直接拒绝。
     *
     * 注意：调用方不能再传入 manifest JSON。清单原文只能来自服务端 sidecar，
     * 否则“验签”就变成验证调用方自己给的数据，等于没有绑定发布方。
     */
    public sealed class ReleasePackageAcquisitionService
    {
        private static readonly UTF8Encoding StrictUtf8 = new UTF8Encoding(false, true);

        private readonly IReleaseFeedSource _feedSource;
        private readonly IReleaseManifestSource _manifestSource;
        private readonly ReleaseTrustStore _trustStore;
        private readonly ReleaseDownloader _downloader;
        private readonly ReleaseIntegrityVerifier _verifier;
        private readonly SemaphoreSlim _gate = new SemaphoreSlim(1, 1);

        public ReleasePackageAcquisitionService(
            IReleaseFeedSource feedSource,
            IReleaseManifestSource manifestSource,
            ReleaseTrustStore trustStore,
            ReleaseDownloader downloader,
            ReleaseIntegrityVerifier verifier)
        {
            if (feedSource == null) throw new ArgumentNullException("feedSource");
            if (manifestSource == null) throw new ArgumentNullException("manifestSource");
            if (trustStore == null) throw new ArgumentNullException("trustStore");
            if (downloader == null) throw new ArgumentNullException("downloader");
            if (verifier == null) throw new ArgumentNullException("verifier");
            _feedSource = feedSource;
            _manifestSource = manifestSource;
            _trustStore = trustStore;
            _downloader = downloader;
            _verifier = verifier;
        }

        public ReleasePackageAcquisitionResult Acquire(
            Uri baseUri,
            ReleaseMetadataV1 metadata,
            string targetDirectory,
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

                // 清单必须在下载前拿到：先确认“这个包到底该包含什么”，
                // 再决定要不要花带宽下载；拿不到就不进入下载阶段。
                cancellationToken.ThrowIfCancellationRequested();
                var manifestJson = FetchManifestJson(metadata, cancellationToken);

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

        private string FetchManifestJson(ReleaseMetadataV1 metadata, CancellationToken cancellationToken)
        {
            if (string.IsNullOrWhiteSpace(metadata.PackageManifestSha256))
            {
                // stable/beta 的 Metadata 一定带摘要；缺失说明上游契约被改坏，不能降级放行。
                throw new ReleaseContractException(
                    "RELEASE_MANIFEST_REQUIRED",
                    "release metadata does not declare a package manifest digest");
            }
            cancellationToken.ThrowIfCancellationRequested();
            byte[] bytes;
            try
            {
                bytes = _manifestSource.FetchManifest(metadata.PackageManifestSha256);
            }
            catch (ReleaseManifestSourceException exception)
            {
                // 统一成验签契约错误：调用方只需要处理一类错误，错误码原样保留。
                throw new ReleaseContractException(exception.Code, exception.Message);
            }
            cancellationToken.ThrowIfCancellationRequested();
            if (bytes == null || bytes.Length == 0)
            {
                throw new ReleaseContractException(
                    "RELEASE_MANIFEST_EMPTY",
                    "package manifest response is empty");
            }
            try
            {
                // 严格 UTF-8：非法字节直接失败，不允许被替换字符悄悄改写清单内容。
                return StrictUtf8.GetString(bytes);
            }
            catch (ArgumentException exception)
            {
                throw new ReleaseContractException(
                    "RELEASE_MANIFEST_ENCODING_INVALID",
                    "package manifest is not valid UTF-8: " + exception.Message);
            }
        }
    }
}
