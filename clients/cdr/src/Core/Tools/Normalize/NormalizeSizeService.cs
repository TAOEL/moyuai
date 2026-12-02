using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;
using Moyu.Cdr.Bridge.DTO;
using Moyu.Cdr.Bridge.Events;
using Moyu.Cdr.Core.Host;
using Moyu.Cdr.Core.Selection;
using Moyu.Cdr.Infrastructure.Logging;
using Moyu.Cdr.Shared;

namespace Moyu.Cdr.Core.Tools.Normalize
{
    public sealed class NormalizeSizeService : IToolService
    {
        private readonly ICorelDocumentAdapter _documentAdapter;
        private readonly ISelectionSnapshotService _selectionSnapshotService;
        private readonly EventBus _eventBus;
        private readonly ILogger _logger;

        public NormalizeSizeService(ICorelDocumentAdapter documentAdapter, ISelectionSnapshotService selectionSnapshotService, EventBus eventBus, ILogger logger)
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

            var width = dto.Payload.Value<double?>("width");
            var height = dto.Payload.Value<double?>("height");
            var outlineWidth = dto.Payload.Value<double?>("outlineWidth");
            if (width == null && height == null && outlineWidth == null)
            {
                return ResponseDto.Fail(dto.RequestId, ErrorCodes.InvalidPayload, "至少需要填写宽度、高度或轮廓宽度。");
            }

            if (!IsValidPositiveSize(width) || !IsValidPositiveSize(height) || !IsValidOutlineWidth(outlineWidth))
            {
                return ResponseDto.Fail(dto.RequestId, ErrorCodes.InvalidPayload, "规整尺寸参数超出允许范围。");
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

            try
            {
                var normalized = await _documentAdapter.NormalizeSizeAsync(snapshot, new NormalizeSizeOptions
                {
                    Width = width,
                    Height = height,
                    OutlineWidth = outlineWidth,
                    LockRatio = dto.Payload.Value<bool?>("lockRatio") ?? false
                }, token).ConfigureAwait(false);

                _eventBus.Publish(EventDto.Create(EventTypes.TaskCompleted, new JObject
                {
                    ["action"] = Actions.NormalizeSize,
                    ["normalized"] = normalized
                }));

                return ResponseDto.Ok(dto.RequestId, new JObject { ["normalized"] = normalized });
            }
            catch (System.OperationCanceledException)
            {
                _eventBus.Publish(EventDto.Create(EventTypes.TaskFailed, new JObject
                {
                    ["action"] = Actions.NormalizeSize,
                    ["errorCode"] = ErrorCodes.TaskCancelled,
                    ["message"] = "规整尺寸已取消。"
                }));
                return ResponseDto.Fail(dto.RequestId, ErrorCodes.TaskCancelled, "规整尺寸已取消。");
            }
            catch (System.Exception ex)
            {
                _logger.Error("Normalize size failed.", ex);
                _eventBus.Publish(EventDto.Create(EventTypes.TaskFailed, new JObject
                {
                    ["action"] = Actions.NormalizeSize,
                    ["errorCode"] = ErrorCodes.ComException,
                    ["message"] = "CorelDRAW 规整尺寸操作失败。"
                }));
                return ResponseDto.Fail(dto.RequestId, ErrorCodes.ComException, "CorelDRAW 规整尺寸操作失败。");
            }
        }

        private static bool IsValidPositiveSize(double? value)
        {
            return value == null || (!double.IsNaN(value.Value) && !double.IsInfinity(value.Value) && value.Value > 0);
        }

        private static bool IsValidOutlineWidth(double? value)
        {
            return value == null || (!double.IsNaN(value.Value) && !double.IsInfinity(value.Value) && value.Value >= 0);
        }
    }
}
