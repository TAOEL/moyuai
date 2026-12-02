using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;
using Moyu.Cdr.Bridge.DTO;
using Moyu.Cdr.Bridge.Events;
using Moyu.Cdr.Core.Host;
using Moyu.Cdr.Infrastructure.Logging;
using Moyu.Cdr.Shared;

namespace Moyu.Cdr.Core.Tools.Cleanup
{
    public sealed class CleanupRedundantService : IToolService
    {
        private readonly ICorelDocumentAdapter _documentAdapter;
        private readonly EventBus _eventBus;
        private readonly ILogger _logger;

        public CleanupRedundantService(ICorelDocumentAdapter documentAdapter, EventBus eventBus, ILogger logger)
        {
            _documentAdapter = documentAdapter;
            _eventBus = eventBus;
            _logger = logger;
        }

        public async Task<ResponseDto> ExecuteAsync(RequestDto dto, CancellationToken token)
        {
            if (!_documentAdapter.HasOpenDocument)
            {
                return ResponseDto.Fail(dto.RequestId, ErrorCodes.NoDocument, "当前没有打开的 CorelDRAW 文档。");
            }

            if (dto.Payload.Value<bool?>("confirmed") != true)
            {
                return ResponseDto.Fail(dto.RequestId, ErrorCodes.InvalidPayload, "请先确认清理范围。");
            }

            try
            {
                var removed = await _documentAdapter.CleanupRedundantAsync(token).ConfigureAwait(false);

                _eventBus.Publish(EventDto.Create(EventTypes.TaskCompleted, new JObject
                {
                    ["action"] = Actions.CleanupRedundant,
                    ["removed"] = removed
                }));

                return ResponseDto.Ok(dto.RequestId, new JObject { ["removed"] = removed });
            }
            catch (System.OperationCanceledException)
            {
                _eventBus.Publish(EventDto.Create(EventTypes.TaskFailed, new JObject
                {
                    ["action"] = Actions.CleanupRedundant,
                    ["errorCode"] = ErrorCodes.TaskCancelled,
                    ["message"] = "清理操作已取消。"
                }));
                return ResponseDto.Fail(dto.RequestId, ErrorCodes.TaskCancelled, "清理操作已取消。");
            }
            catch (System.Exception ex)
            {
                _logger.Error("Cleanup redundant failed.", ex);
                _eventBus.Publish(EventDto.Create(EventTypes.TaskFailed, new JObject
                {
                    ["action"] = Actions.CleanupRedundant,
                    ["errorCode"] = ErrorCodes.ComException,
                    ["message"] = "CorelDRAW 清理操作失败。"
                }));
                return ResponseDto.Fail(dto.RequestId, ErrorCodes.ComException, "CorelDRAW 清理操作失败。");
            }
        }
    }
}
