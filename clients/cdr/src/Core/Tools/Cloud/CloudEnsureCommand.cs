using System;
using System.Threading;
using System.Threading.Tasks;
using Moyu.Cdr.Bridge.DTO;
using Moyu.Cdr.Cloud;
using Moyu.Cdr.Infrastructure.Logging;
using Moyu.Cdr.Shared;

namespace Moyu.Cdr.Core.Tools.Cloud
{
    internal sealed class CloudEnsureCommand : CloudCommandBase
    {
        public CloudEnsureCommand(ICloudAccessGate? gate, ILogger logger)
            : base(gate, logger)
        {
        }

        public override string Action => Actions.CloudEnsure;

        public override async Task<ResponseDto> ExecuteAsync(RequestDto request, CancellationToken token)
        {
            var gate = Gate;
            if (gate == null)
            {
                return CloudCommandSupport.NotConfigured(request);
            }
            var entitlementKey = request.Payload.Value<string>("entitlementKey");
            try
            {
                await Task.Run(() => gate.EnsureOnlineAccess(entitlementKey), token).ConfigureAwait(false);
                return CloudCommandSupport.StatusOk(request, gate);
            }
            catch (OperationCanceledException)
            {
                return ResponseDto.Fail(request.RequestId, ErrorCodes.TaskCancelled, "任务已取消。");
            }
            catch (CloudApiException exception)
            {
                return CloudCommandSupport.Fail(request, exception);
            }
            catch (Exception exception)
            {
                Logger.Error("cloud.ensure failed.", exception);
                return CloudCommandSupport.Unavailable(request);
            }
        }
    }
}
