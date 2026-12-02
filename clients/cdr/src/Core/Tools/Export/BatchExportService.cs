using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;
using Moyu.Cdr.Bridge.DTO;
using Moyu.Cdr.Bridge.Events;
using Moyu.Cdr.Core.Host;
using Moyu.Cdr.Core.Selection;
using Moyu.Cdr.Infrastructure.Logging;
using Moyu.Cdr.Infrastructure.Shell;
using Moyu.Cdr.Shared;

namespace Moyu.Cdr.Core.Tools.Export
{
    public sealed class BatchExportService : IToolService
    {
        private readonly ICorelDocumentAdapter _documentAdapter;
        private readonly ISelectionSnapshotService _selectionSnapshotService;
        private readonly EventBus _eventBus;
        private readonly ILogger _logger;
        private readonly Action<string> _openFolder;

        public BatchExportService(
            ICorelDocumentAdapter documentAdapter,
            ISelectionSnapshotService selectionSnapshotService,
            EventBus eventBus,
            ILogger logger,
            Action<string>? openFolder = null)
        {
            _documentAdapter = documentAdapter;
            _selectionSnapshotService = selectionSnapshotService;
            _eventBus = eventBus;
            _logger = logger;
            _openFolder = openFolder ?? ExplorerFolderService.OpenOrActivate;
        }

        public async Task<ResponseDto> ReadDocumentInfoAsync(RequestDto dto, CancellationToken token)
        {
            if (!_documentAdapter.HasOpenDocument && !AllowsLazyHostResolution(_documentAdapter))
            {
                return ResponseDto.Fail(dto.RequestId, ErrorCodes.NoDocument, "当前没有打开 CorelDRAW 文档。");
            }

            try
            {
                var info = await _documentAdapter.GetBatchExportDocumentInfoAsync(token).ConfigureAwait(false);
                if (string.IsNullOrWhiteSpace(info.DocumentName) && string.IsNullOrWhiteSpace(info.DocumentDirectory))
                {
                    return ResponseDto.Fail(dto.RequestId, ErrorCodes.NoDocument, "当前没有打开 CorelDRAW 文档。");
                }

                return ResponseDto.Ok(dto.RequestId, new JObject
                {
                    ["documentName"] = info.DocumentName,
                    ["documentNameWithoutExtension"] = info.DocumentNameWithoutExtension,
                    ["documentDirectory"] = info.DocumentDirectory,
                    ["pageCount"] = info.PageCount
                });
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                _logger.Error("Batch export read document info failed.", ex);
                return ResponseDto.Fail(dto.RequestId, ErrorCodes.ComException, "读取文档信息失败。");
            }
        }

