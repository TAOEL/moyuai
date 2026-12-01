using System;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Newtonsoft.Json.Serialization;
using Moyu.Cdr.Bridge.Commands;
using Moyu.Cdr.Bridge.DTO;
using Moyu.Cdr.Cloud;
using Moyu.Cdr.Infrastructure.Logging;
using Moyu.Cdr.Shared;

namespace Moyu.Cdr.Core.Tools.Cloud
{
    // 云授权命令的公共部分：错误码翻译与状态载荷，避免五个命令各写一套口径。
    internal static class CloudCommandSupport
    {
        // 面板和契约统一用 camelCase；直接 JObject.FromObject 会保留 C# 的 PascalCase。
        private static readonly JsonSerializerSettings CamelCaseSettings = new JsonSerializerSettings
        {
            ContractResolver = new CamelCasePropertyNamesContractResolver()
        };

        public static ResponseDto NotConfigured(RequestDto request)
        {
            return ResponseDto.Fail(request.RequestId, ErrorCodes.CloudNotConfigured, "云授权客户端未配置。");
        }

        public static ResponseDto Invalid(RequestDto request, string message)
        {
            return ResponseDto.Fail(request.RequestId, ErrorCodes.InvalidPayload, message);
        }

        public static ResponseDto StatusOk(RequestDto request, ICloudAccessGate gate)
        {
            return ResponseDto.Ok(
                request.RequestId,
                JObject.FromObject(gate.GetStatus(), JsonSerializer.Create(CamelCaseSettings)));
        }

        public static ResponseDto PayloadOk(RequestDto request, object payload)
        {
            return ResponseDto.Ok(
                request.RequestId,
                JObject.FromObject(payload, JsonSerializer.Create(CamelCaseSettings)));
        }

        public static ResponseDto Fail(RequestDto request, CloudApiException exception)
        {
            return ResponseDto.Fail(request.RequestId, MapCode(exception.Code), Humanize(exception));
        }

        public static ResponseDto Unavailable(RequestDto request)
        {
            return ResponseDto.Fail(
                request.RequestId,
                ErrorCodes.CloudUnavailable,
                "联网授权校验失败；离线不可用，请检查网络后重试。");
        }

        private static string MapCode(string cloudCode)
        {
            switch (cloudCode)
            {
                case "ENTITLEMENT_REQUIRED":
                    return ErrorCodes.EntitlementRequired;
                case "INVALID_CREDENTIALS":
                case "EMAIL_NOT_VERIFIED":
                case "INVALID_ARGUMENT":
                    return ErrorCodes.InvalidPayload;
                case "CLOUD_UNAVAILABLE":
                    return ErrorCodes.CloudUnavailable;
                case "UNAUTHORIZED":
                case "LICENSE_NOT_FOUND":
                case "LICENSE_INACTIVE":
                case "LICENSE_TOKEN_INVALID":
                case "LICENSE_TRUST_MISSING":
                case "DEVICE_NOT_REGISTERED":
                case "LICENSE_REVOKED":
                case "LICENSE_EXPIRED":
                case "DEVICE_REVOKED":
                case "TOKEN_REVOKED":
                case "TOKEN_EXPIRED":
                case "SESSION_REUSE_DETECTED":
                case "CREDENTIAL_REPLAY_REJECTED":
                case "FORBIDDEN":
                case "SIGNATURE_INVALID":
                case "CHALLENGE_EXPIRED":
                    return ErrorCodes.OnlineRequired;
                default:
                    return ErrorCodes.CloudUnavailable;
            }
        }

        // 面向小白用户的提示，不把服务端英文原因直接抛到面板上。
        private static string Humanize(CloudApiException exception)
        {
            switch (exception.Code)
            {
                case "UNAUTHORIZED":
                    return "请先在“墨鱼 AI 账号”面板登录。";
                case "INVALID_CREDENTIALS":
                    return "邮箱或密码不正确。";
                case "EMAIL_NOT_VERIFIED":
                    return "邮箱还没验证，请先去邮箱点验证链接。";
                case "INVALID_ARGUMENT":
                    return "激活码无效、已被使用或格式不对。";
                case "LICENSE_NOT_FOUND":
                    return "账号授权还没有同步完成，请点“刷新状态”或重新登录。";
                case "LICENSE_INACTIVE":
                    return "账号授权已失效或正在同步，请刷新状态；到期请续费。";
                case "LICENSE_TOKEN_INVALID":
                    return "授权凭证校验失败，请重新登录。";
                case "LICENSE_TRUST_MISSING":
                    return "授权公钥缺失，请重新安装插件。";
                case "DEVICE_NOT_REGISTERED":
                    return "设备未注册，请重新登录。";
                case "DEVICE_LIMIT_REACHED":
                    return "当前账号的设备数量已达上限，请先在网页后台解绑旧设备。";
                case "DEVICE_REVOKED":
                    return "这台设备已被解绑或吊销，请重新登录。";
                case "TOKEN_REVOKED":
                case "TOKEN_EXPIRED":
                case "SESSION_REUSE_DETECTED":
                case "CREDENTIAL_REPLAY_REJECTED":
                case "FORBIDDEN":
                    return "登录状态已失效，请重新登录。";
                case "SIGNATURE_INVALID":
                    return "设备签名校验失败，请重新登录；仍失败请联系客服。";
                case "CHALLENGE_EXPIRED":
                    return "本次操作已超时，请重试。";
                case "LICENSE_REVOKED":
                    return "授权已被撤销，请联系客服。";
                case "LICENSE_EXPIRED":
                    return "授权已过期，请续费或重新激活。";
                case "ENTITLEMENT_REQUIRED":
                    return "当前账号未订阅这个模块，请在账号面板开通后再使用。";
                case "CLOUD_UNAVAILABLE":
                    return "联网授权校验失败；离线不可用，请检查网络后重试。";
                default:
                    return "云授权请求失败，请稍后重试。";
            }
        }
    }

    internal abstract class CloudCommandBase : IBridgeCommand
    {
        protected CloudCommandBase(ICloudAccessGate? gate, ILogger logger)
        {
            Gate = gate;
            Logger = logger;
        }

        protected ICloudAccessGate? Gate { get; }
        protected ILogger Logger { get; }

        public abstract string Action { get; }
        public bool RequiresReadyState => false;
        public abstract Task<ResponseDto> ExecuteAsync(RequestDto request, CancellationToken token);
    }
}
