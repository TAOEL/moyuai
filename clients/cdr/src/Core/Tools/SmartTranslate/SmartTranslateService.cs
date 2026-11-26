using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;
using Moyu.Cdr.Bridge.DTO;
using Moyu.Cdr.Bridge.Events;
using Moyu.Cdr.Core.Host;
using Moyu.Cdr.Core.Selection;
using Moyu.Cdr.Infrastructure.Config;
using Moyu.Cdr.Infrastructure.Logging;
using Moyu.Cdr.Shared;

namespace Moyu.Cdr.Core.Tools.SmartTranslate
{
    public sealed class SmartTranslateService
    {
        private const int MaxInputLength = 12000;

        private readonly ICorelDocumentAdapter _documentAdapter;
        private readonly ISelectionSnapshotService _selectionSnapshotService;
        private readonly ITranslationClient _translationClient;
        private readonly EventBus _eventBus;
        private readonly PluginConfig _config;
        private readonly ILogger _logger;
        private readonly ILocalOcrClient? _localOcrClient;

        public SmartTranslateService(
            ICorelDocumentAdapter documentAdapter,
            ISelectionSnapshotService selectionSnapshotService,
            ITranslationClient translationClient,
            EventBus eventBus,
            PluginConfig config,
            ILogger logger,
            ILocalOcrClient? localOcrClient = null)
        {
            _documentAdapter = documentAdapter;
            _selectionSnapshotService = selectionSnapshotService;
            _translationClient = translationClient;
            _eventBus = eventBus;
            _config = config;
            _logger = logger;
            _localOcrClient = localOcrClient;
        }

        public async Task<ResponseDto> ReadSelectionTextAsync(RequestDto dto, CancellationToken token)
        {
            if (!_documentAdapter.HasOpenDocument)
            {
                return ResponseDto.Fail(dto.RequestId, ErrorCodes.NoDocument, "当前没有打开的 CorelDRAW 文档。");
            }

            var autoCorrect = dto.Payload.Value<bool?>("autoCorrect") ?? _config.SmartTranslate.OcrAutoCorrect;
            var snapshot = await _selectionSnapshotService.CaptureAsync(token).ConfigureAwait(false);
            if (snapshot.ShapeIds.Count == 0)
            {
                return ResponseDto.Fail(dto.RequestId, ErrorCodes.EmptySelection, "请先选择要读取的文本对象。");
            }

            try
            {
                var shapes = await _documentAdapter
                    .GetShapeSnapshotsAsync(ToolRange.Selection, snapshot, includeHidden: false, token)
                    .ConfigureAwait(false);
                if (shapes.Count == 0)
                {
                    var fallbackText = await _documentAdapter.GetSelectionTextAsync(snapshot, token).ConfigureAwait(false);
                    if (!string.IsNullOrWhiteSpace(fallbackText))
                    {
                    return ResponseDto.Ok(dto.RequestId, new JObject
                    {
                        ["text"] = string.Empty,
                        ["recognitionMode"] = "alreadyText"
                    }, "当前选区已是可编辑文字，无需 OCR。");
                    }

                    return await RecognizeSelectionImageAsync(dto.RequestId, snapshot, autoCorrect, token).ConfigureAwait(false);
                }

                if (shapes.Any(shape => !shape.IsText))
                {
                    return await RecognizeSelectionImageAsync(dto.RequestId, snapshot, autoCorrect, token).ConfigureAwait(false);
                }

                var text = await _documentAdapter.GetSelectionTextAsync(snapshot, token).ConfigureAwait(false);
                if (string.IsNullOrWhiteSpace(text))
                {
                    return ResponseDto.Fail(dto.RequestId, ErrorCodes.EmptySelection, "选区中没有可读取的文本。");
                }

                return ResponseDto.Ok(dto.RequestId, new JObject
                {
                    ["text"] = string.Empty,
                    ["recognitionMode"] = "alreadyText"
                }, "当前选区已是可编辑文字，无需 OCR。");
            }
            catch (OperationCanceledException)
            {
                return ResponseDto.Fail(dto.RequestId, ErrorCodes.TaskCancelled, "读取选中文本已取消。");
            }
            catch (Exception ex)
            {
                _logger.Error("Smart translate read selected text failed.", ex);
                return ResponseDto.Fail(dto.RequestId, ErrorCodes.ComException, "读取选中文本失败。");
            }
        }