        public async Task<ResponseDto> ExecuteAsync(RequestDto dto, CancellationToken token)
        {
            if (!_documentAdapter.HasOpenDocument && !AllowsLazyHostResolution(_documentAdapter))
            {
                _logger.Warn("Batch export blocked: document adapter reports no open CorelDRAW document.");
                return ResponseDto.Fail(dto.RequestId, ErrorCodes.NoDocument, "当前没有打开的 CorelDRAW 文档。");
            }

            if (!TryCreateOptions(dto, out var options, out var validationMessage))
            {
                _logger.Warn("Batch export payload validation failed: " + validationMessage);
                return ResponseDto.Fail(dto.RequestId, ErrorCodes.InvalidPayload, validationMessage);
            }

            try
            {
                Directory.CreateDirectory(options.OutputFolder);
            }
            catch (Exception ex)
            {
                _logger.Warn("Batch export output folder could not be created: " + ex.Message);
                return ResponseDto.Fail(dto.RequestId, ErrorCodes.InvalidPayload, "输出文件夹无效。");
            }

            if (IsSelectionMode(options))
            {
                var snapshot = await _selectionSnapshotService.CaptureAsync(token).ConfigureAwait(false);
                if (snapshot.ShapeIds.Count == 0)
                {
                    return ResponseDto.Fail(dto.RequestId, ErrorCodes.EmptySelection, "请先选择要导出的对象。");
                }

                options.SelectionShapeIds = snapshot.ShapeIds;
            }

            try
            {
                var stopwatch = Stopwatch.StartNew();
                var result = await _documentAdapter.BatchExportAsync(options, PublishProgress, token).ConfigureAwait(false);
                stopwatch.Stop();

                _logger.Info(
                    "Batch export completed: exported=" + result.Exported
                    + ", outputFolder=" + result.OutputFolder
                    + ", format=" + options.Format
                    + ", range=" + options.Range
                    + ", elapsedMs=" + stopwatch.ElapsedMilliseconds);

                _eventBus.Publish(EventDto.Create(EventTypes.TaskCompleted, new JObject
                {
                    ["action"] = Actions.BatchExport,
                    ["exported"] = result.Exported,
                    ["outputFolder"] = result.OutputFolder
                }));

                if (options.OpenFolderAfterExport && result.Exported > 0)
                {
                    TryOpenFolder(result.OutputFolder);
                }

                return ResponseDto.Ok(dto.RequestId, new JObject
                {
                    ["exported"] = result.Exported,
                    ["outputFolder"] = result.OutputFolder,
                    ["files"] = JArray.FromObject(result.Files)
                }, "批量导出完成。");
            }
            catch (OperationCanceledException)
            {
                PublishFailed(ErrorCodes.TaskCancelled, "批量导出已取消。");
                return ResponseDto.Fail(dto.RequestId, ErrorCodes.TaskCancelled, "批量导出已取消。");
            }
            catch (Exception ex)
            {
                _logger.Error("Batch export failed.", ex);
                PublishFailed(ErrorCodes.ComException, "CorelDRAW 批量导出操作失败。");
                return ResponseDto.Fail(dto.RequestId, ErrorCodes.ComException, "CorelDRAW 批量导出操作失败。");
            }
        }

        private bool TryCreateOptions(RequestDto dto, out BatchExportOptions options, out string message)
        {
            options = new BatchExportOptions();
            message = string.Empty;

            var format = NormalizeFormat(dto.Payload.Value<string>("format"));
            if (!IsSupportedFormat(format))
            {
                message = "不支持当前导出格式。";
                return false;
            }

            var rangeValue = dto.Payload.Value<string>("range");
            if (!Enum.TryParse(rangeValue, true, out ToolRange range))
            {
                range = ResolveRangeFromMode(dto.Payload.Value<string>("mode"));
            }

            var outputFolder = dto.Payload.Value<string>("outputFolder");
            if (string.IsNullOrWhiteSpace(outputFolder))
            {
                message = "输出文件夹无效。";
                return false;
            }

            var joiner = dto.Payload.Value<string>("joiner");
            options.Range = range;
            options.OutputFolder = outputFolder ?? Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "Moyu.Cdr",
                "Exports");
            options.Format = format;
            options.Mode = dto.Payload.Value<string>("mode") ?? "selection";
            options.SubMode = dto.Payload.Value<string>("subMode") ?? "whole";
            if (!TryReadPageNumber(dto.Payload, "pageFrom", out var pageFrom)
                || !TryReadPageNumber(dto.Payload, "pageTo", out var pageTo))
            {
                message = "页码范围不正确。";
                return false;
            }

            options.PageFrom = pageFrom;
            options.PageTo = pageTo;
            options.SeparatePages = dto.Payload.Value<bool?>("separatePages") ?? false;
            options.OpenFolderAfterExport = dto.Payload.Value<bool?>("openFolderAfterExport") ?? true;
            options.Customer = dto.Payload.Value<string>("customer") ?? string.Empty;
            options.Craft = dto.Payload.Value<string>("craft") ?? string.Empty;
            if (!IsValidNamingText(options.Craft, 32))
            {
                message = "工艺名称不正确";
                return false;
            }

