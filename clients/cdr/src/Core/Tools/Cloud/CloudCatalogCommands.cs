using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Moyu.Cdr.Bridge.DTO;
using Moyu.Cdr.Cloud;
using Moyu.Cdr.Cloud.Modules;
using Moyu.Cdr.Infrastructure.Logging;
using Moyu.Cdr.Shared;
using Newtonsoft.Json.Linq;

namespace Moyu.Cdr.Core.Tools.Cloud
{
    internal sealed class CloudModulesCommand : CloudCommandBase
    {
        public CloudModulesCommand(ICloudAccessGate? gate, ILogger logger)
            : base(gate, logger)
        {
        }

        public override string Action => Actions.CloudModules;

        public override async Task<ResponseDto> ExecuteAsync(RequestDto request, CancellationToken token)
        {
            var gate = Gate;
            if (gate == null) return CloudCommandSupport.NotConfigured(request);
            try
            {
                // 模块列表是用户主动“检查更新”的入口；这里顺手刷新 keyring，
                // 收到吊销后由 ModuleRuntimeGuard 立即拦住下一条业务命令。
                await Task.Run(() => ModuleRuntimeGuard.RefreshTrust(), token).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                return ResponseDto.Fail(request.RequestId, ErrorCodes.TaskCancelled, "任务已取消。");
            }
            catch (Exception exception)
            {
                // 刷新失败不能让免费诊断命令失败；旧 keyring 状态继续生效。
                Logger.Warn("cloud.modules keyring refresh failed: " + exception.Message);
            }
            try
            {
                var modules = await Task.Run(() => gate.ListModules(), token).ConfigureAwait(false);
                return CloudCommandSupport.PayloadOk(request, new { modules });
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
                Logger.Error("cloud.modules failed.", exception);
                return CloudCommandSupport.Unavailable(request);
            }
        }
    }

    internal sealed class CloudPlansCommand : CloudCommandBase
    {
        public CloudPlansCommand(ICloudAccessGate? gate, ILogger logger)
            : base(gate, logger)
        {
        }

        public override string Action => Actions.CloudPlans;

        public override async Task<ResponseDto> ExecuteAsync(RequestDto request, CancellationToken token)
        {
            var gate = Gate;
            if (gate == null) return CloudCommandSupport.NotConfigured(request);
            try
            {
                var plans = await Task.Run(() => gate.ListPlans(), token).ConfigureAwait(false);
                return CloudCommandSupport.PayloadOk(request, new { plans });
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
                Logger.Error("cloud.plans failed.", exception);
                return CloudCommandSupport.Unavailable(request);
            }
        }
    }

    internal sealed class CloudOrderCommand : CloudCommandBase
    {
        public CloudOrderCommand(ICloudAccessGate? gate, ILogger logger)
            : base(gate, logger)
        {
        }

        public override string Action => Actions.CloudOrder;

        public override async Task<ResponseDto> ExecuteAsync(RequestDto request, CancellationToken token)
        {
            var gate = Gate;
            if (gate == null) return CloudCommandSupport.NotConfigured(request);
            var planId = request.Payload.Value<string>("planId");
            if (string.IsNullOrWhiteSpace(planId))
            {
                return CloudCommandSupport.Invalid(request, "请选择要开通的套餐。");
            }
            try
            {
                var order = await Task.Run(() => gate.CreateOrder(planId!), token).ConfigureAwait(false);
                return CloudCommandSupport.PayloadOk(request, new { order });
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
                Logger.Error("cloud.order failed.", exception);
                return CloudCommandSupport.Unavailable(request);
            }
        }
    }

    internal sealed class CloudSyncPullCommand : CloudCommandBase
    {
        public CloudSyncPullCommand(ICloudAccessGate? gate, ILogger logger)
            : base(gate, logger)
        {
        }

        public override string Action => Actions.CloudSyncPull;

        public override async Task<ResponseDto> ExecuteAsync(RequestDto request, CancellationToken token)
        {
            var gate = Gate;
            if (gate == null) return CloudCommandSupport.NotConfigured(request);
            var namespaceName = request.Payload.Value<string>("namespace") ?? "prefs";
            try
            {
                var records = await Task.Run(() => gate.PullSync(namespaceName), token).ConfigureAwait(false);
                return CloudCommandSupport.PayloadOk(request, new { records });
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
                Logger.Error("cloud.sync.pull failed.", exception);
                return CloudCommandSupport.Unavailable(request);
            }
        }
    }

    internal sealed class CloudSyncPushCommand : CloudCommandBase
    {
        public CloudSyncPushCommand(ICloudAccessGate? gate, ILogger logger)
            : base(gate, logger)
        {
        }

        public override string Action => Actions.CloudSyncPush;

        public override async Task<ResponseDto> ExecuteAsync(RequestDto request, CancellationToken token)
        {
            var gate = Gate;
            if (gate == null) return CloudCommandSupport.NotConfigured(request);
            var namespaceName = request.Payload.Value<string>("namespace") ?? "prefs";
            var array = request.Payload["records"] as JArray;
            if (array == null || array.Count == 0)
            {
                return CloudCommandSupport.Invalid(request, "同步记录不能为空。");
            }
            var records = new List<CloudSyncRecord>();
            foreach (var item in array)
            {
                var record = item as JObject;
                if (record == null) continue;
                var key = record.Value<string>("key");
                if (string.IsNullOrWhiteSpace(key)) continue;
                var valueToken = record["value"] as JObject;
                records.Add(new CloudSyncRecord
                {
                    Key = key!,
                    Value = valueToken == null
                        ? new Dictionary<string, object>()
                        : valueToken.ToObject<Dictionary<string, object>>(),
                    Revision = record.Value<int?>("baseRevision") ?? 0
                });
            }
            if (records.Count == 0)
            {
                return CloudCommandSupport.Invalid(request, "同步记录缺少 key。");
            }
            try
            {
                var result = await Task.Run(() => gate.PushSync(namespaceName, records), token).ConfigureAwait(false);
                return CloudCommandSupport.PayloadOk(request, new { result });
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
                Logger.Error("cloud.sync.push failed.", exception);
                return CloudCommandSupport.Unavailable(request);
            }
        }
    }
}