        private async Task<ResponseDto> RecognizeSelectionImageAsync(string requestId, SelectionSnapshot snapshot, bool autoCorrect, CancellationToken token)
        {
            var result = await _documentAdapter.CaptureSelectionImageAsync(snapshot, token).ConfigureAwait(false);
            if (string.IsNullOrWhiteSpace(result.ImageData))
            {
                return ResponseDto.Ok(requestId, new JObject
                {
                    ["imageData"] = string.Empty,
                    ["mimeType"] = string.Empty,
                    ["ocrConfigured"] = false,
                    ["recognitionMode"] = "selectionImage"
                }, "\u9009\u4e2d\u5bf9\u8c61\u5df2\u6309\u56fe\u7247\u5904\u7406\uff0c\u4f46 OCR \u672a\u8fd4\u56de\u53ef\u7528\u56fe\u50cf\u3002");
            }

            var response = await RecognizeCapturedImageAsync(requestId, result.ImageData, result.MimeType, result, autoCorrect, token).ConfigureAwait(false);
            if (response.Payload != null)
            {
                response.Payload["recognitionMode"] = "selectionImage";
            }

            return response;
        }

        public async Task<ResponseDto> CaptureSelectionImageAsync(RequestDto dto, CancellationToken token)
        {
            var autoCorrect = dto.Payload.Value<bool?>("autoCorrect") ?? _config.SmartTranslate.OcrAutoCorrect;
            var payloadImageData = (dto.Payload.Value<string>("imageData") ?? string.Empty).Trim();
            if (!string.IsNullOrWhiteSpace(payloadImageData))
            {
                var payloadMimeType = (dto.Payload.Value<string>("mimeType") ?? "image/png").Trim();
                return await RecognizeCapturedImageAsync(dto.RequestId, payloadImageData, payloadMimeType, null, autoCorrect, token).ConfigureAwait(false);
            }

            if (!_documentAdapter.HasOpenDocument)
            {
                return ResponseDto.Fail(dto.RequestId, ErrorCodes.NoDocument, "当前没有打开的 CorelDRAW 文档。");
            }

            var snapshot = await _selectionSnapshotService.CaptureAsync(token).ConfigureAwait(false);
            if (snapshot.ShapeIds.Count == 0)
            {
                return ResponseDto.Fail(dto.RequestId, ErrorCodes.EmptySelection, "请先选择要截图识别的对象。");
            }

            try
            {
                var result = await _documentAdapter.CaptureSelectionImageAsync(snapshot, token).ConfigureAwait(false);
                if (string.IsNullOrWhiteSpace(result.ImageData))
                {
                    return ResponseDto.Ok(dto.RequestId, new JObject
                    {
                        ["imageData"] = string.Empty,
                        ["mimeType"] = string.Empty,
                        ["ocrConfigured"] = false
                    }, "截图识别未配置。");
                }

                return await RecognizeCapturedImageAsync(dto.RequestId, result.ImageData, result.MimeType, result, autoCorrect, token).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                return ResponseDto.Fail(dto.RequestId, ErrorCodes.TaskCancelled, "截图获取已取消。");
            }
            catch (Exception ex)
            {
                _logger.Error("Smart translate capture selection image failed.", ex);
                return ResponseDto.Fail(dto.RequestId, ErrorCodes.ComException, "截图获取或识别失败。");
            }
        }

        private async Task<ResponseDto> RecognizeCapturedImageAsync(string requestId, string imageData, string mimeType, SmartTranslateCaptureResult? capture, bool autoCorrect, CancellationToken token)
        {
            if (string.Equals(_config.SmartTranslate.OcrEngine, OcrEngineOptions.RapidOcr, StringComparison.OrdinalIgnoreCase))
            {
                return await RecognizeWithLocalOcrAsync(requestId, imageData, mimeType, capture, autoCorrect, token).ConfigureAwait(false);
            }

            if (!TryBuildVisionOptions(out var options, out var validationMessage))
            {
                return ResponseDto.Ok(requestId, new JObject
                {
                    ["imageData"] = imageData,
                    ["mimeType"] = mimeType,
                    ["ocrConfigured"] = false
                }, validationMessage);
            }

            var ocrResult = await _translationClient.ExtractTextFromImageAsync(options, imageData, mimeType, token).ConfigureAwait(false);
            if (string.IsNullOrWhiteSpace(ocrResult.OutputText))
            {
                return ResponseDto.Fail(requestId, ErrorCodes.Unknown, "截图识别没有返回可用文本。");
            }

            var payload = new JObject
            {
                ["imageData"] = imageData,
                ["mimeType"] = mimeType,
                ["text"] = ocrResult.OutputText,
                ["ocrConfigured"] = true,
                ["provider"] = ocrResult.Provider,
                ["model"] = ocrResult.Model
            };
            AppendOcrLayoutPayload(payload, ocrResult.OcrLayoutLines, capture, ocrResult.OcrCoordinateSystem);
            return ResponseDto.Ok(requestId, payload, "已识别截图文本。");
        }

