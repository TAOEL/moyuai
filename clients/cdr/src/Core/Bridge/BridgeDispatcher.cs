using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Moyu.Cdr.Bridge.Commands;
using Moyu.Cdr.Bridge.DTO;
using Moyu.Cdr.Cloud;
using Moyu.Cdr.Cloud.Modules;
using Moyu.Cdr.Core.Tools.Cloud;
using Moyu.Cdr.Infrastructure.Logging;
using Moyu.Cdr.Infrastructure.State;
using Moyu.Cdr.Shared;

namespace Moyu.Cdr.Core.Bridge
{
    public sealed class BridgeDispatcher
    {
        private readonly Dictionary<string, IBridgeCommand> _commands;
        private readonly PluginStateMachine _stateMachine;
        private readonly ILogger _logger;
        private readonly ICloudAccessGate? _cloudGate;
        private static readonly TimeSpan DefaultReadinessTimeout = TimeSpan.FromSeconds(15);

        public BridgeDispatcher(
            IEnumerable<IBridgeCommand> commands,
            PluginStateMachine stateMachine,
            ILogger logger,
            ICloudAccessGate? cloudGate = null)
        {
            _commands = commands.ToDictionary(x => x.Action, StringComparer.OrdinalIgnoreCase);
            _stateMachine = stateMachine;
            _logger = logger;
            _cloudGate = cloudGate;
        }

        public async Task<ResponseDto> DispatchAsync(RequestDto request, CancellationToken token)
        {
            return await DispatchAsync(request, () => token, token).ConfigureAwait(false);
        }

        /// <summary>
        /// 启动预热或浏览器恢复期间短暂等待 Ready，避免面板刚打开时的第一次点击被直接判为失败。
        /// </summary>
        private Task<bool> TryEnterBusyAsync(CancellationToken nonBusinessToken)
        {
            return _stateMachine.TryEnterBusyAsync(DefaultReadinessTimeout, nonBusinessToken);
        }

        // 授权门：免费动作直接放行；业务动作必须在线校验通过且持有对应权益；
        // 策略表里没有的既有命令按默认拒绝处理（default deny），防止新命令漏配策略就白嫖。
        private async Task<ResponseDto?> CheckCloudAccessAsync(RequestDto request, CancellationToken token)
        {
            var action = request.Action;
            if (IsFreeAction(action))
            {
                return null;
            }
            if (!EntitlementPolicy.IsKnownCommand(action))
            {
                _logger.Warn("Cloud gate default-denied unlisted action: " + action);
                return ResponseDto.Fail(
                    request.RequestId,
                    ErrorCodes.CommandNotAllowed,
                    $"动作未在授权策略中登记：{action}");
            }
            var gate = _cloudGate;
            if (gate == null)
            {
                return ResponseDto.Fail(
                    request.RequestId,
                    ErrorCodes.CloudNotConfigured,
                    "云授权客户端未配置。");
            }
            CloudLicenseStatus status;
            try
            {
                status = await Task.Run(() => gate.EnsureOnlineAccess(null), token).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                return ResponseDto.Fail(request.RequestId, ErrorCodes.TaskCancelled, "任务已取消。");
            }
            catch (CloudApiException exception)
            {
                _logger.Warn("Cloud gate denied " + action + ": " + exception.Code);
                return CloudCommandSupport.Fail(request, exception);
            }
            catch (Exception exception)
            {
                _logger.Error("Cloud gate failed for " + action + ".", exception);
                return ResponseDto.Fail(
                    request.RequestId,
                    ErrorCodes.CloudUnavailable,
                    "联网授权校验失败；离线不可用，请检查网络后重试。");
            }
            if (status == null || EntitlementPolicy.MissingEntitlements(status.Entitlements, action).Count > 0)
            {
                _logger.Warn("Cloud gate missing entitlements for " + action + ".");
                return ResponseDto.Fail(
                    request.RequestId,
                    ErrorCodes.EntitlementRequired,
                    "当前授权不包含这个工具需要的权益。");
            }
            return null;
        }

