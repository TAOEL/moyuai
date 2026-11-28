using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Newtonsoft.Json.Linq;
using Moyu.Cdr.Bridge.Commands;
using Moyu.Cdr.Bridge.DTO;
using Moyu.Cdr.Core.Bridge;
using Moyu.Cdr.Core.Tools;
using Moyu.Cdr.Cloud.Modules;
using Moyu.Cdr.Infrastructure.Logging;
using Moyu.Cdr.Infrastructure.State;
using Moyu.Cdr.Shared;
using Moyu.Cdr.Tests.Support;

namespace Moyu.Cdr.Tests
{
    [TestClass]
    public sealed class BridgeDispatcherTests
    {
        [TestMethod]
        public async Task DispatchesEchoWithoutReadyState()
        {
            var dispatcher = new BridgeDispatcher(new[] { new EchoCommand() }, new PluginStateMachine(), new MemoryLogger());

            var response = await dispatcher.DispatchAsync(new RequestDto
            {
                RequestId = "r1",
                Action = Actions.Echo,
                Payload = new JObject { ["hello"] = "world" }
            }, CancellationToken.None);

            Assert.IsTrue(response.Success);
            Assert.AreEqual("Moyu.Cdr bridge online", response.Payload.Value<string>("native"));
        }

        [TestMethod]
        public async Task UnknownActionReturnsInvalidPayload()
        {
            var dispatcher = new BridgeDispatcher(new[] { new EchoCommand() }, new PluginStateMachine(), new MemoryLogger());

            var response = await dispatcher.DispatchAsync(new RequestDto
            {
                RequestId = "r2",
                Action = "missing"
            }, CancellationToken.None);

            Assert.IsFalse(response.Success);
            Assert.AreEqual(ErrorCodes.InvalidPayload, response.ErrorCode);
        }

        [TestMethod]
        public async Task CreatesBusinessTokenOnlyAfterEnteringBusy()
        {
            var stateMachine = new PluginStateMachine();
            stateMachine.TransitionTo(PluginState.Preheating);
            stateMachine.TransitionTo(PluginState.Ready);
            var command = new TokenProbeCommand(requiresReadyState: true);
            var dispatcher = new BridgeDispatcher(new[] { command }, stateMachine, new MemoryLogger(), new PermissiveCloudGate());
            var factoryCalls = 0;

            var response = await dispatcher.DispatchAsync(
                new RequestDto { RequestId = "r3", Action = command.Action },
                () =>
                {
                    factoryCalls++;
                    return new CancellationTokenSource().Token;
                },
                CancellationToken.None);

            Assert.IsTrue(response.Success);
            Assert.AreEqual(1, factoryCalls);
            Assert.IsTrue(command.WasExecuted);
            Assert.AreEqual(PluginState.Ready, stateMachine.Current);
        }

        [TestMethod]
        public async Task BusyBusinessRequestDoesNotCreateNewTaskToken()
        {
            var stateMachine = new PluginStateMachine();
            stateMachine.TransitionTo(PluginState.Preheating);
            stateMachine.TransitionTo(PluginState.Ready);
            Assert.IsTrue(stateMachine.TryEnterBusy());

            var command = new TokenProbeCommand(requiresReadyState: true);
            var dispatcher = new BridgeDispatcher(new[] { command }, stateMachine, new MemoryLogger(), new PermissiveCloudGate());
            var factoryCalls = 0;

            var response = await dispatcher.DispatchAsync(
                new RequestDto { RequestId = "r4", Action = command.Action },
                () =>
                {
                    factoryCalls++;
                    return CancellationToken.None;
                },
                CancellationToken.None);

            Assert.IsFalse(response.Success);
            Assert.AreEqual(ErrorCodes.StateForbidden, response.ErrorCode);
            Assert.AreEqual(0, factoryCalls);
            Assert.IsFalse(command.WasExecuted);
        }

        [TestMethod]
        public async Task PreheatingBusinessCommandWaitsForReadyInsteadOfFailing()
        {
            var stateMachine = new PluginStateMachine();
            stateMachine.TransitionTo(PluginState.Preheating);
            var command = new TokenProbeCommand(requiresReadyState: true);
            var dispatcher = new BridgeDispatcher(new[] { command }, stateMachine, new MemoryLogger(), new PermissiveCloudGate());

            var dispatch = dispatcher.DispatchAsync(
                new RequestDto { RequestId = "r5", Action = command.Action },
                () => CancellationToken.None,
                CancellationToken.None);

            await Task.Delay(150).ConfigureAwait(false);
            stateMachine.TransitionTo(PluginState.Ready);

            var response = await dispatch.ConfigureAwait(false);

            Assert.IsTrue(response.Success, "面板刚打开时（预热中）的第一次点击不应再返回 STATE_FORBIDDEN。");
            Assert.IsTrue(command.WasExecuted);
            Assert.AreEqual(PluginState.Ready, stateMachine.Current);
        }

