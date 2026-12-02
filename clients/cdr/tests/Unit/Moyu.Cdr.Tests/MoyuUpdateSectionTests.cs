using System;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Moyu.Cdr.Cloud.Releases;
using Moyu.Cdr.Host.NativePanels.Components;

namespace Moyu.Cdr.Tests
{
    // Dock 面板“关于/检查更新”区块的纯逻辑测试：
    // 不构造 WPF 控件，只验证“结果→文案”和“下载路径→URL”这两条容易写错的映射。
    [TestClass]
    public sealed class MoyuUpdateSectionTests
    {
        [TestMethod]
        public void DescribeResult_UpToDate_MentionsLatestVersion()
        {
            var text = MoyuUpdateSection.DescribeResult(Result(ReleaseUpdateStatus.UpToDate, "0.1.1", "0.1.1"));
            StringAssert.Contains(text, "已是最新");
            StringAssert.Contains(text, "0.1.1");
        }

        [TestMethod]
        public void DescribeResult_Available_PointsToDownloadPage()
        {
            var text = MoyuUpdateSection.DescribeResult(Result(ReleaseUpdateStatus.Available, "0.1.0", "0.1.1"));
            StringAssert.Contains(text, "发现新版本 0.1.1");
            StringAssert.Contains(text, "打开下载页");
        }

        [TestMethod]
        public void DescribeResult_Mandatory_WarnsToInstall()
        {
            var text = MoyuUpdateSection.DescribeResult(Result(ReleaseUpdateStatus.Mandatory, "0.1.0", "0.2.0"));
            StringAssert.Contains(text, "必须安装");
        }

        [TestMethod]
        public void DescribeResult_Incompatible_UsesServerMessage()
        {
            var result = Result(ReleaseUpdateStatus.Incompatible, "0.1.0", null);
            result.Message = "当前 Host 版本不满足该发布通道的兼容要求。";
            Assert.AreEqual("当前 Host 版本不满足该发布通道的兼容要求。", MoyuUpdateSection.DescribeResult(result));
        }

        [TestMethod]
        public void ResolveDownloadUrl_JoinsRelativePath()
        {
            var url = MoyuUpdateSection.ResolveDownloadUrl(
                "http://127.0.0.1:3000",
                "/releases/artifacts/sha256/abc/Moyu.Cdr-0.1.1.zip");
            Assert.AreEqual(
                "http://127.0.0.1:3000/releases/artifacts/sha256/abc/Moyu.Cdr-0.1.1.zip",
                url);
        }

        [TestMethod]
        public void ResolveDownloadUrl_KeepsAbsoluteUrl()
        {
            var url = MoyuUpdateSection.ResolveDownloadUrl(
                "https://release.example.com",
                "https://cdn.example.com/Moyu.Cdr-0.1.1.zip");
            Assert.AreEqual("https://cdn.example.com/Moyu.Cdr-0.1.1.zip", url);
        }

        [TestMethod]
        public void ResolveDownloadUrl_RejectsEmptyPath()
        {
            Assert.IsNull(MoyuUpdateSection.ResolveDownloadUrl("http://127.0.0.1:3000", null));
            Assert.IsNull(MoyuUpdateSection.ResolveDownloadUrl("http://127.0.0.1:3000", "   "));
        }

        [TestMethod]
        public void ReadVersionText_ReturnsThreeNumericSegments()
        {
            var text = MoyuUpdateSection.ReadVersionText();
            Assert.IsTrue(
                System.Text.RegularExpressions.Regex.IsMatch(text, @"^\d+\.\d+\.\d+$"),
                "版本文案必须是 x.y.z，实际为 " + text);
        }

        private static ReleaseUpdateCheck Result(ReleaseUpdateStatus status, string current, string? latest)
        {
            return new ReleaseUpdateCheck
            {
                Status = status,
                CurrentVersion = current,
                CurrentHostVersion = current,
                LatestVersion = latest,
                CheckedAt = DateTime.UtcNow
            };
        }
    }
}
