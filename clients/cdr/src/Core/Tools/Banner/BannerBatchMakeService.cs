using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;
using Moyu.Cdr.Bridge.DTO;
using Moyu.Cdr.Bridge.Events;
using Moyu.Cdr.Core.Host;
using Moyu.Cdr.Infrastructure.Logging;
using Moyu.Cdr.Shared;

namespace Moyu.Cdr.Core.Tools.Banner
{
    public sealed class BannerBatchMakeService : IToolService
    {
        private static readonly Dictionary<string, string> ColorMap = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["红"] = "#FF0000",
            ["红色"] = "#FF0000",
            ["黄"] = "#FFD400",
            ["黄色"] = "#FFD400",
            ["蓝"] = "#0057D9",
            ["蓝色"] = "#0057D9",
            ["白"] = "#FFFFFF",
            ["白色"] = "#FFFFFF",
            ["黑"] = "#000000",
            ["黑色"] = "#000000",
            ["绿"] = "#008A00",
            ["绿色"] = "#008A00",
            ["橙"] = "#FF7A00",
            ["橙色"] = "#FF7A00"
        };

        private readonly ICorelDocumentAdapter _documentAdapter;
        private readonly EventBus _eventBus;
        private readonly ILogger _logger;

        public BannerBatchMakeService(ICorelDocumentAdapter documentAdapter, EventBus eventBus, ILogger logger)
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

            if (!TryCreateOptions(dto.Payload, out var options, out var message))
            {
                _logger.Warn("Banner batch make payload validation failed: " + message);
                return ResponseDto.Fail(dto.RequestId, ErrorCodes.InvalidPayload, message);
            }

