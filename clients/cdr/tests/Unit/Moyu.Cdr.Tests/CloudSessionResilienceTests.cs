using System;
using System.IO;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Moyu.Cdr.Cloud;

namespace Moyu.Cdr.Tests
{
    // G3-02 阻塞 1：没有 session.dat、文件损坏、文件有效三种状态都必须走明确分支，
    // 不能再让 EnsureOnlineAccess 在 _state == null 时抛 NullReferenceException。
    [TestClass]
    public sealed class CloudSessionResilienceTests
    {
        private string _tempRoot = string.Empty;

        [TestInitialize]
        public void SetUp()
        {
            _tempRoot = Path.Combine(
                Path.GetTempPath(),
                "moyu-cdr-cloud-session-tests",
                Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_tempRoot);
        }

        [TestCleanup]
        public void TearDown()
        {
            if (Directory.Exists(_tempRoot))
            {
                // 只清本用例自己创建的临时目录，不碰用户真实会话文件。
                Directory.Delete(_tempRoot, true);
            }
        }

        [TestMethod]
        public void MissingSessionFailsClosedWithUnauthorized()
        {
            var service = CreateService(Path.Combine(_tempRoot, "session.dat"));

            Assert.IsFalse(service.HasSession, "没有 session.dat 时不应被当成已登录。");
            var exception = Assert.ThrowsException<CloudApiException>(
                () => service.EnsureOnlineAccess("core.app"));

            Assert.AreEqual("UNAUTHORIZED", exception.Code);
            Assert.AreEqual(401, exception.StatusCode);
        }

        [TestMethod]
        public void CorruptedSessionIsTreatedAsNoSession()
        {
            var sessionPath = Path.Combine(_tempRoot, "session.dat");
            File.WriteAllBytes(sessionPath, new byte[] { 0x01, 0x02, 0x03, 0x04, 0x05 });

            var store = new CloudSessionStore(sessionPath);
            Assert.IsNull(store.Load(), "损坏的 DPAPI 文件必须按无会话处理，不能把异常抛到构造期。");

            var service = CreateService(sessionPath);
            Assert.IsFalse(service.HasSession);
            var exception = Assert.ThrowsException<CloudApiException>(
                () => service.EnsureOnlineAccess("core.app"));
            Assert.AreEqual("UNAUTHORIZED", exception.Code);
        }

        [TestMethod]
        public void ValidSessionIsLoadedAndReportedAsLoggedIn()
        {
            var sessionPath = Path.Combine(_tempRoot, "session.dat");
            var store = new CloudSessionStore(sessionPath);
            store.Save(new CloudSessionState
            {
                AccessToken = "access-token",
                RefreshToken = "refresh-token",
                Email = "user@example.com",
                AccessExpiresAt = DateTime.UtcNow.AddHours(1),
                RefreshExpiresAt = DateTime.UtcNow.AddDays(1)
            });

            var service = CreateService(sessionPath);
            var status = service.GetStatus();

            Assert.IsTrue(service.HasSession, "有效会话必须继续被识别为已登录。");
            Assert.IsTrue(status.LoggedIn);
            Assert.AreEqual("user@example.com", status.Email);
        }

        [TestMethod]
        public void ClearLocalSessionRestoresUnauthorizedState()
        {
            var sessionPath = Path.Combine(_tempRoot, "session.dat");
            var store = new CloudSessionStore(sessionPath);
            store.Save(new CloudSessionState
            {
                AccessToken = "access-token",
                RefreshToken = "refresh-token",
                Email = "user@example.com",
                AccessExpiresAt = DateTime.UtcNow.AddHours(1),
                RefreshExpiresAt = DateTime.UtcNow.AddDays(1)
            });

            var service = CreateService(sessionPath);
            Assert.IsTrue(service.HasSession);

            // 退出登录后必须立刻回到未登录，后续受保护命令继续被门禁拦住。
            service.ClearLocalSession();

            Assert.IsFalse(service.HasSession, "清除会话后不应再被当成已登录。");
            var exception = Assert.ThrowsException<CloudApiException>(
                () => service.EnsureOnlineAccess("core.app"));
            Assert.AreEqual("UNAUTHORIZED", exception.Code);
        }

        private static CloudLicenseService CreateService(string sessionPath)
        {
            // 用不可达端口，确保任何漏到网络层的分支都会快速失败而不是误连真实服务。
            return new CloudLicenseService(
                "http://127.0.0.1:1",
                CloudLicenseService.DefaultProductId,
                "0.1.0",
                sessionStore: new CloudSessionStore(sessionPath));
        }
    }
}
