using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;
using Moyu.Cdr.Bridge.DTO;
using Moyu.Cdr.Core.Host;
using Moyu.Cdr.Core.Selection;
using Moyu.Cdr.Core.Validators;
using Moyu.Cdr.Infrastructure.Logging;
using Moyu.Cdr.Shared;

namespace Moyu.Cdr.Core.Tools.ConvertText
{
    public sealed class DetectConvertTextService : IToolService
    {
        private readonly ICorelDocumentAdapter _documentAdapter;
        private readonly ISelectionSnapshotService _selectionSnapshotService;
        private readonly ToolRequestValidator _validator;
        private readonly ILogger _logger;

        public DetectConvertTextService(
            ICorelDocumentAdapter documentAdapter,
            ISelectionSnapshotService selectionSnapshotService,
            ToolRequestValidator validator,
            ILogger logger)
        {
            _documentAdapter = documentAdapter;
            _selectionSnapshotService = selectionSnapshotService;
            _validator = validator;
            _logger = logger;
        }

        public async Task<ResponseDto> ExecuteAsync(RequestDto dto, CancellationToken token)
        {
            var validationError = _validator.ValidateRangePayload(dto);
            if (validationError != null)
            {
                return CreateRuntimeResponse(dto.RequestId, RuntimeState.Error, validationError);
            }

            var includeText = dto.Payload.Value<bool?>("includeText") ?? true;
            var includeOutline = dto.Payload.Value<bool?>("includeOutline") ?? true;
            var includeShape = dto.Payload.Value<bool?>("includeShape") ?? false;
            if (!includeText && !includeOutline && !includeShape)
            {
                return CreateRuntimeResponse(dto.RequestId, RuntimeState.NoTargetObject, null, "至少选择一种处理类型。");
            }

            if (!_documentAdapter.HasOpenDocument)
            {
                return CreateRuntimeResponse(dto.RequestId, RuntimeState.NoDocument, ErrorCodes.NoDocument);
            }

            var range = dto.Payload.Value<string>("range") ?? ToolRange.Selection.ToString();
            var includeHidden = dto.Payload.Value<bool?>("includeHidden") ?? false;
            Enum.TryParse(range, true, out ToolRange parsedRange);

            SelectionSnapshot? snapshot = null;
            if (parsedRange == ToolRange.Selection)
            {
                snapshot = await _selectionSnapshotService.CaptureAsync(token).ConfigureAwait(false);
                if (snapshot.ShapeIds.Count == 0)
                {
                    return CreateRuntimeResponse(dto.RequestId, RuntimeState.NoSelection, ErrorCodes.EmptySelection);
                }

                if (!await _documentAdapter.CanResolveSelectionSnapshotAsync(snapshot, token).ConfigureAwait(false))
                {
                    _logger.Warn("Detect convert text selection snapshot could not be resolved; falling back to live selection range for grouped objects.");
                    snapshot = null;
                }
            }

            try
            {
                var shapes = await _documentAdapter
                    .GetShapeSnapshotsAsync(parsedRange, snapshot, includeHidden, token)
                    .ConfigureAwait(false);
                var textCount = shapes.Count(shape => shape.IsText);
                var outlineCount = shapes.Count(shape => shape.HasOutline);
                var shapeCount = shapes.Count(shape => shape.IsPresetShape);
                if (shapes.Count == 0)
                {
                    return CreateRuntimeResponse(dto.RequestId, RuntimeState.EmptyDocument, ErrorCodes.EmptyDocument);
                }

                var selectedTargetCount =
                    (includeText ? textCount : 0)
                    + (includeOutline ? outlineCount : 0)
                    + (includeShape ? shapeCount : 0);
                var state = selectedTargetCount > 0 ? RuntimeState.Ready : RuntimeState.NoTargetObject;

                return CreateRuntimeResponse(
                    dto.RequestId,
                    state,
                    null,
                    null,
                    new JObject
                    {
                        ["total"] = shapes.Count,
                        ["targetCount"] = selectedTargetCount,
                        ["textCount"] = textCount,
                        ["outlineCount"] = outlineCount,
                        ["shapeCount"] = shapeCount
                    });
            }
            catch (OperationCanceledException)
            {
                return CreateRuntimeResponse(dto.RequestId, RuntimeState.Ready, ErrorCodes.TaskCancelled);
            }
            catch (Exception ex)
            {
                _logger.Error("Detect convert text failed.", ex);
                return CreateRuntimeResponse(dto.RequestId, RuntimeState.Error, ErrorCodes.ComException);
            }
        }

        private static ResponseDto CreateRuntimeResponse(
            string requestId,
            RuntimeState state,
            string? errorCode,
            string? message = null,
            JObject? payload = null)
        {
            var result = new RuntimeStateResult(
                state,
                string.IsNullOrWhiteSpace(message) ? RuntimeStateMapper.FormatMessage(state, errorCode) : message!,
                errorCode);
            var responsePayload = payload ?? new JObject();
            responsePayload["runtimeState"] = result.State.ToString();
            responsePayload["runtimeMessage"] = result.Message;
            if (!string.IsNullOrWhiteSpace(result.ErrorCode))
            {
                responsePayload["errorCode"] = result.ErrorCode;
            }

            return ResponseDto.Ok(requestId, responsePayload, result.Message);
        }
    }
}
