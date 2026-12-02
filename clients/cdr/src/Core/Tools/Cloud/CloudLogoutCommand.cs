using System;
using System.Threading;
using System.Threading.Tasks;
using Moyu.Cdr.Bridge.DTO;
using Moyu.Cdr.Cloud;
using Moyu.Cdr.Infrastructure.Logging;
using Moyu.Cdr.Shared;

namespace Moyu.Cdr.Core.Tools.Cloud
{
    internal sealed class CloudLogoutCommand : CloudCommandBase
    {
        public CloudLogoutCommand(ICloudAccessGate? gate, ILogger logger)
            : base(gate, logger)
        {
        }

        public override string Action => Actions.CloudLogout;

        public override async Task<ResponseDto> ExecuteAsync(RequestDto request, CancellationToken token)
        {
            var gate = Gate;
            if (gate == null)
            {
                return CloudCommandSupport.NotConfigured(request);
            }
            try
            {
                // Logout 内部会尽力通知服务端，但服务端不可达时也必须清掉本地凭证。
                await Task.Run(() => gate.Logout(), token).ConfigureAwait(false);
                return CloudCommandSupport.StatusOk(request, gate);
            }
            catch (OperationCanceledException)
            {
                return ResponseDto.Fail(request.RequestId, ErrorCodes.TaskCancelled, "任务已取消。");
            }
            catch (Exception exception)
            {
                Logger.Error("cloud.logout failed.", exception);
                return CloudCommandSupport.Unavailable(request);
            }
        }
    }
}
