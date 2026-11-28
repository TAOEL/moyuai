using System;

namespace Moyu.Cdr.Shared
{
    public static class RuntimeStateMapper
    {
        public static RuntimeState ToState(bool success, string? errorCode)
        {
            if (success)
            {
                return RuntimeState.Success;
            }

            switch (errorCode)
            {
                case ErrorCodes.NoDocument:
                    return RuntimeState.NoDocument;
                case ErrorCodes.EmptyDocument:
                    return RuntimeState.EmptyDocument;
                case ErrorCodes.EmptySelection:
                    return RuntimeState.NoSelection;
                case ErrorCodes.TaskCancelled:
                    return RuntimeState.Ready;
                default:
                    return RuntimeState.Error;
            }
        }

        public static RuntimeStateResult FromExecutionResult(bool success, string? errorCode, string? message = null)
        {
            var state = ToState(success, errorCode);
            return new RuntimeStateResult(state, FormatMessage(state, errorCode, message), errorCode);
        }

        public static string FormatMessage(RuntimeState state, string? errorCode = null, string? message = null)
        {
            if (!string.IsNullOrWhiteSpace(message))
            {
                return message!;
            }

            switch (state)
            {
                case RuntimeState.NoDocument:
                    return "当前没有打开的 CorelDRAW 文档";
                case RuntimeState.EmptyDocument:
                    return "当前文档没有内容对象";
                case RuntimeState.NoSelection:
                    return "当前未选中可处理对象";
                case RuntimeState.NoTargetObject:
                    return "当前没有可处理对象";
                case RuntimeState.Detecting:
                    return "检测中";
                case RuntimeState.Ready:
                    return string.Equals(errorCode, ErrorCodes.TaskCancelled, StringComparison.Ordinal)
                        ? "任务已取消"
                        : "就绪";
                case RuntimeState.Processing:
                    return "执行中";
                case RuntimeState.Success:
                    return string.IsNullOrWhiteSpace(message) ? "完成" : message!;
                case RuntimeState.Error:
                default:
                    return GetFriendlyErrorMessage(errorCode);
            }
        }

        public static string GetFriendlyErrorMessage(string? errorCode)
        {
            switch (errorCode)
            {
                case ErrorCodes.NoDocument:
                    return "当前没有打开的 CorelDRAW 文档";
                case ErrorCodes.EmptyDocument:
                    return "当前文档没有内容对象";
                case ErrorCodes.EmptySelection:
                    return "当前未选中可处理对象";
                case ErrorCodes.InvalidPayload:
                    return "参数填写不正确，请检查后重试";
                case ErrorCodes.WebViewNotReady:
                    return "Web 容器尚未准备好";
                case ErrorCodes.ComException:
                    return "CorelDRAW 操作异常，已安全拦截";
                case ErrorCodes.TaskCancelled:
                    return "任务已取消";
                case ErrorCodes.StateForbidden:
                    return "当前插件状态不允许执行";
                case ErrorCodes.CloudNotConfigured:
                    return "云授权客户端未初始化，请重启 CorelDRAW 或查看日志";
                case ErrorCodes.CommandNotAllowed:
                    return "该工具未登记授权策略，已默认拒绝";
                case ErrorCodes.OnlineRequired:
                    return "请先登录并激活墨鱼 AI 账号";
                case ErrorCodes.EntitlementRequired:
                    return "当前授权不包含这个工具需要的权益";
                case ErrorCodes.CloudUnavailable:
                    return "联网授权校验失败，请检查网络后重试";
                case ErrorCodes.ModuleSigningKeyRevoked:
                    return "当前运行版本的签名密钥已被吊销，请关闭并重新启动 CorelDRAW";
                case ErrorCodes.ModuleStartupLockedUntilRestart:
                    return "本次启动失败，已锁定当前进程；请重启 CorelDRAW 后再试或自动回退";
                default:
                    return "未知错误，请查看本地日志";
            }
        }
    }
}
