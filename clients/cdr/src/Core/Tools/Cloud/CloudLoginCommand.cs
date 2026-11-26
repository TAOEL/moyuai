using System;
using System.Threading;
using System.Threading.Tasks;
using Moyu.Cdr.Bridge.DTO;
using Moyu.Cdr.Cloud;
using Moyu.Cdr.Infrastructure.Logging;
using Moyu.Cdr.Shared;

namespace Moyu.Cdr.Core.Tools.Cloud
{
    internal sealed class CloudLoginCommand : CloudCommandBase
    {
        public CloudLoginCommand(ICloudAccessGate? gate, ILogger logger)
            : base(gate, logger)
        {
        }

        public override string Action => Actions.CloudLogin;

        public override async Task<ResponseDto> ExecuteAsync(RequestDto request, CancellationToken token)
        {
            var gate = Gate;
            if (gate == null)
            {
                return CloudCommandSupport.NotConfigured(request);
            }
            var email = request.Payload.Value<string>("email");
            var password = request.Payload.Value<string>("password");
            if (string.IsNullOrWhiteSpace(email) || string.IsNullOrWhiteSpace(password))
            {
                return CloudCommandSupport.Invalid(request, "登录需要 email 和 password。");
            }
            try
            {
                await Task.Run(() =>
                {
                    var auth = gate.Login(email!, password!);
                    gate.EnsureDevice();
                    // 邮箱已验证的账号登录后立即静默开户；未验证账号仍可登录，
                    // 由面板提示验证邮箱，不把“不能激活”误报成登录失败。
                    if (auth.EmailVerified)
                    {
                        try
                        {
                            gate.EnsureAccountAccess();
                        }
                        catch (CloudApiException exception)
                        {
                            Logger.Warn("cloud.login auto-ensure failed: " + exception.Code);
                        }
                    }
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
                Logger.Error("cloud.login failed.", exception);
                return CloudCommandSupport.Unavailable(request);
            }
        }
    }
}
