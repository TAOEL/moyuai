using Microsoft.VisualStudio.TestTools.UnitTesting;
using Moyu.Cdr.Shared;

namespace Moyu.Cdr.Tests
{
    [TestClass]
    public sealed class RuntimeStateMapperTests
    {
        [TestMethod]
        public void FromExecutionResultMapsSuccessToSuccess()
        {
            var result = RuntimeStateMapper.FromExecutionResult(true, null);

            Assert.AreEqual(RuntimeState.Success, result.State);
            Assert.AreEqual("完成", result.Message);
            Assert.IsTrue(result.IsTerminal);
        }

        [TestMethod]
        public void FromExecutionResultMapsNoDocument()
        {
            var result = RuntimeStateMapper.FromExecutionResult(false, ErrorCodes.NoDocument);

            Assert.AreEqual(RuntimeState.NoDocument, result.State);
            Assert.AreEqual("当前没有打开的 CorelDRAW 文档", result.Message);
            Assert.AreEqual(ErrorCodes.NoDocument, result.ErrorCode);
        }

        [TestMethod]
        public void FromExecutionResultMapsEmptyDocument()
        {
            var result = RuntimeStateMapper.FromExecutionResult(false, ErrorCodes.EmptyDocument);

            Assert.AreEqual(RuntimeState.EmptyDocument, result.State);
            Assert.AreEqual("当前文档没有内容对象", result.Message);
            Assert.AreEqual(ErrorCodes.EmptyDocument, result.ErrorCode);
        }

        [TestMethod]
        public void FromExecutionResultMapsEmptySelection()
        {
            var result = RuntimeStateMapper.FromExecutionResult(false, ErrorCodes.EmptySelection);

            Assert.AreEqual(RuntimeState.NoSelection, result.State);
            Assert.AreEqual("当前未选中可处理对象", result.Message);
        }

        [TestMethod]
        public void FromExecutionResultMapsCancellationBackToReady()
        {
            var result = RuntimeStateMapper.FromExecutionResult(false, ErrorCodes.TaskCancelled);

            Assert.AreEqual(RuntimeState.Ready, result.State);
            Assert.AreEqual("任务已取消", result.Message);
            Assert.IsFalse(result.IsTerminal);
        }

        [TestMethod]
        public void FromExecutionResultMapsUnknownFailureToError()
        {
            var result = RuntimeStateMapper.FromExecutionResult(false, ErrorCodes.ComException);

            Assert.AreEqual(RuntimeState.Error, result.State);
            Assert.AreEqual("CorelDRAW 操作异常，已安全拦截", result.Message);
            Assert.IsTrue(result.IsTerminal);
        }

        [TestMethod]
        public void FromExecutionResultKeepsExplicitErrorMessage()
        {
            var result = RuntimeStateMapper.FromExecutionResult(false, ErrorCodes.InvalidPayload, "请先导入数据。");

            Assert.AreEqual(RuntimeState.Error, result.State);
            Assert.AreEqual("请先导入数据。", result.Message);
            Assert.AreEqual(ErrorCodes.InvalidPayload, result.ErrorCode);
        }

        [TestMethod]
        public void FormatMessageReturnsReadyForIdleState()
        {
            Assert.AreEqual("就绪", RuntimeStateMapper.FormatMessage(RuntimeState.Ready));
        }

        [TestMethod]
        public void FromExecutionResultMapsCloudLoginRequirementToNextAction()
        {
            var result = RuntimeStateMapper.FromExecutionResult(false, ErrorCodes.OnlineRequired);

            Assert.AreEqual(RuntimeState.Error, result.State);
            Assert.AreEqual(ErrorCodes.OnlineRequired, result.ErrorCode);
            Assert.AreEqual("请先登录并激活墨鱼 AI 账号", result.Message);
        }

        [TestMethod]
        public void FromExecutionResultMapsMissingEntitlementToNextAction()
        {
            var result = RuntimeStateMapper.FromExecutionResult(false, ErrorCodes.EntitlementRequired);

            Assert.AreEqual(RuntimeState.Error, result.State);
            Assert.AreEqual(ErrorCodes.EntitlementRequired, result.ErrorCode);
            Assert.AreEqual("当前授权不包含这个工具需要的权益", result.Message);
        }
    }
}