        // echo/状态/取消/运行时探测属于本地诊断动作；cloud.* 是账号自身，必须未授权也能用。
        // 读取当前文档信息只读文件名、目录和页数，不碰画布；账号面板、打开文档目录
        // 等本地入口必须能在授权服务暂不可用时给出准确空态，因此也放在免费动作里。
        // 真正的批量导出仍然走 module.export.batch 授权，不会被这条只读命令绕过。
        private static bool IsFreeAction(string action)
        {
            return string.Equals(action, Actions.Echo, StringComparison.OrdinalIgnoreCase)
                || string.Equals(action, Actions.GetState, StringComparison.OrdinalIgnoreCase)
                || string.Equals(action, Actions.CancelCurrentTask, StringComparison.OrdinalIgnoreCase)
                || string.Equals(action, Actions.DetectToolRuntime, StringComparison.OrdinalIgnoreCase)
                || string.Equals(action, Actions.BatchExportReadDocumentInfo, StringComparison.OrdinalIgnoreCase)
                || (action != null && action.StartsWith("cloud.", StringComparison.OrdinalIgnoreCase));
        }

        public async Task<ResponseDto> DispatchAsync(RequestDto request, Func<CancellationToken> businessTokenFactory, CancellationToken nonBusinessToken)
        {
            if (string.IsNullOrWhiteSpace(request.RequestId) || string.IsNullOrWhiteSpace(request.Action))
            {
                return ResponseDto.Fail(request.RequestId, ErrorCodes.InvalidPayload, "请求缺少 RequestId 或 action。");
            }

            if (!_commands.TryGetValue(request.Action, out var command))
            {
                return ResponseDto.Fail(request.RequestId, ErrorCodes.InvalidPayload, $"未知操作：{request.Action}");
            }

            // 运行中吊销：keyring 刷新拿到 revoked 后，当前进程实际运行的版本
            // 即使 active.json 已指向待重启的新版本，也必须立即拦住后续业务命令。
            if (!IsFreeAction(request.Action) && ModuleRuntimeGuard.IsBlocked)
            {
                _logger.Warn("Runtime module signing key revoked; denied " + request.Action);
                return ResponseDto.Fail(
                    request.RequestId,
                    ErrorCodes.ModuleSigningKeyRevoked,
                    "当前运行版本的签名密钥已被吊销，请关闭并重新启动 CorelDRAW。");
            }

            // 授权门放在状态机与命令执行之前：被拒时绝不进入忙态，更不会碰画布。
            var cloudDenial = await CheckCloudAccessAsync(request, nonBusinessToken).ConfigureAwait(false);
            if (cloudDenial != null)
            {
                return cloudDenial;
            }

            CancellationToken token;
            try
            {
                if (command.RequiresReadyState && !await TryEnterBusyAsync(nonBusinessToken).ConfigureAwait(false))
                {
                    return ResponseDto.Fail(request.RequestId, ErrorCodes.StateForbidden, $"当前插件状态不允许执行业务命令：{_stateMachine.Current}");
                }

                token = command.RequiresReadyState ? businessTokenFactory() : nonBusinessToken;
            }
            catch (OperationCanceledException)
            {
                return ResponseDto.Fail(request.RequestId, ErrorCodes.TaskCancelled, "任务已取消。");
            }

            try
            {
                return await command.ExecuteAsync(request, token).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                return ResponseDto.Fail(request.RequestId, ErrorCodes.TaskCancelled, "任务已取消。");
            }
            catch (Exception ex)
            {
                _logger.Error($"Command failed: {request.Action}", ex);
                return ResponseDto.Fail(request.RequestId, ErrorCodes.Unknown, "命令执行失败。");
            }
            finally
            {
                if (command.RequiresReadyState)
                {
                    _stateMachine.CompleteBusy();
                }
            }
        }
    }
}