        private async Task<ResponseDto> RecognizeWithLocalOcrAsync(
            string requestId,
            string imageData,
            string mimeType,
            SmartTranslateCaptureResult? capture,
            bool autoCorrect,
            CancellationToken token)
        {
            if (_localOcrClient == null || !_localOcrClient.IsAvailable)
            {
                return ResponseDto.Fail(requestId, ErrorCodes.InvalidPayload, "本地 OCR 组件未安装，请重新安装 Moyu.Cdr 后重试。");
            }

            try
            {
                var result = await _localOcrClient
                    .ExtractTextFromImageAsync(imageData, mimeType, autoCorrect, token)
                    .ConfigureAwait(false);
                if (string.IsNullOrWhiteSpace(result.OutputText))
                {
                    return ResponseDto.Fail(requestId, ErrorCodes.Unknown, "本地 OCR 没有返回可用文本。");
                }

                var payload = new JObject
                {
                    ["imageData"] = imageData,
                    ["mimeType"] = mimeType,
                    ["text"] = result.OutputText,
                    ["ocrConfigured"] = true,
                    ["provider"] = result.Provider,
                    ["model"] = result.Model,
                    ["ocrEngine"] = OcrEngineOptions.RapidOcr
                };
                AppendOcrLayoutPayload(payload, result.OcrLayoutLines, capture, result.OcrCoordinateSystem);
                return ResponseDto.Ok(requestId, payload, "已使用本地 OCR 识别截图文本。");
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                _logger.Error("RapidOCR recognition failed.", ex);
                return ResponseDto.Fail(requestId, ErrorCodes.Unknown, ex.Message);
            }
        }

        public async Task<ResponseDto> RunAsync(RequestDto dto, CancellationToken token)
        {
            if (!TryBuildOptions(dto, out var options, out var validationMessage))
            {
                return ResponseDto.Fail(dto.RequestId, ErrorCodes.InvalidPayload, validationMessage);
            }

            try
            {
                var result = await _translationClient.TranslateAsync(options, token).ConfigureAwait(false);
                var payload = new JObject
                {
                    ["action"] = Actions.SmartTranslateRun,
                    ["mode"] = options.Mode,
                    ["sourceLanguage"] = options.SourceLanguage,
                    ["targetLanguage"] = options.TargetLanguage,
                    ["outputText"] = result.OutputText,
                    ["provider"] = result.Provider,
                    ["model"] = result.Model,
                    ["pointsUsed"] = 1,
                    ["pointsTotal"] = 10
                };

                _eventBus.Publish(EventDto.Create(EventTypes.TaskCompleted, payload));
                return ResponseDto.Ok(dto.RequestId, payload, "翻译完成。");
            }
            catch (OperationCanceledException)
            {
                PublishFailed(Actions.SmartTranslateRun, ErrorCodes.TaskCancelled, "翻译已取消。");
                return ResponseDto.Fail(dto.RequestId, ErrorCodes.TaskCancelled, "翻译已取消。");
            }
            catch (InvalidOperationException ex)
            {
                _logger.Warn("Smart translate configuration or request failed: " + ex.Message);
                PublishFailed(Actions.SmartTranslateRun, ErrorCodes.InvalidPayload, ex.Message);
                return ResponseDto.Fail(dto.RequestId, ErrorCodes.InvalidPayload, ex.Message);
            }
            catch (Exception ex)
            {
                _logger.Error("Smart translate request failed.", ex);
                PublishFailed(Actions.SmartTranslateRun, ErrorCodes.Unknown, "翻译请求失败。");
                return ResponseDto.Fail(dto.RequestId, ErrorCodes.Unknown, "翻译请求失败。");
            }
        }

