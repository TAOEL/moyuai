using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Newtonsoft.Json.Linq;
using Moyu.Cdr.Bridge.Commands;
using Moyu.Cdr.Bridge.DTO;
using Moyu.Cdr.Bridge.Events;
using Moyu.Cdr.Cloud;
using Moyu.Cdr.Core.Bridge;
using Moyu.Cdr.Core.Composition;
using Moyu.Cdr.Core.Host;
using Moyu.Cdr.Infrastructure.Config;
using Moyu.Cdr.Infrastructure.State;
using Moyu.Cdr.Infrastructure.Tasks;
using Moyu.Cdr.Shared;

namespace Moyu.Cdr.Tests
{
    [TestClass]
    public sealed class BridgeCloudGateTests
    {
        [TestMethod]
        public async Task BusinessActionWithoutEntitlementsIsDeniedBeforeExecution()
        {
            var command = new ProbeCommand(Actions.BatchLayout);
            var dispatcher = CreateDispatcher(command, new PermissiveCloudGate("core.app"));

            var response = await dispatcher.DispatchAsync(
                new RequestDto { RequestId = "gate-1", Action = command.Action },
                CancellationToken.None);

            Assert.IsFalse(response.Success);
            Assert.AreEqual(ErrorCodes.EntitlementRequired, response.ErrorCode);
            Assert.IsFalse(command.Executed, "被授权门拦下时命令绝不能执行。");
        }

        [TestMethod]
        public async Task BusinessActionWithHostBindingEntitlementsRuns()
        {
            var command = new ProbeCommand(Actions.BatchLayout);
            var dispatcher = CreateDispatcher(command, new PermissiveCloudGate());

            var response = await dispatcher.DispatchAsync(
                new RequestDto { RequestId = "gate-2", Action = command.Action },
                CancellationToken.None);

            Assert.IsTrue(response.Success);
            Assert.IsTrue(command.Executed);
        }

        [TestMethod]
        public async Task MissingGateReturnsCloudNotConfigured()
        {
            var command = new ProbeCommand(Actions.BatchLayout);
            var dispatcher = new BridgeDispatcher(
                new[] { command },
                new PluginStateMachine(),
                new MemoryLogger());

            var response = await dispatcher.DispatchAsync(
                new RequestDto { RequestId = "gate-3", Action = command.Action },
                CancellationToken.None);

            Assert.IsFalse(response.Success);
            Assert.AreEqual(ErrorCodes.CloudNotConfigured, response.ErrorCode);
            Assert.IsFalse(command.Executed);
        }

        [TestMethod]
        public async Task FreeActionBypassesGate()
        {
            var command = new ProbeCommand(Actions.GetState);
            var dispatcher = new BridgeDispatcher(
                new[] { command },
                new PluginStateMachine(),
                new MemoryLogger());

            var response = await dispatcher.DispatchAsync(
                new RequestDto { RequestId = "gate-4", Action = command.Action },
                CancellationToken.None);

            Assert.IsTrue(response.Success);
            Assert.IsTrue(command.Executed);
        }

        [TestMethod]
        public async Task ReadDocumentInfoBypassesGateWithoutCloudClient()
        {
            var command = new ProbeCommand(Actions.BatchExportReadDocumentInfo);
            var dispatcher = new BridgeDispatcher(
                new[] { command },
                new PluginStateMachine(),
                new MemoryLogger());

            var response = await dispatcher.DispatchAsync(
                new RequestDto { RequestId = "gate-read-doc", Action = command.Action },
                CancellationToken.None);

            Assert.IsTrue(response.Success);
            Assert.IsTrue(command.Executed, "读取文档信息是本地只读动作，没有云授权客户端也必须执行。");
        }

        [TestMethod]
        public async Task UnlistedActionIsDefaultDenied()
        {
            var command = new ProbeCommand("mysteryAction");
            var dispatcher = CreateDispatcher(command, new PermissiveCloudGate());

            var response = await dispatcher.DispatchAsync(
                new RequestDto { RequestId = "gate-5", Action = command.Action },
                CancellationToken.None);

            Assert.IsFalse(response.Success);
            Assert.AreEqual(ErrorCodes.CommandNotAllowed, response.ErrorCode);
            Assert.IsFalse(command.Executed);
        }

