using System;
using System.Threading;
using System.Threading.Tasks;
using Moyu.Cdr.Bridge.DTO;
using Moyu.Cdr.Cloud;
using Moyu.Cdr.Infrastructure.Logging;
using Moyu.Cdr.Shared;

namespace Moyu.Cdr.Core.Tools.Cloud
{
    internal sealed class CloudStatusCommand : CloudCommandBase
    {
        public CloudStatusCommand(ICloudAccessGate? gate, ILogger logger)
            : base(gate, logger)
        {
        }

        public override string Action => Actions.CloudStatus;

        public override async Task<ResponseDto> ExecuteAsync(RequestDto request, CancellationToken token)
        {
            var gate = Gate;
            if (gate == null)
            {
                return CloudCommandSupport.NotConfigured(request);
            }
            // 状态查询本身永远成功；在线刷新失败只记录，让面板仍能显示最后一次已知状态。
            // 只要已登录且设备已注册就尝试刷新；EnsureOnlineAccess 内部会在没有 License
            // 时先静默开户，老用户重新登录也不会再被“待激活”挡住。
            if (gate.State != null && gate.State.HasAccessToken && gate.State.HasDevice)
            {
                try
                {
                    await Task.Run(() => gate.EnsureOnlineAccess(null), token).ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                    // 面板查询被取消时不再等网络，直接回当前快照。
                }
                catch (CloudApiException exception)
                {
                    Logger.Warn("cloud.status refresh failed: " + exception.Code);
                }
                catch (Exception exception)
                {
                    Logger.Warn("cloud.status refresh failed: " + exception.Message);
                }
            }
            return CloudCommandSupport.StatusOk(request, gate);
        }
    }
}