        public async Task<ResponseDto> ApplyTextAsync(RequestDto dto, CancellationToken token)
        {
            if (!_documentAdapter.HasOpenDocument)
            {
                return ResponseDto.Fail(dto.RequestId, ErrorCodes.NoDocument, "当前没有打开的 CorelDRAW 文档。");
            }

            var text = (dto.Payload.Value<string>("text") ?? string.Empty).Trim();
            if (string.IsNullOrWhiteSpace(text))
            {
                return ResponseDto.Fail(dto.RequestId, ErrorCodes.InvalidPayload, "请先选择要应用的译文。");
            }

            var snapshot = await _selectionSnapshotService.CaptureAsync(token).ConfigureAwait(false);
            if (snapshot.ShapeIds.Count == 0)
            {
                return ResponseDto.Fail(dto.RequestId, ErrorCodes.EmptySelection, "请先选择要替换的文本对象。");
            }

            try
            {
                var result = await _documentAdapter.ReplaceSelectionTextAsync(snapshot, text, token).ConfigureAwait(false);
                var payload = new JObject
                {
                    ["action"] = Actions.SmartTranslateApplyText,
                    ["updatedTextCount"] = result.UpdatedTextCount,
                    ["scannedTextCount"] = result.ScannedTextCount
                };
                _eventBus.Publish(EventDto.Create(EventTypes.TaskCompleted, payload));
                return ResponseDto.Ok(dto.RequestId, payload, "译文已替换到选中文本。");
            }
            catch (OperationCanceledException)
            {
                PublishFailed(Actions.SmartTranslateApplyText, ErrorCodes.TaskCancelled, "应用译文已取消。");
                return ResponseDto.Fail(dto.RequestId, ErrorCodes.TaskCancelled, "应用译文已取消。");
            }
            catch (Exception ex)
            {
                _logger.Error("Smart translate apply text failed.", ex);
                PublishFailed(Actions.SmartTranslateApplyText, ErrorCodes.ComException, "应用译文失败。");
                return ResponseDto.Fail(dto.RequestId, ErrorCodes.ComException, "应用译文失败。");
            }
        }

        public async Task<ResponseDto> InsertTextAsync(RequestDto dto, CancellationToken token)
        {
            if (!_documentAdapter.HasOpenDocument)
            {
                return ResponseDto.Fail(dto.RequestId, ErrorCodes.NoDocument, "当前没有打开的 CorelDRAW 文档。");
            }

            var text = (dto.Payload.Value<string>("text") ?? string.Empty).Trim();
            if (string.IsNullOrWhiteSpace(text))
            {
                return ResponseDto.Fail(dto.RequestId, ErrorCodes.InvalidPayload, "请先选择要插入的译文。");
            }

            try
            {
                SelectionSnapshot? snapshot = null;
                var useSelectionOrigin = dto.Payload.Value<bool?>("useSelectionOrigin") == true;
                if (useSelectionOrigin)
                {
                    snapshot = await _selectionSnapshotService.CaptureAsync(token).ConfigureAwait(false);
                    if (snapshot.ShapeIds.Count == 0)
                    {
                        return ResponseDto.Fail(dto.RequestId, ErrorCodes.EmptySelection, "请选择要原位生成文字的对象。");
                    }
                    var layoutLines = ParseOcrLayoutLines(dto.Payload["ocrLayoutLines"]);
                    if (layoutLines.Count > 0 && TryReadOcrLayoutBounds(dto.Payload, out var imageWidth, out var imageHeight, out var selectionLeft, out var selectionTop, out var selectionWidth, out var selectionHeight))
                    {
                        layoutLines = NormalizeOcrLayoutLines(layoutLines, imageWidth, imageHeight, dto.Payload.Value<string>("ocrCoordinateSystem") ?? string.Empty);
                        var layoutResult = await _documentAdapter.InsertRecognizedTextLayoutAsync(
                            layoutLines,
                            snapshot,
                            imageWidth,
                            imageHeight,
                            selectionLeft,
                            selectionTop,
                            selectionWidth,
                            selectionHeight,
                            dto.Payload.Value<int?>("offsetX") ?? 0,
                            dto.Payload.Value<int?>("offsetY") ?? 0,
                            dto.Payload.Value<bool?>("deleteOriginal") == true,
                            dto.Payload.Value<string>("fontName") ?? string.Empty,
                            dto.Payload.Value<string>("textColor") ?? string.Empty,
                            token).ConfigureAwait(false);
                        if (layoutResult.CreatedShapeCount == 0)
                        {
                            return ResponseDto.Fail(dto.RequestId, ErrorCodes.Unknown, "\u672a\u80fd\u6309\u539f\u4f4d\u5e03\u5c40\u751f\u6210\u8bc6\u522b\u6587\u5b57\u3002");
                        }

                        var layoutPayload = new JObject
                        {
                            ["action"] = Actions.SmartTranslateInsertText,
                            ["createdShapeCount"] = layoutResult.CreatedShapeCount,
                            ["useSelectionOrigin"] = true,
                            ["layoutPreserved"] = true
                        };
                        _eventBus.Publish(EventDto.Create(EventTypes.TaskCompleted, layoutPayload));
                        return ResponseDto.Ok(dto.RequestId, layoutPayload, "\u5df2\u6309\u539f\u4f4d\u5e03\u5c40\u751f\u6210\u8bc6\u522b\u6587\u5b57\u3002");
                    }
                }

                var result = await _documentAdapter.InsertTranslatedTextAsync(
                    text,
                    snapshot,
                    dto.Payload.Value<int?>("offsetX") ?? 0,
                    dto.Payload.Value<int?>("offsetY") ?? 0,
                    dto.Payload.Value<bool?>("deleteOriginal") == true,
                    dto.Payload.Value<string>("fontName") ?? string.Empty,
                    dto.Payload.Value<string>("textColor") ?? string.Empty,
                    token).ConfigureAwait(false);
                if (result.CreatedShapeCount == 0)
                {
                    return ResponseDto.Fail(dto.RequestId, ErrorCodes.Unknown, "未能在画布中生成文字。");
                }

                var payload = new JObject
                {
                    ["action"] = Actions.SmartTranslateInsertText,
                    ["createdShapeCount"] = result.CreatedShapeCount,
                    ["useSelectionOrigin"] = useSelectionOrigin,
                    ["layoutPreserved"] = false
                };
                _eventBus.Publish(EventDto.Create(EventTypes.TaskCompleted, payload));
                return ResponseDto.Ok(dto.RequestId, payload, "译文已插入到画布。");
            }
            catch (OperationCanceledException)
            {
                PublishFailed(Actions.SmartTranslateInsertText, ErrorCodes.TaskCancelled, "插入译文已取消。");
                return ResponseDto.Fail(dto.RequestId, ErrorCodes.TaskCancelled, "插入译文已取消。");
            }
            catch (Exception ex)
            {
                _logger.Error("Smart translate insert text failed.", ex);
                PublishFailed(Actions.SmartTranslateInsertText, ErrorCodes.ComException, "插入译文失败。");
                return ResponseDto.Fail(dto.RequestId, ErrorCodes.ComException, "插入译文失败。");
            }
        }

