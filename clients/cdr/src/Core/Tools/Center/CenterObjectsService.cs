using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;
using Moyu.Cdr.Bridge.DTO;
using Moyu.Cdr.Bridge.Events;
using Moyu.Cdr.Core.Host;
using Moyu.Cdr.Core.Selection;
using Moyu.Cdr.Infrastructure.Logging;
using Moyu.Cdr.Shared;

namespace Moyu.Cdr.Core.Tools.Center
{
    public sealed class CenterObjectsService : IToolService
    {
        private readonly ICorelDocumentAdapter _documentAdapter;
        private readonly ISelectionSnapshotService _selectionSnapshotService;
        private readonly EventBus _eventBus;
        private readonly ILogger _logger;

        public CenterObjectsService(ICorelDocumentAdapter documentAdapter, ISelectionSnapshotService selectionSnapshotService, EventBus eventBus, ILogger logger)
        {
            _documentAdapter = documentAdapter;
            _selectionSnapshotService = selectionSnapshotService;
            _eventBus = eventBus;
            _logger = logger;
        }

        public async Task<ResponseDto> ExecuteAsync(RequestDto dto, CancellationToken token)
        {
            if (!_documentAdapter.HasOpenDocument)
            {
                return ResponseDto.Fail(dto.RequestId, ErrorCodes.NoDocument, "当前没有打开的 CorelDRAW 文档。");
            }

            var snapshot = await _selectionSnapshotService.CaptureAsync(token).ConfigureAwait(false);
            if (snapshot.ShapeIds.Count == 0)
            {
                return ResponseDto.Fail(dto.RequestId, ErrorCodes.EmptySelection, "当前未选中可处理对象。");
            }

            if (!await _documentAdapter.CanResolveSelectionSnapshotAsync(snapshot, token).ConfigureAwait(false))
            {
                return ResponseDto.Fail(dto.RequestId, ErrorCodes.EmptySelection, "选中对象已失效，请重新选择。");
            }

            var mode = dto.Payload.Value<string>("mode") ?? "group";
            if (!IsAllowedMode(mode))
            {
                return ResponseDto.Fail(dto.RequestId, ErrorCodes.InvalidPayload, "居中模式不正确。");
            }

            if (mode == "page" && snapshot.ShapeIds.Count != 1)
            {
                return ResponseDto.Fail(dto.RequestId, ErrorCodes.InvalidPayload, "页面居中模式需要且只能选中 1 个对象。");
            }

            try
            {
                var centered = await _documentAdapter.CenterObjectsAsync(snapshot, mode, token).ConfigureAwait(false);

                _eventBus.Publish(EventDto.Create(EventTypes.TaskCompleted, new JObject
                {
                    ["action"] = Actions.CenterObjects,
                    ["centered"] = centered,
                    ["mode"] = mode
                }));

                return ResponseDto.Ok(dto.RequestId, new JObject { ["centered"] = centered });
            }
            catch (System.OperationCanceledException)
            {
                _eventBus.Publish(EventDto.Create(EventTypes.TaskFailed, new JObject
                {
                    ["action"] = Actions.CenterObjects,
                    ["errorCode"] = ErrorCodes.TaskCancelled,
                    ["message"] = "居中操作已取消。"
                }));
                return ResponseDto.Fail(dto.RequestId, ErrorCodes.TaskCancelled, "居中操作已取消。");
            }
            catch (System.Exception ex)
            {
                _logger.Error("Center objects failed.", ex);
                _eventBus.Publish(EventDto.Create(EventTypes.TaskFailed, new JObject
                {
                    ["action"] = Actions.CenterObjects,
                    ["errorCode"] = ErrorCodes.ComException,
                    ["message"] = "CorelDRAW 居中操作失败。"
                }));
                return ResponseDto.Fail(dto.RequestId, ErrorCodes.ComException, "CorelDRAW 居中操作失败。");
            }
        }

        private static bool IsAllowedMode(string mode)
        {
            return mode == "group" || mode == "individual" || mode == "page";
        }
    }
}