            options.Spec = dto.Payload.Value<string>("spec") ?? string.Empty;
            options.Unit = NormalizeUnit(dto.Payload.Value<string>("unit"));
            options.Quantity = dto.Payload.Value<string>("quantity") ?? dto.Payload.Value<string>("qty") ?? string.Empty;
            options.QuantityUnit = dto.Payload.Value<string>("quantityUnit") ?? dto.Payload.Value<string>("qtyUnit") ?? string.Empty;
            options.NamingParts = ReadNamingParts(dto.Payload["namingParts"]);
            options.Joiner = string.IsNullOrEmpty(joiner) ? "_" : joiner!;
            if (!TryReadDpi(dto.Payload, out var dpi))
            {
                message = "分辨率不正确";
                return false;
            }

            options.Dpi = dpi;
            options.ColorMode = dto.Payload.Value<string>("colorMode") ?? "Auto";
            if (!TryReadScale(dto.Payload, out var scale, out var scaleUnit, out var scaleFactor))
            {
                message = "倍数不正确";
                return false;
            }

            options.Scale = scale;
            options.ScaleUnit = scaleUnit;
            options.ScaleFactor = scaleFactor;
            options.IncludeBleed = false;
            options.TransparentBackground = dto.Payload.Value<bool?>("transparentBackground") ?? true;
            options.IccProfile = dto.Payload.Value<bool?>("iccProfile") ?? false;
            options.OverprintBlack = dto.Payload.Value<bool?>("overprintBlack") ?? false;
            options.LzwCompression = dto.Payload.Value<bool?>("lzwCompression") ?? false;
            options.SmoothEdges = dto.Payload.Value<bool?>("smoothEdges") ?? false;
            if (options.PageFrom.HasValue && options.PageTo.HasValue && options.PageFrom.Value > options.PageTo.Value)
            {
                message = "页码范围不正确。";
                return false;
            }

            return true;
        }

        private static string NormalizeFormat(string? value)
        {
            return value == null || string.IsNullOrWhiteSpace(value) ? "PNG" : value.Trim().ToUpperInvariant();
        }

        private static bool IsSupportedFormat(string format)
        {
            return format == "PDF"
                || format == "PNG"
                || format == "JPG"
                || format == "JPEG"
                || format == "TIF"
                || format == "TIFF"
                || format == "PSD"
                || format == "SVG"
                || format == "WEBP";
        }

        private static string NormalizeUnit(string? value)
        {
            var normalized = (value ?? "mm").Trim().ToLowerInvariant();
            return normalized == "cm" || normalized == "m" || normalized == "px" ? normalized : "mm";
        }

        private static bool IsSelectionMode(BatchExportOptions options)
        {
            return string.Equals(options.Mode, "selection", StringComparison.OrdinalIgnoreCase)
                || options.Range == ToolRange.Selection;
        }

        private static string[] ReadNamingParts(JToken? token)
        {
            if (token is JArray array)
            {
                var parts = array
                    .Select(item => item.Value<string>())
                    .Where(value => !string.IsNullOrWhiteSpace(value))
                    .Select(value => value!.Trim())
                    .ToArray();
                return parts;
            }

            return new[] { "sequence" };
        }

        private static ToolRange ResolveRangeFromMode(string? mode)
        {
            return string.Equals(mode, "page", StringComparison.OrdinalIgnoreCase)
                ? ToolRange.CurrentPage
                : ToolRange.Selection;
        }

        private static bool TryReadPageNumber(JObject payload, string key, out int? value)
        {
            value = null;
            var token = payload[key];
            if (token == null || token.Type == JTokenType.Null)
            {
                return true;
            }

            var rawValue = token.Type == JTokenType.String
                ? token.Value<string>() ?? string.Empty
                : token.ToString();
            if (string.IsNullOrWhiteSpace(rawValue))
            {
                return true;
            }

            if (!int.TryParse(rawValue, NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed)
                || parsed < 1
                || parsed > 999)
            {
                return false;
            }

            value = parsed;
            return true;
        }