        private static void AppendOcrLayoutPayload(JObject payload, IReadOnlyList<SmartTranslateOcrTextLine> lines, SmartTranslateCaptureResult? capture, string coordinateSystem)
        {
            if (lines.Count == 0 || capture == null || capture.ImageWidth <= 0 || capture.ImageHeight <= 0 || capture.SelectionWidth <= 0 || capture.SelectionHeight <= 0)
            {
                return;
            }

            var array = new JArray();
            foreach (var line in lines)
            {
                array.Add(new JObject
                {
                    ["text"] = line.Text,
                    ["left"] = line.Left,
                    ["top"] = line.Top,
                    ["width"] = line.Width,
                    ["height"] = line.Height,
                    ["confidence"] = line.Confidence,
                    ["color"] = line.Color,
                    ["angleDegrees"] = line.AngleDegrees,
                    ["polygon"] = new JArray(line.Polygon.Select(point => new JArray(point.X, point.Y)))
                });
            }

            payload["ocrLayoutLines"] = array;
            payload["ocrImageWidth"] = capture.ImageWidth;
            payload["ocrImageHeight"] = capture.ImageHeight;
            payload["ocrSelectionLeft"] = capture.SelectionLeft;
            payload["ocrSelectionTop"] = capture.SelectionTop;
            payload["ocrSelectionWidth"] = capture.SelectionWidth;
            payload["ocrSelectionHeight"] = capture.SelectionHeight;
            if (!string.IsNullOrWhiteSpace(coordinateSystem))
            {
                payload["ocrCoordinateSystem"] = coordinateSystem.Trim();
            }
        }

        private static IReadOnlyList<SmartTranslateOcrTextLine> ParseOcrLayoutLines(JToken? token)
        {
            var array = token as JArray;
            if (array == null)
            {
                return new SmartTranslateOcrTextLine[0];
            }

            var lines = new List<SmartTranslateOcrTextLine>();
            foreach (var item in array)
            {
                var text = (item.Value<string>("text") ?? string.Empty).Trim();
                var width = item.Value<double?>("width") ?? 0;
                var height = item.Value<double?>("height") ?? 0;
                if (string.IsNullOrWhiteSpace(text) || width <= 0 || height <= 0)
                {
                    continue;
                }

                lines.Add(new SmartTranslateOcrTextLine(
                    text,
                    item.Value<double?>("left") ?? 0,
                    item.Value<double?>("top") ?? 0,
                    width,
                    height,
                    item.Value<double?>("confidence") ?? 0,
                    item.Value<string>("color") ?? string.Empty,
                    ReadOcrPolygon(item["polygon"])));
            }

            return lines;
        }

