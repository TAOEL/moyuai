using Microsoft.VisualStudio.TestTools.UnitTesting;
using Moyu.Cdr.Cloud.Releases;

namespace Moyu.Cdr.Tests
{
    // T4-09/外链发布：网盘下载地址必须是 https 且命中白名单；
    // 站内内容寻址路径必须继续可用（旧发布记录不能因这次改动失效）。
    [TestClass]
    public sealed class ReleaseExternalDownloadPathTests
    {
        [TestMethod]
        public void DownloadPath_ContentAddressedPath_IsAccepted()
        {
            var path = "/releases/artifacts/sha256/" + new string('a', 64) + "/Moyu.Cdr-0.1.5.zip";
            Assert.AreEqual(path, ReleaseJson.DownloadPath(path, "RELEASE_METADATA_INVALID", "packageDownloadPath"));
        }

        [TestMethod]
        public void DownloadPath_BaiduPanHttps_IsAccepted()
        {
            const string url = "https://pan.baidu.com/s/1MoyuDemoLink";
            Assert.AreEqual(url, ReleaseJson.DownloadPath(url, "RELEASE_METADATA_INVALID", "packageDownloadPath"));
        }

        [TestMethod]
        public void DownloadPath_NonAllowlistedHost_IsRejected()
        {
            Assert.ThrowsException<ReleaseContractException>(() => ReleaseJson.DownloadPath(
                "https://evil.example.com/Moyu.Cdr-0.1.5.zip",
                "RELEASE_METADATA_INVALID",
                "packageDownloadPath"));
        }

        [TestMethod]
        public void DownloadPath_PlainHttp_IsRejected()
        {
            Assert.ThrowsException<ReleaseContractException>(() => ReleaseJson.DownloadPath(
                "http://pan.baidu.com/s/1MoyuDemoLink",
                "RELEASE_METADATA_INVALID",
                "packageDownloadPath"));
        }

        [TestMethod]
        public void DownloadPath_LookalikeHost_IsRejected()
        {
            // pan.baidu.com.evil.com 不能因为“包含白名单字符串”被放行。
            Assert.ThrowsException<ReleaseContractException>(() => ReleaseJson.DownloadPath(
                "https://pan.baidu.com.evil.com/s/1MoyuDemoLink",
                "RELEASE_METADATA_INVALID",
                "packageDownloadPath"));
        }
    }
}