        [TestMethod]
        public async Task ReadinessWaitIsCancelledWithNonBusinessToken()
        {
            var stateMachine = new PluginStateMachine();
            stateMachine.TransitionTo(PluginState.Preheating);
            var command = new TokenProbeCommand(requiresReadyState: true);
            var dispatcher = new BridgeDispatcher(new[] { command }, stateMachine, new MemoryLogger(), new PermissiveCloudGate());
            using var cancellation = new CancellationTokenSource();
            cancellation.CancelAfter(80);

            var response = await dispatcher.DispatchAsync(
                new RequestDto { RequestId = "r6", Action = command.Action },
                () => CancellationToken.None,
                cancellation.Token).ConfigureAwait(false);

            Assert.IsFalse(response.Success);
            Assert.AreEqual(ErrorCodes.TaskCancelled, response.ErrorCode);
            Assert.IsFalse(command.WasExecuted);
            Assert.AreEqual(PluginState.Preheating, stateMachine.Current);
        }

        [TestMethod]
        public async Task RuntimeRevocationDeniesNextBusinessCommand()
        {
            var root = Path.Combine(Path.GetTempPath(), "moyu-runtime-revoked-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(root);
            try
            {
                var active = ModuleTestPackage.Build(
                    Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Moyu.Cdr.Host.dll"),
                    null,
                    root,
                    "module.test.runtime",
                    "1.0.0",
                    new DateTime(2026, 11, 27, 12, 0, 0, DateTimeKind.Utc),
                    "Moyu.Cdr.Host.dll",
                    null,
                    "active",
                    false);
                var revoked = ModuleTestPackage.Build(
                    Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Moyu.Cdr.Host.dll"),
                    null,
                    Path.Combine(root, "revoked"),
                    "module.test.runtime.revoked",
                    "1.0.0",
                    new DateTime(2026, 11, 27, 12, 0, 0, DateTimeKind.Utc),
                    "Moyu.Cdr.Host.dll",
                    null,
                    "revoked",
                    false);
                var now = new DateTime(2026, 11, 27, 12, 0, 0, DateTimeKind.Utc);
                var activeTrust = ModuleTestTrust.Create(active.KeyringPath, active.RootKeysPath, now);
                var revokedTrust = ModuleTestTrust.Create(revoked.KeyringPath, revoked.RootKeysPath, now);

                ModuleRuntimeGuard.ResetForTests();
                ModuleRuntimeGuard.MarkRunning("module.test.runtime", "1.0.0", "release-2026-11", activeTrust);
                // 模拟运行中收到新的 keyring：下一条业务命令必须被当前运行版本拦截。
                ModuleRuntimeGuard.SetTrustRefresh(() => revokedTrust);
                ModuleRuntimeGuard.RefreshTrust();

                var command = new TokenProbeCommand(false);
                var dispatcher = new BridgeDispatcher(new[] { command }, new PluginStateMachine(), new MemoryLogger());
                var response = await dispatcher.DispatchAsync(
                    new RequestDto { RequestId = "runtime-revoked", Action = command.Action },
                    CancellationToken.None);

                Assert.IsFalse(response.Success);
                Assert.AreEqual(ErrorCodes.ModuleSigningKeyRevoked, response.ErrorCode);
                Assert.IsFalse(command.WasExecuted);
            }
            finally
            {
                ModuleRuntimeGuard.ResetForTests();
            }
        }

        private sealed class TokenProbeCommand : IBridgeCommand
        {
            public TokenProbeCommand(bool requiresReadyState)
            {
                RequiresReadyState = requiresReadyState;
            }

            public string Action => Actions.BatchLayout;
            public bool RequiresReadyState { get; }
            public bool WasExecuted { get; private set; }

            public Task<ResponseDto> ExecuteAsync(RequestDto request, CancellationToken token)
            {
                WasExecuted = true;
                return Task.FromResult(ResponseDto.Ok(request.RequestId, new JObject
                {
                    ["canBeCancelled"] = token.CanBeCanceled
                }));
            }
        }
    }

    internal sealed class MemoryLogger : ILogger
    {
        public void Info(string message) { }
        public void Warn(string message) { }
        public void Error(string message, System.Exception? exception = null) { }
    }
}