        private static bool TryReadOcrLayoutBounds(JObject payload, out int imageWidth, out int imageHeight, out double selectionLeft, out double selectionTop, out double selectionWidth, out double selectionHeight)
        {
            imageWidth = payload.Value<int?>("ocrImageWidth") ?? 0;
            imageHeight = payload.Value<int?>("ocrImageHeight") ?? 0;
            selectionLeft = payload.Value<double?>("ocrSelectionLeft") ?? 0;
            selectionTop = payload.Value<double?>("ocrSelectionTop") ?? 0;
            selectionWidth = payload.Value<double?>("ocrSelectionWidth") ?? 0;
            selectionHeight = payload.Value<double?>("ocrSelectionHeight") ?? 0;
            return imageWidth > 0 && imageHeight > 0 && selectionWidth > 0 && selectionHeight > 0;
        }

        private static IReadOnlyList<OcrPoint> ReadOcrPolygon(JToken? token)
        {
            var points = new List<OcrPoint>();
            foreach (var item in token as JArray ?? new JArray())
            {
                if (item is not JArray point || point.Count < 2)
                {
                    continue;
                }

                points.Add(new OcrPoint(
                    point[0]?.Value<double>() ?? 0,
                    point[1]?.Value<double>() ?? 0));
            }

            return points;
        }

        private static IReadOnlyList<SmartTranslateOcrTextLine> NormalizeOcrLayoutLines(IReadOnlyList<SmartTranslateOcrTextLine> lines, int imageWidth, int imageHeight)
        {
            return NormalizeOcrLayoutLines(lines, imageWidth, imageHeight, string.Empty);
        }

        private static IReadOnlyList<SmartTranslateOcrTextLine> NormalizeOcrLayoutLines(IReadOnlyList<SmartTranslateOcrTextLine> lines, int imageWidth, int imageHeight, string coordinateSystem)
        {
            if (lines.Count == 0 || imageWidth <= 100 || imageHeight <= 100)
            {
                return lines;
            }

            var normalizedCoordinateSystem = (coordinateSystem ?? string.Empty).Trim().ToLowerInvariant();
            if (normalizedCoordinateSystem.Contains("pixel"))
            {
                return lines;
            }

            if (normalizedCoordinateSystem.Contains("1000"))
            {
                return ScaleOcrLayoutLines(lines, imageWidth / 1000.0, imageHeight / 1000.0);
            }

            if (normalizedCoordinateSystem.Contains("0_1") || normalizedCoordinateSystem.Contains("0-1") || normalizedCoordinateSystem == "normalized")
            {
                return ScaleOcrLayoutLines(lines, imageWidth, imageHeight);
            }

            if (normalizedCoordinateSystem.Contains("100") || normalizedCoordinateSystem.Contains("percent"))
            {
                return ScaleOcrLayoutLines(lines, imageWidth / 100.0, imageHeight / 100.0);
            }

            var maxRight = lines.Max(line => line.Left + line.Width);
            var maxBottom = lines.Max(line => line.Top + line.Height);
            if (maxRight <= 1.5 && maxBottom <= 1.5)
            {
                return ScaleOcrLayoutLines(lines, imageWidth, imageHeight);
            }

            if (maxRight <= 100 && maxBottom <= 100)
            {
                return ScaleOcrLayoutLines(lines, imageWidth / 100.0, imageHeight / 100.0);
            }

            if (maxRight <= 1000 && maxBottom <= 1000 && (maxRight > imageWidth * 1.2 || maxBottom > imageHeight * 1.2))
            {
                return ScaleOcrLayoutLines(lines, imageWidth / 1000.0, imageHeight / 1000.0);
            }

            return lines;
        }

        private static IReadOnlyList<SmartTranslateOcrTextLine> ScaleOcrLayoutLines(IReadOnlyList<SmartTranslateOcrTextLine> lines, double scaleX, double scaleY)
        {
            return lines
                .Select(line => new SmartTranslateOcrTextLine(
                    line.Text,
                    line.Left * scaleX,
                    line.Top * scaleY,
                    line.Width * scaleX,
                    line.Height * scaleY,
                    line.Confidence,
                    line.Color,
                    line.Polygon.Select(point => new OcrPoint(point.X * scaleX, point.Y * scaleY)).ToList()))
                .ToList();
        }

