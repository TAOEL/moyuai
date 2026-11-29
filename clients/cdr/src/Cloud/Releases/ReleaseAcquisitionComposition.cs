using System;

namespace Moyu.Cdr.Cloud.Releases
{
    /*
     * T4-08 卡 2 补充：正式组合根需要的“真实 HTTP 装配”。
     *
     * 卡 1/卡 2 的实现都只被测试引用，生产入口留到卡 3 接线。这里先把
     * “用真实 HTTP 源 + 真实下载器 + 真实 Authenticode”这一套组装固化成
     * 唯一入口，避免卡 3 接线时有人图省事塞回手写清单或假下载器。
     */
    public static class ReleaseAcquisitionComposition
    {
        public static ReleasePackageAcquisitionService CreateHttpAcquisition(
            string releaseBaseUrl,
            ReleaseRootTrust rootTrust = null,
            bool allowInsecureLocalhost = false,
            int feedTimeoutMilliseconds = 15000,
            int downloadTimeoutMilliseconds = 60000)
        {
            if (string.IsNullOrWhiteSpace(releaseBaseUrl))
            {
                throw new ArgumentException("Release base URL is required", "releaseBaseUrl");
            }
            // 根信任默认取随程序发布的 release-root-keys.json（当前为空 = 全部拒绝）。
            var trust = rootTrust ?? ReleaseRootTrust.LoadDefault();

            var feed = new HttpReleaseFeedSource(
                releaseBaseUrl,
                feedTimeoutMilliseconds,
                allowInsecureLocalhost);
            var manifests = new HttpReleaseManifestSource(
                releaseBaseUrl,
                feedTimeoutMilliseconds,
                allowInsecureLocalhost);
            var downloader = new ReleaseDownloader(
                new HttpReleaseArtifactSource(downloadTimeoutMilliseconds, allowInsecureLocalhost),
                3,
                64 * 1024,
                allowInsecureLocalhost);
            var trustStore = new ReleaseTrustStore(trust);
            var verifier = new ReleaseIntegrityVerifier(trustStore, new WinVerifyTrustAuthenticodeVerifier());
            return new ReleasePackageAcquisitionService(feed, manifests, trustStore, downloader, verifier);
        }
    }
}