        private static bool TryReadScale(JObject payload, out string scale, out string scaleUnit, out double scaleFactor)
        {
            scaleUnit = NormalizeScaleUnit(payload.Value<string>("scaleUnit"));
            scaleFactor = 1;
            var token = payload["scale"];
            var rawValue = token == null || token.Type == JTokenType.Null
                ? "1"
                : token.Type == JTokenType.String
                    ? token.Value<string>() ?? string.Empty
                    : token.ToString();
            rawValue = rawValue.Trim();
            if (string.IsNullOrWhiteSpace(rawValue))
            {
                rawValue = scaleUnit == "%" ? "100" : "1";
            }

            var numericText = rawValue
                .TrimEnd('x', 'X')
                .TrimEnd('%')
                .Trim();
            if (!double.TryParse(numericText, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var parsed)
                || parsed <= 0
                || parsed > 99999)
            {
                scale = string.Empty;
                return false;
            }

            scaleFactor = scaleUnit == "%"
                ? parsed / 100d
                : parsed;
            if (scaleFactor <= 0)
            {
                scale = string.Empty;
                return false;
            }

            scale = parsed.ToString(parsed % 1 == 0 ? "0" : "0.##", CultureInfo.InvariantCulture) + scaleUnit;
            return true;
        }

        private static string NormalizeScaleUnit(string? value)
        {
            var normalized = (value ?? "x").Trim();
            return normalized == "%" ? "%" : "x";
        }

        private static bool TryReadDpi(JObject payload, out int? value)
        {
            value = null;
            var token = payload["dpi"];
            if (token == null || token.Type == JTokenType.Null)
            {
                return true;
            }

            var rawValue = token.Type == JTokenType.String
                ? token.Value<string>() ?? string.Empty
                : token.ToString();
            if (string.IsNullOrWhiteSpace(rawValue)
                || string.Equals(rawValue.Trim(), "自动", StringComparison.OrdinalIgnoreCase)
                || string.Equals(rawValue.Trim(), "Auto", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            if (!int.TryParse(rawValue, NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed)
                || parsed < 1
                || parsed > 99999)
            {
                return false;
            }

            value = parsed;
            return true;
        }

        private static bool IsValidNamingText(string value, int maxLength)
        {
            if (string.IsNullOrEmpty(value))
            {
                return true;
            }

            return value.Length <= maxLength
                && value.All(ch => !char.IsControl(ch) && !Path.GetInvalidFileNameChars().Contains(ch));
        }

        private static bool AllowsLazyHostResolution(ICorelDocumentAdapter adapter)
        {
            var typeName = adapter.GetType().FullName ?? string.Empty;
            return typeName.StartsWith("Moyu.Cdr.Host.Environment.", StringComparison.Ordinal);
        }

        private void PublishFailed(string errorCode, string message)
        {
            _eventBus.Publish(EventDto.Create(EventTypes.TaskFailed, new JObject
            {
                ["action"] = Actions.BatchExport,
                ["errorCode"] = errorCode,
                ["message"] = message
            }));
        }

        private void PublishProgress(int completed, int total, string? file)
        {
            _eventBus.Publish(EventDto.Create(EventTypes.TaskProgress, new JObject
            {
                ["action"] = Actions.BatchExport,
                ["completed"] = Math.Max(0, completed),
                ["total"] = Math.Max(0, total),
                ["file"] = file ?? string.Empty
            }));
        }

        private void TryOpenFolder(string outputFolder)
        {
            try
            {
                var normalizedFolder = ExplorerFolderService.NormalizeFolderPath(outputFolder);
                _openFolder(normalizedFolder);
            }
            catch (Exception ex)
            {
                _logger.Warn("Batch export could not open output folder: " + ex.Message);
            }
        }

    }
}
