using Microsoft.VisualStudio.TestTools.UnitTesting;
using Moyu.Cdr.Host.NativePanels;

namespace Moyu.Cdr.Tests
{
    [TestClass]
    public sealed class RetiredNativeToolTests
    {
        [TestMethod]
        public void SmartTranslateKeyIsRetired()
        {
            // 旧配置、旧 WebUI 命令仍可能带 smartTranslate；必须被统一入口拒绝，
            // 否则会退化成 PlaceholderToolPanel 或重新创建已下线的面板。
            Assert.IsTrue(NativeToolWindowManager.IsRetiredTool(NativeToolWindowManager.SmartTranslate));
        }

        [TestMethod]
        public void CenterToolIsNotRetired()
        {
            Assert.IsFalse(NativeToolWindowManager.IsRetiredTool(NativeToolWindowManager.CenterObjects));
        }
    }
}