        private bool TryBuildOptions(RequestDto dto, out SmartTranslateOptions options, out string message)
        {
            options = new SmartTranslateOptions();
            message = string.Empty;

            var inputText = (dto.Payload.Value<string>("inputText") ?? string.Empty).Trim();
            if (string.IsNullOrWhiteSpace(inputText))
            {
                message = "请输入要处理的内容。";
                return false;
            }

            if (inputText.Length > MaxInputLength)
            {
                message = "文本过长，请分段处理。";
                return false;
            }

            var payloadProvider = (dto.Payload.Value<string>("provider") ?? string.Empty).Trim();
            var payloadEndpoint = (dto.Payload.Value<string>("endpoint") ?? string.Empty).Trim();
            var payloadModel = (dto.Payload.Value<string>("model") ?? string.Empty).Trim();
            var payloadApiKey = (dto.Payload.Value<string>("apiKey") ?? string.Empty).Trim();
            var payloadApiFormat = (dto.Payload.Value<string>("apiFormat") ?? string.Empty).Trim();
            var payloadHttpProxy = (dto.Payload.Value<string>("httpProxy") ?? string.Empty).Trim();
            var needsConfiguredDefaults = string.IsNullOrWhiteSpace(payloadEndpoint)
                || string.IsNullOrWhiteSpace(payloadModel)
                || string.IsNullOrWhiteSpace(payloadApiKey);
            var configuredOptions = new SmartTranslateOptions();
            if (needsConfiguredDefaults && !TryBuildConfiguredOptions(out configuredOptions, out var configuredMessage))
            {
                message = configuredMessage;
                return false;
            }

            var config = _config.SmartTranslate;
            var payloadUsesSmartTranslateModel =
                !string.IsNullOrWhiteSpace(payloadEndpoint)
                && !string.IsNullOrWhiteSpace(payloadModel)
                && string.Equals(payloadEndpoint, config.Endpoint, StringComparison.OrdinalIgnoreCase)
                && string.Equals(payloadModel, config.Model, StringComparison.OrdinalIgnoreCase);
            options.Mode = NormalizeMode(dto.Payload.Value<string>("mode") ?? config.Mode);
            options.SourceLanguage = NormalizeLanguage(dto.Payload.Value<string>("sourceLanguage") ?? config.SourceLanguage, "auto");
            options.TargetLanguage = NormalizeLanguage(dto.Payload.Value<string>("targetLanguage") ?? config.TargetLanguage, "en");
            options.InputText = inputText;
            options.Prompt = (dto.Payload.Value<string>("prompt") ?? string.Empty).Trim();
            options.Provider = string.IsNullOrWhiteSpace(payloadProvider) ? configuredOptions.Provider : payloadProvider;
            options.Endpoint = string.IsNullOrWhiteSpace(payloadEndpoint) ? configuredOptions.Endpoint : payloadEndpoint;
            options.Model = string.IsNullOrWhiteSpace(payloadModel) ? configuredOptions.Model : payloadModel;
            options.ApiKey = string.IsNullOrWhiteSpace(payloadApiKey)
                ? payloadUsesSmartTranslateModel ? config.GetApiKey().Trim() : configuredOptions.ApiKey
                : payloadApiKey;
            options.ApiFormat = "OpenAI";
            options.HttpProxy = string.IsNullOrWhiteSpace(payloadHttpProxy) ? configuredOptions.HttpProxy : payloadHttpProxy;
            options.Messages = ParseMessages(dto.Payload["messages"] as JArray);
            return true;
        }

        private bool TryBuildConfiguredOptions(out SmartTranslateOptions options, out string message)
        {
            options = new SmartTranslateOptions();
            message = string.Empty;

            if (TryBuildAiModelConfiguredOptions(options, out message))
            {
                return true;
            }

            if (!string.IsNullOrWhiteSpace(message))
            {
                return false;
            }

            var config = _config.SmartTranslate;
            options.Mode = "QuickTranslate";
            options.SourceLanguage = NormalizeLanguage(config.SourceLanguage, "auto");
            options.TargetLanguage = NormalizeLanguage(config.TargetLanguage, "en");
            options.Provider = (config.Provider ?? string.Empty).Trim();
            options.Endpoint = (config.Endpoint ?? string.Empty).Trim();
            options.Model = (config.Model ?? string.Empty).Trim();
            options.ApiKey = config.GetApiKey().Trim();
            options.ApiFormat = "OpenAI";

            if (string.IsNullOrWhiteSpace(options.Endpoint))
            {
                message = "请先配置模型接口地址。";
                return false;
            }

            if (string.IsNullOrWhiteSpace(options.Model))
            {
                message = "请先配置默认模型。";
                return false;
            }

            if (string.IsNullOrWhiteSpace(options.ApiKey))
            {
                message = "请先配置 API Key。";
                return false;
            }

            return true;
        }