            try
            {
                var result = await _documentAdapter.BannerBatchMakeAsync(options, PublishProgress, token).ConfigureAwait(false);
                var exportedFiles = options.ExportAfterMake
                    ? await ExportGeneratedPagesAsync(options, result, token).ConfigureAwait(false)
                    : new List<string>();

                _eventBus.Publish(EventDto.Create(EventTypes.TaskCompleted, new JObject
                {
                    ["action"] = Actions.BannerBatchMake,
                    ["generated"] = result.Generated,
                    ["rows"] = result.Rows,
                    ["pages"] = result.Pages
                }));

                return ResponseDto.Ok(dto.RequestId, new JObject
                {
                    ["generated"] = result.Generated,
                    ["rows"] = result.Rows,
                    ["pages"] = result.Pages,
                    ["exported"] = exportedFiles.Count,
                    ["exportedFiles"] = new JArray(exportedFiles)
                }, options.ExportAfterMake ? "横幅批量制作并导出完成。" : "横幅批量制作完成。");
            }
            catch (OperationCanceledException)
            {
                PublishFailed(ErrorCodes.TaskCancelled, "横幅批量制作已取消。");
                return ResponseDto.Fail(dto.RequestId, ErrorCodes.TaskCancelled, "横幅批量制作已取消。");
            }
            catch (Exception ex)
            {
                _logger.Error("Banner batch make failed.", ex);
                PublishFailed(ErrorCodes.ComException, "CorelDRAW 横幅批量制作失败。");
                return ResponseDto.Fail(dto.RequestId, ErrorCodes.ComException, "CorelDRAW 横幅批量制作失败。");
            }
        }

        /// <summary>
        /// 只导出本次新增的页：起始页为制作前的页数，结束页为制作后的总页数。
        /// 已有页保持不变，避免把用户原稿一起导出。
        /// </summary>
        private async Task<List<string>> ExportGeneratedPagesAsync(BannerBatchMakeOptions options, BannerBatchMakeResult result, CancellationToken token)
        {
            var files = new List<string>();
            if (result.Generated <= 0)
            {
                return files;
            }

            var info = await _documentAdapter.GetBatchExportDocumentInfoAsync(token).ConfigureAwait(false);
            var folder = string.IsNullOrWhiteSpace(options.ExportFolder) ? info.DocumentDirectory : options.ExportFolder;
            var pageTo = info.PageCount;
            var pageFrom = Math.Max(1, pageTo - result.Generated + 1);

            var exportOptions = new BatchExportOptions
            {
                Mode = "page",
                Range = ToolRange.Document,
                OutputFolder = folder,
                Format = options.ExportFormat,
                PageFrom = pageFrom,
                PageTo = pageTo,
                SeparatePages = true,
                OpenFolderAfterExport = false,
                NamingParts = new List<string> { "customer", "sequence" },
                Customer = info.DocumentNameWithoutExtension,
                Dpi = options.ExportDpi,
                TransparentBackground = false
            };

            var exportResult = await _documentAdapter
                .BatchExportAsync(exportOptions, (current, total, path) => { }, token)
                .ConfigureAwait(false);
            files.AddRange(exportResult.Files);
            _logger.Info("Banner batch make exported " + files.Count + " page(s) to " + folder);
            return files;
        }

        private static bool TryCreateOptions(JObject payload, out BannerBatchMakeOptions options, out string message)
        {
            options = new BannerBatchMakeOptions
            {
                ConvertToCurves = payload.Value<bool?>("convertToCurves") ?? true,
                ShowNote = payload.Value<bool?>("showNote") ?? false,
                CutMarkMm = payload.Value<double?>("cutMarkMm") ?? 10,
                ExportAfterMake = payload.Value<bool?>("exportAfterMake") ?? false,
                ExportFolder = (payload.Value<string>("exportFolder") ?? string.Empty).Trim(),
                ExportFormat = NormalizeExportFormat(payload.Value<string>("exportFormat")),
                ExportDpi = payload.Value<int?>("exportDpi"),
                NotePosition = NormalizeNotePosition(payload.Value<string>("notePosition")),
                NoteSizePt = payload.Value<double?>("noteSizePt") ?? 5,
                NoteTemplate = NormalizeNoteTemplate(payload.Value<string>("noteTemplate")),
                ItemsPerPage = payload.Value<int?>("itemsPerPage") ?? 1
            };
            message = string.Empty;
            var rowsToken = payload["rows"] as JArray;
            if (rowsToken == null || rowsToken.Count == 0)
            {
                message = "请先导入横幅数据。";
                return false;
            }

            if (options.ItemsPerPage < 1 || options.ItemsPerPage > 50)
            {
                message = "每页条数必须在 1 到 50 之间。";
                return false;
            }

            if (options.NoteSizePt < 3 || options.NoteSizePt > 200)
            {
                message = "备注字号必须在 3 到 200 pt 之间。";
                return false;
            }

            if (options.CutMarkMm < 0 || options.CutMarkMm > 100)
            {
                message = "裁切线长度必须在 0 到 100 毫米之间。";
                return false;
            }

            if (options.ExportDpi.HasValue && (options.ExportDpi.Value < 36 || options.ExportDpi.Value > 1200))
            {
                message = "导出分辨率必须在 36 到 1200 DPI 之间。";
                return false;
            }

            var rows = new List<BannerBatchMakeRow>();
            for (var index = 0; index < rowsToken.Count; index++)
            {
                if (!(rowsToken[index] is JObject item))
                {
                    message = "横幅数据行格式不正确。";
                    return false;
                }

                var row = new BannerBatchMakeRow
                {
                    Content = ReadString(item, "content"),
                    Direction = NormalizeDirection(ReadString(item, "direction")),
                    ClothColor = NormalizeColor(ReadStringOrDefault(item, "clothColor", "#FF0000")),
                    TextColor = NormalizeColor(ReadStringOrDefault(item, "textColor", "#FFFFFF")),
                    LengthMm = ReadDouble(item, "lengthMm"),
                    WidthMm = ReadDouble(item, "widthMm"),
                    RibbonWidthMm = ReadDouble(item, "ribbonWidthMm"),
                    Quantity = ReadInt(item, "quantity", 1),
                    Signature = ReadString(item, "signature"),
                    SignaturePosition = NormalizeSignaturePosition(ReadString(item, "signaturePosition")),
                    Style = NormalizeBannerStyle(ReadStringOrDefault(item, "style", "default")),
                    MarginHorizontalMm = ReadDoubleOrDefault(item, "marginHorizontalMm", 100),
                    MarginVerticalMm = ReadDoubleOrDefault(item, "marginVerticalMm", 40),
                    TextSizePt = ReadDoubleOrDefault(item, "textSizePt", 0),
                    SignatureSizePt = ReadDoubleOrDefault(item, "signatureSizePt", 0),
                    LineSpacing = Math.Max(0.6, Math.Min(3, ReadDoubleOrDefault(item, "lineSpacing", 1))),
                    InnerBorderMm = ReadDoubleOrDefault(item, "innerBorderMm", 0)
                };

                if (!ValidateRow(row, index + 1, out message))
                {
                    return false;
                }

                rows.Add(row);
            }

            options.Rows = rows;
            return true;
        }

        private static bool ValidateRow(BannerBatchMakeRow row, int rowNumber, out string message)
        {
            message = string.Empty;
            if (string.IsNullOrWhiteSpace(row.Content))
            {
                message = "第 " + rowNumber + " 行缺少内容。";
                return false;
            }

            if (!IsKnownDirection(row.Direction))
            {
                message = "第 " + rowNumber + " 行方向必须为横或竖。";
                return false;
            }

            if (!IsKnownColor(row.ClothColor) || !IsKnownColor(row.TextColor))
            {
                message = "第 " + rowNumber + " 行颜色不支持。";
                return false;
            }

            if (row.LengthMm <= 0 || row.WidthMm <= 0 || row.LengthMm > 100000 || row.WidthMm > 100000 || row.RibbonWidthMm < 0 || row.RibbonWidthMm > 100000)
            {
                message = "第 " + rowNumber + " 行尺寸必须为有效毫米数。";
                return false;
            }

            if (row.MarginHorizontalMm < 0 || row.MarginHorizontalMm > 50000 || row.MarginVerticalMm < 0 || row.MarginVerticalMm > 50000)
            {
                message = "第 " + rowNumber + " 行内容边距无效。";
                return false;
            }

            if (row.TextSizePt < 0 || row.TextSizePt > 2000 || row.SignatureSizePt < 0 || row.SignatureSizePt > 2000)
            {
                message = "第 " + rowNumber + " 行字号必须在 0 到 2000 pt 之间（0 表示自动）。";
                return false;
            }

            if (row.InnerBorderMm < 0 || row.InnerBorderMm > 10000)
            {
                message = "第 " + rowNumber + " 行内边框距离无效。";
                return false;
            }

            if (row.Quantity < 1 || row.Quantity > 999)
            {
                message = "第 " + rowNumber + " 行数量必须在 1 到 999 之间。";
                return false;
            }

            return true;
        }

        private void PublishProgress(BannerBatchMakeProgress progress)
        {
            _eventBus.Publish(EventDto.Create(EventTypes.TaskProgress, new JObject
            {
                ["action"] = Actions.BannerBatchMake,
                ["generated"] = progress.Generated,
                ["total"] = progress.Total,
                ["page"] = progress.Page
            }));
        }

        private void PublishFailed(string errorCode, string message)
        {
            _eventBus.Publish(EventDto.Create(EventTypes.TaskFailed, new JObject
            {
                ["action"] = Actions.BannerBatchMake,
                ["errorCode"] = errorCode,
                ["message"] = message
            }));
        }

        private static string ReadString(JObject item, string key)
        {
            return (item.Value<string>(key) ?? string.Empty).Trim();
        }

        /// <summary>
        /// 字段缺失或为空白时套用数据模型默认值，避免省略可选字段的合法行被判为非法。
        /// </summary>
        private static string ReadStringOrDefault(JObject item, string key, string defaultValue)
        {
            var value = ReadString(item, key);
            return value.Length == 0 ? defaultValue : value;
        }

        private static string NormalizeExportFormat(string? value)
        {
            var format = (value ?? string.Empty).Trim().ToUpperInvariant();
            if (format == "JPG" || format == "JPEG")
            {
                return "JPG";
            }

            if (format == "PDF")
            {
                return "PDF";
            }

            return "PNG";
        }

        private static double ReadDoubleOrDefault(JObject item, string key, double defaultValue)
        {
            var raw = ReadString(item, key);
            if (raw.Length == 0)
            {
                return defaultValue;
            }

            if (double.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out var parsed))
            {
                return parsed;
            }

            return item.Value<double?>(key) ?? defaultValue;
        }

        private static string NormalizeNotePosition(string? value)
        {
            var text = (value ?? string.Empty).Trim();
            if (text == "右上角") return "topRight";
            if (text == "左下角") return "bottomLeft";
            if (text == "右下角") return "bottomRight";
            if (text == "居中" || text == "center") return "center";
            if (text == "头部" || text == "top") return "top";
            if (text == "尾部" || text == "bottom") return "bottom";
            if (text.Equals("topRight", StringComparison.OrdinalIgnoreCase)) return "topRight";
            if (text.Equals("bottomLeft", StringComparison.OrdinalIgnoreCase)) return "bottomLeft";
            if (text.Equals("bottomRight", StringComparison.OrdinalIgnoreCase)) return "bottomRight";
            return "topLeft";
        }

        private static string NormalizeNoteTemplate(string? value)
        {
            var text = (value ?? string.Empty).Trim();
            return text.Length == 0 ? "[长]x[宽]mm  [方向]  #[序号]" : text;
        }

        private static string NormalizeBannerStyle(string value)
        {
            if (string.Equals(value, "单行", StringComparison.OrdinalIgnoreCase)
                || string.Equals(value, "single", StringComparison.OrdinalIgnoreCase))
            {
                return "single";
            }

            if (string.Equals(value, "双行", StringComparison.OrdinalIgnoreCase)
                || string.Equals(value, "double", StringComparison.OrdinalIgnoreCase))
            {
                return "double";
            }

            return "default";
        }

        private static double ReadDouble(JObject item, string key)
        {
            return double.TryParse(ReadString(item, key), NumberStyles.Float, CultureInfo.InvariantCulture, out var value)
                ? value
                : item.Value<double?>(key) ?? 0;
        }

        private static int ReadInt(JObject item, string key, int defaultValue)
        {
            return int.TryParse(ReadString(item, key), NumberStyles.Integer, CultureInfo.InvariantCulture, out var value)
                ? value
                : item.Value<int?>(key) ?? defaultValue;
        }

        private static string NormalizeDirection(string value)
        {
            if (string.Equals(value, "竖", StringComparison.OrdinalIgnoreCase) || string.Equals(value, "vertical", StringComparison.OrdinalIgnoreCase))
            {
                return "vertical";
            }

            return string.IsNullOrWhiteSpace(value) || string.Equals(value, "横", StringComparison.OrdinalIgnoreCase) || string.Equals(value, "horizontal", StringComparison.OrdinalIgnoreCase)
                ? "horizontal"
                : value;
        }

        private static string NormalizeSignaturePosition(string value)
        {
            if (string.Equals(value, "左", StringComparison.OrdinalIgnoreCase) || string.Equals(value, "left", StringComparison.OrdinalIgnoreCase))
            {
                return "left";
            }

            if (string.Equals(value, "居中", StringComparison.OrdinalIgnoreCase) || string.Equals(value, "中", StringComparison.OrdinalIgnoreCase) || string.Equals(value, "center", StringComparison.OrdinalIgnoreCase))
            {
                return "center";
            }

            return "right";
        }

        private static string NormalizeColor(string value)
        {
            var text = value.Trim();
            return ColorMap.TryGetValue(text, out var mapped) ? mapped : text;
        }

        private static bool IsKnownDirection(string value)
        {
            return string.Equals(value, "horizontal", StringComparison.OrdinalIgnoreCase)
                || string.Equals(value, "vertical", StringComparison.OrdinalIgnoreCase);
        }

        private static bool IsKnownColor(string value)
        {
            var text = value.Trim();
            if (ColorMap.ContainsKey(text))
            {
                return true;
            }

            if (text.StartsWith("#", StringComparison.Ordinal))
            {
                text = text.Substring(1);
            }

            if (text.Length != 6)
            {
                return false;
            }

            int r;
            return int.TryParse(text.Substring(0, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out r)
                && int.TryParse(text.Substring(2, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out r)
                && int.TryParse(text.Substring(4, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out r);
        }
    }
}
