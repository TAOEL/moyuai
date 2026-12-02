using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;
using Moyu.Cdr.Bridge.DTO;
using Moyu.Cdr.Core.Host;
using Moyu.Cdr.Core.Selection;
using Moyu.Cdr.Infrastructure.Logging;
using Moyu.Cdr.Shared;

namespace Moyu.Cdr.Core.Tools.Layout
{
    public sealed class BatchLayoutSelectionService
    {
        private readonly ICorelDocumentAdapter _documentAdapter;
        private readonly ISelectionSnapshotService _selectionSnapshotService;
        private readonly ILogger _logger;

        public BatchLayoutSelectionService(
            ICorelDocumentAdapter documentAdapter,
            ISelectionSnapshotService selectionSnapshotService,
            ILogger logger)
        {
            _documentAdapter = documentAdapter;
            _selectionSnapshotService = selectionSnapshotService;
            _logger = logger;
        }

        public async Task<ResponseDto> CaptureTemplateAsync(RequestDto dto, CancellationToken token)
        {
            if (!_documentAdapter.HasOpenDocument && !AllowsLazyHostResolution(_documentAdapter))
            {
                return ResponseDto.Fail(dto.RequestId, ErrorCodes.NoDocument, "当前没有打开 CorelDRAW 文档。");
            }

            var snapshot = await CaptureSelectionForExplicitActionAsync(dto.RequestId, token).ConfigureAwait(false);
            if (snapshot == null)
            {
                return ResponseDto.Fail(dto.RequestId, ErrorCodes.NoDocument, "当前没有打开 CorelDRAW 文档。");
            }

            if (snapshot.ShapeIds.Count == 0)
            {
                return ResponseDto.Fail(dto.RequestId, ErrorCodes.EmptySelection, "请先框选需要作为模板的区域。");
            }

            if (false && !await _documentAdapter.CanResolveSelectionSnapshotAsync(snapshot, token).ConfigureAwait(false))
            {
                return ResponseDto.Fail(dto.RequestId, ErrorCodes.EmptySelection, "已选模板对象已失效，请重新框选。");
            }

            return ResponseDto.Ok(dto.RequestId, new JObject
            {
                ["templateShapeIds"] = new JArray(snapshot.ShapeIds),
                ["selectionCount"] = snapshot.ShapeIds.Count
            }, "模板已标记。");
        }

        public async Task<ResponseDto> BindSelectionAsync(RequestDto dto, CancellationToken token)
        {
            if (!_documentAdapter.HasOpenDocument && !AllowsLazyHostResolution(_documentAdapter))
            {
                return ResponseDto.Fail(dto.RequestId, ErrorCodes.NoDocument, "当前没有打开 CorelDRAW 文档。");
            }

            var field = dto.Payload.Value<string>("field")?.Trim();
            var targetType = dto.Payload.Value<string>("targetType")?.Trim().ToLowerInvariant();
            if (string.IsNullOrWhiteSpace(field) || !IsKnownTargetType(targetType))
            {
                return ResponseDto.Fail(dto.RequestId, ErrorCodes.InvalidPayload, "绑定字段或绑定类型无效。");
            }

            var snapshot = await CaptureSelectionForExplicitActionAsync(dto.RequestId, token).ConfigureAwait(false);
            if (snapshot == null)
            {
                return ResponseDto.Fail(dto.RequestId, ErrorCodes.NoDocument, "当前没有打开 CorelDRAW 文档。");
            }

            if (snapshot.ShapeIds.Count == 0)
            {
                return ResponseDto.Fail(dto.RequestId, ErrorCodes.EmptySelection, "请先在 CDR 中选中要绑定的对象。");
            }

            if (false && !await _documentAdapter.CanResolveSelectionSnapshotAsync(snapshot, token).ConfigureAwait(false))
            {
                return ResponseDto.Fail(dto.RequestId, ErrorCodes.EmptySelection, "已选绑定对象已失效，请重新选择。");
            }

            var shapes = await _documentAdapter
                .GetBatchLayoutShapeSnapshotsAsync(snapshot, includeHidden: false, token)
                .ConfigureAwait(false);
            if (shapes.Count == 0)
            {
                return ResponseDto.Fail(dto.RequestId, ErrorCodes.EmptySelection,
                    targetType == "image"
                        ? "请先在 CDR 中选中用于放置图片的非文本占位对象，再点击该表头绑定为图片。"
                        : "请先在 CDR 中选中要绑定的文本对象，再点击该表头绑定为文本。");
            }

            if (targetType == "text")
            {
                if (shapes.Any(shape => !shape.IsText))
                {
                    return ResponseDto.Fail(dto.RequestId, ErrorCodes.InvalidPayload, "请选择文本对象。");
                }

                if (snapshot.ShapeIds.Count != 1 || shapes.Count != 1)
                {
                    return ResponseDto.Fail(dto.RequestId, ErrorCodes.InvalidPayload, "请选择单个文本。");
                }
            }

            if (targetType == "image")
            {
                if (shapes.Any(shape => shape.IsText))
                {
                    return ResponseDto.Fail(dto.RequestId, ErrorCodes.InvalidPayload, "请选择图片占位对象。");
                }

                if (snapshot.ShapeIds.Count != 1 || shapes.Count != 1)
                {
                    return ResponseDto.Fail(dto.RequestId, ErrorCodes.InvalidPayload, "请选择单个占位对象。");
                }

                var shape = shapes[0];
                if (!IsSupportedImagePlaceholder(shape))
                {
                    return ResponseDto.Fail(dto.RequestId, ErrorCodes.InvalidPayload, "不支持该对象。");
                }
            }

            try
            {
                await _documentAdapter.BindBatchLayoutSelectionAsync(snapshot, field!, targetType!, token).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                _logger.Error("Batch layout bind selection failed.", ex);
                return ResponseDto.Fail(dto.RequestId, ErrorCodes.ComException, "CorelDRAW 绑定操作失败。");
            }

            return ResponseDto.Ok(dto.RequestId, new JObject
            {
                ["field"] = field,
                ["targetType"] = targetType,
                ["selectionCount"] = snapshot.ShapeIds.Count,
                ["shapeIds"] = new JArray(snapshot.ShapeIds)
            }, "已完成绑定。");
        }

        private async Task<SelectionSnapshot?> CaptureSelectionForExplicitActionAsync(string requestId, CancellationToken token)
        {
            try
            {
                return await _selectionSnapshotService.CaptureAsync(token).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                _logger.Error("Batch layout selection capture failed: " + requestId, ex);
                return null;
            }
        }

        private static bool IsKnownTargetType(string? value)
        {
            return string.Equals(value, "text", StringComparison.OrdinalIgnoreCase)
                || string.Equals(value, "image", StringComparison.OrdinalIgnoreCase);
        }

        private static bool IsSupportedImagePlaceholder(CorelShapeSnapshot shape)
        {
            if (shape.IsPowerClipContainer)
            {
                return true;
            }

            switch (shape.ShapeType)
            {
                case 1:  // cdrRectangleShape
                case 2:  // cdrEllipseShape
                case 3:  // cdrCurveShape
                case 4:  // cdrPolygonShape
                case 5:  // cdrBitmapShape
                case 21: // cdrCustomShape
                case 26: // cdrPerfectShape
                    return true;
                default:
                    return false;
            }
        }

        private static bool AllowsLazyHostResolution(ICorelDocumentAdapter adapter)
        {
            var typeName = adapter.GetType().FullName ?? string.Empty;
            return typeName.StartsWith("Moyu.Cdr.Host.Environment.", StringComparison.Ordinal);
        }
    }
}
