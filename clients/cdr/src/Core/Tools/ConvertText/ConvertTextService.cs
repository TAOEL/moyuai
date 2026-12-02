using System;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;
using Moyu.Cdr.Bridge.DTO;
using Moyu.Cdr.Bridge.Events;
using Moyu.Cdr.Core.Host;
using Moyu.Cdr.Core.Selection;
using Moyu.Cdr.Core.Validators;
using Moyu.Cdr.Infrastructure.Config;
using Moyu.Cdr.Infrastructure.Logging;
using Moyu.Cdr.Shared;

namespace Moyu.Cdr.Core.Tools.ConvertText
{
    public sealed class ConvertTextService : IToolService
    {
        private readonly ICorelDocumentAdapter _documentAdapter;
        private readonly ISelectionSnapshotService _selectionSnapshotService;
        private readonly ToolRequestValidator _validator;
        private readonly EventBus _eventBus;
        private readonly PluginConfig _config;
        private readonly ILogger _logger;

        public ConvertTextService(
            ICorelDocumentAdapter documentAdapter,
            ISelectionSnapshotService selectionSnapshotService,
            ToolRequestValidator validator,
            EventBus eventBus,
            PluginConfig config,
            ILogger logger)
        {
            _documentAdapter = documentAdapter;
            _selectionSnapshotService = selectionSnapshotService;
            _validator = validator;
            _eventBus = eventBus;
            _config = config;
            _logger = logger;
        }