        [TestMethod]
        public async Task UnauthorizedCloudErrorMapsToOnlineRequired()
        {
            var command = new ProbeCommand(Actions.BatchLayout);
            var gate = new ThrowingCloudGate(new CloudApiException("UNAUTHORIZED", "login required", 401, "c1"));
            var dispatcher = CreateDispatcher(command, gate);

            var response = await dispatcher.DispatchAsync(
                new RequestDto { RequestId = "gate-6", Action = command.Action },
                CancellationToken.None);

            Assert.IsFalse(response.Success);
            Assert.AreEqual(ErrorCodes.OnlineRequired, response.ErrorCode);
            Assert.IsFalse(command.Executed);
        }

        [TestMethod]
        public async Task CloudCommandsAreRegisteredAndStatusReturnsSnapshot()
        {
            var stateMachine = new PluginStateMachine();
            var gate = new PermissiveCloudGate();
            var factory = new CoreServiceFactory(
                new NullCorelDocumentAdapter(),
                stateMachine,
                new TaskCancellationHub(),
                new EventBus(),
                new PluginConfig(),
                new MemoryLogger());
            var commands = factory.CreateCommands(gate);
            var actions = commands.Select(command => command.Action).ToList();

            CollectionAssert.Contains(actions, Actions.CloudLogin);
            CollectionAssert.Contains(actions, Actions.CloudActivate);
            CollectionAssert.Contains(actions, Actions.CloudStatus);
            CollectionAssert.Contains(actions, Actions.CloudLogout);
            CollectionAssert.Contains(actions, Actions.CloudEnsure);

            var dispatcher = new BridgeDispatcher(commands, stateMachine, new MemoryLogger(), gate);
            var response = await dispatcher.DispatchAsync(
                new RequestDto { RequestId = "cloud-status", Action = Actions.CloudStatus },
                CancellationToken.None);

            Assert.IsTrue(response.Success, response.ErrorCode + ": " + response.Message);
            Assert.IsTrue(response.Payload.Value<bool>("loggedIn"));
            Assert.IsTrue(response.Payload.Value<bool>("deviceRegistered"));
            Assert.IsTrue(response.Payload.Value<bool>("licenseActive"));
        }

        private static BridgeDispatcher CreateDispatcher(ProbeCommand command, ICloudAccessGate gate)
        {
            return new BridgeDispatcher(
                new[] { command },
                new PluginStateMachine(),
                new MemoryLogger(),
                gate);
        }

        private sealed class ProbeCommand : IBridgeCommand
        {
            public ProbeCommand(string action)
            {
                Action = action;
            }

            public string Action { get; }
            public bool RequiresReadyState => false;
            public bool Executed { get; private set; }

            public Task<ResponseDto> ExecuteAsync(RequestDto request, CancellationToken token)
            {
                Executed = true;
                return Task.FromResult(ResponseDto.Ok(request.RequestId, new JObject()));
            }
        }

        private sealed class ThrowingCloudGate : ICloudAccessGate
        {
            private readonly CloudApiException _exception;

            public ThrowingCloudGate(CloudApiException exception)
            {
                _exception = exception;
            }

            public string BaseUrl => Moyu.Cdr.Cloud.Modules.CloudEndpointConfig.DefaultBaseUrl;
            public string ProductId => Moyu.Cdr.Cloud.Modules.CloudEndpointConfig.DefaultProductId;
            public CloudSessionState State => new CloudSessionState();
            public CloudAuthResult Login(string email, string password) => throw _exception;
            public CloudAuthResult Register(string email, string password, string displayName) => throw _exception;
            public void RequestPasswordReset(string email) => throw _exception;
            public void ConfirmPasswordReset(string token, string newPassword) => throw _exception;
            public CloudDeviceInfo EnsureDevice() => throw _exception;
            public CloudLicenseInfo ActivateWithCode(string activationCode) => throw _exception;
            public CloudLicenseInfo EnsureAccountAccess() => throw _exception;
            public CloudLicenseStatus EnsureOnlineAccess(string entitlementKey) => throw _exception;
            public CloudStatusView GetStatus() => new CloudStatusView();
            public IList<CloudModuleInfo> ListModules() => throw _exception;
            public IList<CloudPlanInfo> ListPlans() => throw _exception;
            public CloudOrderInfo CreateOrder(string planId) => throw _exception;
            public IList<CloudSyncRecord> PullSync(string namespaceName) => throw _exception;
            public CloudSyncPushResult PushSync(string namespaceName, IList<CloudSyncRecord> records) => throw _exception;
            public IList<CloudReleaseItem> ListReleases(string hostVersion) => new List<CloudReleaseItem>();
            public IList<CloudAnnouncementItem> ListAnnouncements() => new List<CloudAnnouncementItem>();
            public CloudFeedbackResult SubmitFeedback(string category, string message, string hostVersion, string idempotencyKey) => throw _exception;
            public void Logout() { }
        }
    }
}