        private bool TryBuildAiModelConfiguredOptions(SmartTranslateOptions options, out string message)
        {
            message = string.Empty;
            var aiModels = _config.AiModels;
            if (aiModels == null)
            {
                return false;
            }

            aiModels.Normalize(_config.SmartTranslate);
            options.Mode = "QuickTranslate";
            options.SourceLanguage = NormalizeLanguage(_config.SmartTranslate.SourceLanguage, "auto");
            options.TargetLanguage = NormalizeLanguage(_config.SmartTranslate.TargetLanguage, "en");

            if (string.Equals(aiModels.DefaultModelSource, AiModelsConfig.OfficialSource, StringComparison.OrdinalIgnoreCase))
            {
                var official = aiModels.GetDefaultOfficialModel();
                message = official == null
                    ? "请先选择可用的官方 AI 模型。"
                    : "官方 AI 模型代理尚未接入，请先使用自定义 AI 模型。";
                return false;
            }

            var custom = ResolveConfiguredModel(AiModelCapabilities.TextTranslate, _config.SmartTranslate.SelectedTranslationCustomModelId);
            if (custom == null)
            {
                message = "请先在 AI 模型页添加并启用带文字翻译能力的模型。";
                return false;
            }

            options.Provider = custom.Provider;
            options.Endpoint = custom.Endpoint;
            options.Model = custom.ModelId;
            options.ApiKey = custom.GetApiKey().Trim();
            options.ApiFormat = "OpenAI";
            options.HttpProxy = (custom.HttpProxy ?? string.Empty).Trim();

            if (string.IsNullOrWhiteSpace(options.Endpoint))
            {
                message = "请先配置模型接口地址。";
                return false;
            }

            if (string.IsNullOrWhiteSpace(options.Model))
            {
                message = "请先配置默认模型。";
                return false;
            }

            if (string.IsNullOrWhiteSpace(options.ApiKey))
            {
                message = "请先配置 API Key。";
                return false;
            }

            return true;
        }

        private bool TryBuildVisionOptions(out SmartTranslateOptions options, out string message)
        {
            options = new SmartTranslateOptions();
            message = string.Empty;

            var config = _config.SmartTranslate;
            var selectedModel = ResolveConfiguredModel(AiModelCapabilities.VisionOcr, config.SelectedOcrCustomModelId);
            if (selectedModel != null)
            {
                options.Mode = "QuickTranslate";
                options.SourceLanguage = "auto";
                options.TargetLanguage = NormalizeLanguage(config.TargetLanguage, "en");
                options.Provider = selectedModel.Provider;
                options.Endpoint = selectedModel.Endpoint;
                options.Model = selectedModel.ModelId;
                options.ApiKey = selectedModel.GetApiKey().Trim();
                options.ApiFormat = "OpenAI";
                options.HttpProxy = (selectedModel.HttpProxy ?? string.Empty).Trim();
                return true;
            }

            message = "请先在 AI 模型页添加并启用带视觉 OCR 能力的模型。";
            return false;
        }

        private CustomAiModelConfig? ResolveConfiguredModel(string capability, string selectedId)
        {
            var aiModels = _config.AiModels;
            if (aiModels == null)
            {
                return null;
            }

            aiModels.Normalize(_config.SmartTranslate);
            var models = aiModels.CustomModels
                .Where(item => item.Enabled
                    && item.HasCapability(capability)
                    && !string.IsNullOrWhiteSpace(item.Endpoint)
                    && !string.IsNullOrWhiteSpace(item.ModelId)
                    && !string.IsNullOrWhiteSpace(item.GetApiKey()))
                .ToList();
            if (models.Count == 0)
            {
                return null;
            }

            return models.FirstOrDefault(item => string.Equals(item.Id, selectedId, StringComparison.OrdinalIgnoreCase))
                ?? models.First();
        }

        private static SmartTranslateMessage[] ParseMessages(JArray? array)
        {
            if (array == null)
            {
                return new SmartTranslateMessage[0];
            }

            return array.OfType<JObject>()
                .Select(item => new SmartTranslateMessage
                {
                    Role = (item.Value<string>("role") ?? "user").Trim(),
                    Content = (item.Value<string>("content") ?? string.Empty).Trim()
                })
                .Where(item => !string.IsNullOrWhiteSpace(item.Content))
                .ToArray();
        }

        private static string NormalizeMode(string value)
        {
            return string.Equals(value, "Polish", StringComparison.OrdinalIgnoreCase) ? "Polish" : "QuickTranslate";
        }

        private static string NormalizeLanguage(string value, string fallback)
        {
            return string.IsNullOrWhiteSpace(value) ? fallback : value.Trim();
        }

        private void PublishFailed(string action, string errorCode, string message)
        {
            _eventBus.Publish(EventDto.Create(EventTypes.TaskFailed, new JObject
            {
                ["action"] = action,
                ["errorCode"] = errorCode,
                ["message"] = message
            }));
        }
    }
}