        public async Task<ResponseDto> ExecuteAsync(RequestDto dto, CancellationToken token)
        {
            _logger.Info("Convert text request received: requestId=" + dto.RequestId + ", payload=" + dto.Payload.ToString(Newtonsoft.Json.Formatting.None));
            var validationError = _validator.ValidateRangePayload(dto);
            if (validationError != null)
            {
                _logger.Warn("Convert text payload validation failed: " + validationError);
                return ResponseDto.Fail(dto.RequestId, validationError, "转曲参数不正确。");
            }

            if (!_documentAdapter.HasOpenDocument)
            {
                _logger.Warn("Convert text blocked: document adapter reports no open CorelDRAW document.");
                return ResponseDto.Fail(dto.RequestId, ErrorCodes.NoDocument, "当前没有打开的 CorelDRAW 文档。");
            }

            var range = dto.Payload.Value<string>("range") ?? ToolRange.Selection.ToString();
            var includeHidden = dto.Payload.Value<bool?>("includeHidden") ?? false;
            var options = new ConvertTextOptions(
                includeHidden,
                dto.Payload.Value<bool?>("includeText") ?? true,
                dto.Payload.Value<bool?>("includeOutline") ?? true,
                dto.Payload.Value<bool?>("includeShape") ?? false);
            SelectionSnapshot? snapshot = null;

            if (!options.IncludeText && !options.IncludeOutline && !options.IncludeShape)
            {
                return ResponseDto.Fail(dto.RequestId, ErrorCodes.InvalidPayload, "至少选择一种转曲类型。");
            }

            if (!Enum.TryParse(range, true, out ToolRange parsedRange))
            {
                parsedRange = ToolRange.Selection;
            }

            if (parsedRange == ToolRange.Selection)
            {
                var captureStopwatch = Stopwatch.StartNew();
                snapshot = await _selectionSnapshotService.CaptureAsync(token).ConfigureAwait(false);
                captureStopwatch.Stop();

                if (snapshot.ShapeIds.Count == 0)
                {
                    _logger.Info(
                        "Convert text selection snapshot is empty; falling back to live CorelDRAW selection range: selectionCaptureMs="
                        + captureStopwatch.ElapsedMilliseconds);
                    snapshot = null;
                }
                else
                {
                    var resolveStopwatch = Stopwatch.StartNew();
                    var canResolveSnapshot = await _documentAdapter.CanResolveSelectionSnapshotAsync(snapshot, token).ConfigureAwait(false);
                    resolveStopwatch.Stop();

                    if (canResolveSnapshot)
                    {
                        _logger.Info(
                            "Convert text using resolved selection snapshot: selectionSnapshotCount=" + snapshot.ShapeIds.Count
                            + ", selectionCaptureMs=" + captureStopwatch.ElapsedMilliseconds
                            + ", selectionResolveMs=" + resolveStopwatch.ElapsedMilliseconds
                            + ", selectionMode=snapshot");
                    }
                    else
                    {
                        _logger.Warn(
                            "Convert text selection snapshot could not be resolved; falling back to live CorelDRAW selection range: selectionSnapshotCount="
                            + snapshot.ShapeIds.Count
                            + ", selectionCaptureMs=" + captureStopwatch.ElapsedMilliseconds
                            + ", selectionResolveMs=" + resolveStopwatch.ElapsedMilliseconds
                            + ", selectionMode=liveFallback");
                        snapshot = null;
                    }
                }
            }

            try
            {
                var result = await _documentAdapter.ConvertTextAsync(
                    parsedRange,
                    snapshot,
                    options,
                    _config.BatchSize,
                    PublishProgress,
                    token).ConfigureAwait(false);

                _logger.Info(
                    "Convert text completed: converted=" + result.Converted
                    + ", skipped=" + result.Skipped
                    + ", total=" + result.Total
                    + ", textCount=" + result.TextCount
                    + ", outlineCount=" + result.OutlineCount
                    + ", shapeCount=" + result.ShapeCount);
                if (result.Total == 0)
                {
                    _logger.Warn("Convert text blocked: active document has no content objects.");
                    PublishFailed(ErrorCodes.EmptyDocument, "当前文档没有内容对象。");
                    return ResponseDto.Fail(dto.RequestId, ErrorCodes.EmptyDocument, "当前文档没有内容对象。");
                }

                PublishCompleted(result);
                return ResponseDto.Ok(dto.RequestId, new JObject
                {
                    ["converted"] = result.Converted,
                    ["skipped"] = result.Skipped,
                    ["total"] = result.Total,
                    ["textCount"] = result.TextCount,
                    ["outlineCount"] = result.OutlineCount,
                    ["shapeCount"] = result.ShapeCount
                }, "转曲完成。");
            }
            catch (OperationCanceledException)
            {
                PublishFailed(ErrorCodes.TaskCancelled, "转曲已取消。");
                return ResponseDto.Fail(dto.RequestId, ErrorCodes.TaskCancelled, "转曲已取消。");
            }
            catch (Exception ex)
            {
                _logger.Error("Convert text failed.", ex);
                PublishFailed(ErrorCodes.ComException, "CorelDRAW 转曲操作失败。");
                return ResponseDto.Fail(dto.RequestId, ErrorCodes.ComException, "CorelDRAW 转曲操作失败。");
            }
        }

        private void PublishProgress(ConvertTextResult result)
        {
            _eventBus.Publish(EventDto.Create(EventTypes.TaskProgress, new JObject
            {
                ["action"] = Actions.ConvertText,
                ["converted"] = result.Converted,
                ["skipped"] = result.Skipped,
                ["total"] = result.Total,
                ["textCount"] = result.TextCount,
                ["outlineCount"] = result.OutlineCount,
                ["shapeCount"] = result.ShapeCount
            }));
        }

        private void PublishCompleted(ConvertTextResult result)
        {
            _eventBus.Publish(EventDto.Create(EventTypes.TaskCompleted, new JObject
            {
                ["action"] = Actions.ConvertText,
                ["converted"] = result.Converted,
                ["skipped"] = result.Skipped,
                ["total"] = result.Total,
                ["textCount"] = result.TextCount,
                ["outlineCount"] = result.OutlineCount,
                ["shapeCount"] = result.ShapeCount
            }));
        }

        private void PublishFailed(string errorCode, string message)
        {
            _eventBus.Publish(EventDto.Create(EventTypes.TaskFailed, new JObject
            {
                ["action"] = Actions.ConvertText,
                ["errorCode"] = errorCode,
                ["message"] = message
            }));
        }
    }
}
