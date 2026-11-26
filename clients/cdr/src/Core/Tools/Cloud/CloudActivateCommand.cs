using System;
using System.Threading;
using System.Threading.Tasks;
using Moyu.Cdr.Bridge.DTO;
using Moyu.Cdr.Cloud;
using Moyu.Cdr.Infrastructure.Logging;
using Moyu.Cdr.Shared;

namespace Moyu.Cdr.Core.Tools.Cloud
{
    internal sealed class CloudActivateCommand : CloudCommandBase
    {
        public CloudActivateCommand(ICloudAccessGate? gate, ILogger logger)
            : base(gate, logger)
        {
        }

        public override string Action => Actions.CloudActivate;

        public override async Task<ResponseDto> ExecuteAsync(RequestDto request, CancellationToken token)
        {
            var gate = Gate;
            if (gate == null)
            {
                return CloudCommandSupport.NotConfigured(request);
            }
            var activationCode = request.Payload.Value<string>("activationCode");
            if (string.IsNullOrWhiteSpace(activationCode))
            {
                return CloudCommandSupport.Invalid(request, "激活需要 activationCode。");
            }
            try
            {
                await Task.Run(() =>
                {
                    gate.ActivateWithCode(activationCode!);
                    gate.EnsureOnlineAccess("core.app");
                }, token).ConfigureAwait(false);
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
                Logger.Error("cloud.activate failed.", exception);
                return CloudCommandSupport.Unavailable(request);
            }
        }
    }
}
