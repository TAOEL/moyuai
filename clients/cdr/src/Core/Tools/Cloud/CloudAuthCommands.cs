using System;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;
using Moyu.Cdr.Bridge.DTO;
using Moyu.Cdr.Cloud;
using Moyu.Cdr.Infrastructure.Logging;
using Moyu.Cdr.Shared;

namespace Moyu.Cdr.Core.Tools.Cloud
{
    // 注册与找回密码专用的错误翻译。
    // 为什么不复用 CloudCommandSupport.Fail：那套文案是按“授权/激活”场景写的，
    // 会把注册时的 INVALID_ARGUMENT 说成“激活码无效”，用户会照着去翻激活码。
    internal static class CloudAuthErrors
    {
        public static ResponseDto Fail(RequestDto request, CloudApiException exception)
        {
            return ResponseDto.Fail(request.RequestId, ErrorCodes.InvalidPayload, Message(exception));
        }

        public static string Message(CloudApiException exception)
        {
            switch (exception.Code)
            {
                case "EMAIL_TAKEN":
                    return "这个邮箱已经注册过了，可以直接登录，或用「忘记密码」重设。";
                case "INVALID_CREDENTIALS":
                    return "邮箱或密码不正确。";
                case "INVALID_ARGUMENT":
                    // 服务端只在昵称被内容安全拦截时回 reasons；此时不该把原因说成“格式错误”。
                    return exception.Reasons.Count > 0
                        ? "昵称不符合社区规范，请换一个再试。"
                        : "提交内容不符合要求，请检查邮箱格式和密码长度（至少 8 位）。";
                case "RATE_LIMITED":
                    return "操作太频繁了，请等一会儿再试。";
                case "CLOUD_UNAVAILABLE":
                    return "连不上服务器，请检查网络后重试。";
                default:
                    return "请求失败，请稍后重试。";
            }
        }
    }

    internal sealed class CloudRegisterCommand : CloudCommandBase
    {
        public CloudRegisterCommand(ICloudAccessGate? gate, ILogger logger)
            : base(gate, logger)
        {
        }

        public override string Action => Actions.CloudRegister;

        public override async Task<ResponseDto> ExecuteAsync(RequestDto request, CancellationToken token)
        {
            var gate = Gate;
            if (gate == null)
            {
                return CloudCommandSupport.NotConfigured(request);
            }

            var email = (request.Payload.Value<string>("email") ?? string.Empty).Trim();
            var password = request.Payload.Value<string>("password") ?? string.Empty;
            var displayName = (request.Payload.Value<string>("displayName") ?? string.Empty).Trim();

            // 界面已经校验过一次，这里再兜一层：Bridge 可能被别的宿主直接调用，不能只靠 UI 兜底。
            if (email.Length == 0)
            {
                return CloudCommandSupport.Invalid(request, "请填写邮箱。");
            }
            if (password.Length < 8)
            {
                return CloudCommandSupport.Invalid(request, "密码至少 8 位。");
            }
            if (displayName.Length == 0)
            {
                return CloudCommandSupport.Invalid(request, "请填写昵称。");
            }

            try
            {
                await Task.Run(() =>
                {
                    var auth = gate.Register(email, password, displayName);
                    gate.EnsureDevice();
                    // 与登录口径一致：未验证邮箱的账号也能用，只是不静默开户，避免报错吓到用户。
                    if (auth.EmailVerified)
                    {
                        TryEnsureAccountAccess(gate);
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
                return CloudAuthErrors.Fail(request, exception);
            }
            catch (Exception exception)
            {
                Logger.Error("cloud.register failed.", exception);
                return CloudCommandSupport.Unavailable(request);
            }
        }

        private void TryEnsureAccountAccess(ICloudAccessGate gate)
        {
            try
            {
                gate.EnsureAccountAccess();
            }
            catch (CloudApiException exception)
            {
                Logger.Warn("cloud.register auto-ensure failed: " + exception.Code);
            }
        }
    }

    internal sealed class CloudPasswordResetRequestCommand : CloudCommandBase
    {
        public CloudPasswordResetRequestCommand(ICloudAccessGate? gate, ILogger logger)
            : base(gate, logger)
        {
        }

        public override string Action => Actions.CloudPasswordResetRequest;

        public override async Task<ResponseDto> ExecuteAsync(RequestDto request, CancellationToken token)
        {
            var gate = Gate;
            if (gate == null)
            {
                return CloudCommandSupport.NotConfigured(request);
            }

            var email = (request.Payload.Value<string>("email") ?? string.Empty).Trim();
            if (email.Length == 0)
            {
                return CloudCommandSupport.Invalid(request, "请填写邮箱。");
            }

            try
            {
                await Task.Run(() => gate.RequestPasswordReset(email), token).ConfigureAwait(false);
                // 服务端对未注册邮箱也回成功，这里不能声称“已发送到你的邮箱”，
                // 只需告诉用户“如果这个邮箱存在，邮件已经在路上”。
                return ResponseDto.Ok(request.RequestId, new JObject
                {
                    ["sent"] = true,
                    ["email"] = email
                });
            }
            catch (OperationCanceledException)
            {
                return ResponseDto.Fail(request.RequestId, ErrorCodes.TaskCancelled, "任务已取消。");
            }
            catch (CloudApiException exception)
            {
                return CloudAuthErrors.Fail(request, exception);
            }
            catch (Exception exception)
            {
                Logger.Error("cloud.password.resetRequest failed.", exception);
                return CloudCommandSupport.Unavailable(request);
            }
        }
    }

    internal sealed class CloudPasswordResetConfirmCommand : CloudCommandBase
    {
        public CloudPasswordResetConfirmCommand(ICloudAccessGate? gate, ILogger logger)
            : base(gate, logger)
        {
        }

        public override string Action => Actions.CloudPasswordResetConfirm;

        public override async Task<ResponseDto> ExecuteAsync(RequestDto request, CancellationToken token)
        {
            var gate = Gate;
            if (gate == null)
            {
                return CloudCommandSupport.NotConfigured(request);
            }

            var resetToken = (request.Payload.Value<string>("token") ?? string.Empty).Trim();
            var newPassword = request.Payload.Value<string>("newPassword") ?? string.Empty;
            if (resetToken.Length == 0)
            {
                return CloudCommandSupport.Invalid(request, "请填写邮件里的重置码。");
            }
            if (newPassword.Length < 8)
            {
                return CloudCommandSupport.Invalid(request, "新密码至少 8 位。");
            }

            try
            {
                await Task.Run(() => gate.ConfirmPasswordReset(resetToken, newPassword), token).ConfigureAwait(false);
                return ResponseDto.Ok(request.RequestId, new JObject { ["reset"] = true });
            }
            catch (OperationCanceledException)
            {
                return ResponseDto.Fail(request.RequestId, ErrorCodes.TaskCancelled, "任务已取消。");
            }
            catch (CloudApiException exception)
            {
                return CloudAuthErrors.Fail(request, exception);
            }
            catch (Exception exception)
            {
                Logger.Error("cloud.password.resetConfirm failed.", exception);
                return CloudCommandSupport.Unavailable(request);
            }
        }
    }
}
