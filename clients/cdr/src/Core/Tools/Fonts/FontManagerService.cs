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
using Moyu.Cdr.Infrastructure.Logging;
using Moyu.Cdr.Shared;

namespace Moyu.Cdr.Core.Tools.Fonts
{
    public sealed class FontManagerService
    {
        private readonly ICorelDocumentAdapter _documentAdapter;
        private readonly ISelectionSnapshotService _selectionSnapshotService;
        private readonly EventBus _eventBus;
        private readonly ILogger _logger;

        public FontManagerService(
            ICorelDocumentAdapter documentAdapter,
            ISelectionSnapshotService selectionSnapshotService,
            EventBus eventBus,
            ILogger logger)
        {
            _documentAdapter = documentAdapter;
            _selectionSnapshotService = selectionSnapshotService;
            _eventBus = eventBus;
            _logger = logger;
        }

        public async Task<ResponseDto> ReadAvailableFontsAsync(RequestDto dto, CancellationToken token)
        {
            try
            {
                var fonts = await _documentAdapter.GetAvailableFontsAsync(token).ConfigureAwait(false);
                var array = new JArray();
                foreach (var font in fonts
                    .Where(item => !IsVerticalFontName(item.Family) && !IsVerticalFontName(item.DisplayName))
                    .OrderBy(item => item.DisplayName, StringComparer.CurrentCultureIgnoreCase))
                {
                    array.Add(new JObject
                    {
                        ["family"] = font.Family,
                        ["displayName"] = font.DisplayName,
                        ["styleName"] = font.StyleName
                    });
                }

                _logger.Info("Read available CorelDRAW fonts completed. total=" + array.Count);
                return ResponseDto.Ok(dto.RequestId, new JObject
                {
                    ["fonts"] = array,
                    ["totalFonts"] = array.Count
                });
            }
            catch (OperationCanceledException)
            {
                return ResponseDto.Fail(dto.RequestId, ErrorCodes.TaskCancelled, "读取 CorelDRAW 字体已取消。");
            }
            catch (Exception ex)
            {
                _logger.Error("Read available fonts failed.", ex);
                return ResponseDto.Fail(dto.RequestId, ErrorCodes.ComException, "读取 CorelDRAW 可用字体失败。");
            }
        }

        private static bool IsVerticalFontName(string value)
        {
            return (value ?? string.Empty).TrimStart().StartsWith("@", StringComparison.Ordinal);
        }

        public async Task<ResponseDto> ReadDocumentFontsAsync(RequestDto dto, CancellationToken token)
        {
            if (!_documentAdapter.HasOpenDocument)
            {
                return ResponseDto.Fail(dto.RequestId, ErrorCodes.NoDocument, "当前没有打开的 CorelDRAW 文档。");
            }

            var range = ReadFontReadRange(dto);
            SelectionSnapshot? snapshot = null;
            if (range == ToolRange.Selection)
            {
                snapshot = await _selectionSnapshotService.CaptureAsync(token).ConfigureAwait(false);
                if (snapshot.ShapeIds.Count == 0)
                {
                    return ResponseDto.Ok(dto.RequestId, new JObject
                    {
                        ["fonts"] = new JArray(),
                        ["totalFamilies"] = 0,
                        ["totalTextCount"] = 0,
                        ["range"] = range.ToString()
                    }, "未读取到选区字体。");
                }
            }

            try
            {
                var fonts = await _documentAdapter.GetDocumentFontsAsync(range, snapshot, token).ConfigureAwait(false);
                var array = new JArray();
                foreach (var font in fonts.OrderBy(item => item.Family, StringComparer.CurrentCultureIgnoreCase))
                {
                    array.Add(new JObject
                    {
                        ["family"] = font.Family,
                        ["count"] = font.Count,
                        ["pageNumbers"] = new JArray(font.PageNumbers)
                    });
                }

                return ResponseDto.Ok(dto.RequestId, new JObject
                {
                    ["fonts"] = array,
                    ["totalFamilies"] = array.Count,
                    ["totalTextCount"] = fonts.Sum(item => item.Count),
                    ["range"] = range.ToString()
                });
            }
            catch (OperationCanceledException)
            {
                return ResponseDto.Fail(dto.RequestId, ErrorCodes.TaskCancelled, "读取字体已取消。");
            }
            catch (Exception ex)
            {
                _logger.Error("Read document fonts failed.", ex);
                return ResponseDto.Fail(dto.RequestId, ErrorCodes.ComException, "读取当前文档字体失败。");
            }
        }

        private static ToolRange ReadFontReadRange(RequestDto dto)
        {
            var range = dto.Payload.Value<string>("range") ?? ToolRange.Document.ToString();
            return Enum.TryParse(range, true, out ToolRange parsedRange)
                ? parsedRange
                : ToolRange.Document;
        }

        public async Task<ResponseDto> ApplyFontAsync(RequestDto dto, CancellationToken token)
        {
            if (!_documentAdapter.HasOpenDocument)
            {
                return ResponseDto.Fail(dto.RequestId, ErrorCodes.NoDocument, "当前没有打开的 CorelDRAW 文档。");
            }

            if (!TryCreateOptions(dto, out var options, out var message))
            {
                return ResponseDto.Fail(dto.RequestId, ErrorCodes.InvalidPayload, message);
            }

            SelectionSnapshot? snapshot = null;
            if (options.Range == ToolRange.Selection)
            {
                snapshot = await _selectionSnapshotService.CaptureAsync(token).ConfigureAwait(false);
                if (snapshot.ShapeIds.Count == 0)
                {
                    return ResponseDto.Fail(dto.RequestId, ErrorCodes.EmptySelection, "请先选择要换字体的文字对象。");
                }

                var canResolve = true;
                if (!canResolve)
                {
                    return ResponseDto.Fail(dto.RequestId, ErrorCodes.EmptySelection, "选中对象已失效，请重新选择。");
                }
            }

            try
            {
                var result = await _documentAdapter.ApplyFontAsync(options, snapshot, token).ConfigureAwait(false);
                var payload = new JObject
                {
                    ["action"] = Actions.FontManagerApplyFont,
                    ["updatedTextCount"] = result.UpdatedTextCount,
                    ["scannedTextCount"] = result.ScannedTextCount,
                    ["targetFont"] = options.TargetFont,
                    ["range"] = options.Range.ToString()
                };
                if (!string.IsNullOrWhiteSpace(options.SourceFont))
                {
                    payload["sourceFont"] = options.SourceFont;
                }

                _eventBus.Publish(EventDto.Create(EventTypes.TaskCompleted, payload));
                return ResponseDto.Ok(dto.RequestId, payload, "字体已应用。");
            }
            catch (OperationCanceledException)
            {
                PublishFailed(ErrorCodes.TaskCancelled, "换字体已取消。");
                return ResponseDto.Fail(dto.RequestId, ErrorCodes.TaskCancelled, "换字体已取消。");
            }
            catch (Exception ex)
            {
                _logger.Error("Apply font failed.", ex);
                PublishFailed(ErrorCodes.ComException, "CorelDRAW 换字体操作失败。");
                return ResponseDto.Fail(dto.RequestId, ErrorCodes.ComException, "CorelDRAW 换字体操作失败。");
            }
        }

        public async Task<ResponseDto> ReadSelectionTextAsync(RequestDto dto, CancellationToken token)
        {
            if (!_documentAdapter.HasOpenDocument)
            {
                return ResponseDto.Fail(dto.RequestId, ErrorCodes.NoDocument, "当前没有打开的 CorelDRAW 文档。");
            }

            var snapshot = await _selectionSnapshotService.CaptureAsync(token).ConfigureAwait(false);
            if (snapshot.ShapeIds.Count == 0)
            {
                return ResponseDto.Fail(dto.RequestId, ErrorCodes.EmptySelection, "请先选择要读取的文本对象。");
            }

            var canResolve = true;
            if (!canResolve)
            {
                return ResponseDto.Fail(dto.RequestId, ErrorCodes.EmptySelection, "选中对象已失效，请重新选择。");
            }

            try
            {
                var text = await _documentAdapter.GetSelectionTextAsync(snapshot, token).ConfigureAwait(false);
                if (string.IsNullOrWhiteSpace(text))
                {
                    return ResponseDto.Fail(dto.RequestId, ErrorCodes.EmptySelection, "选区中没有可读取的文本。");
                }

                return ResponseDto.Ok(dto.RequestId, new JObject
                {
                    ["text"] = text.Trim()
                });
            }
            catch (OperationCanceledException)
            {
                return ResponseDto.Fail(dto.RequestId, ErrorCodes.TaskCancelled, "读取选中文本已取消。");
            }
            catch (Exception ex)
            {
                _logger.Error("Read selected text failed.", ex);
                return ResponseDto.Fail(dto.RequestId, ErrorCodes.ComException, "读取选中文本失败。");
            }
        }

        public async Task<ResponseDto> CreateDocumentFontListAsync(RequestDto dto, CancellationToken token)
        {
            if (!_documentAdapter.HasOpenDocument)
            {
                return ResponseDto.Fail(dto.RequestId, ErrorCodes.NoDocument, "当前没有打开的 CorelDRAW 文档。");
            }

            var fonts = ParseDocumentFonts(dto.Payload["fonts"] as JArray);
            if (fonts.Count == 0)
            {
                return ResponseDto.Fail(dto.RequestId, ErrorCodes.InvalidPayload, "请先选择要生成清单的字体。");
            }

            try
            {
                var result = await _documentAdapter.CreateDocumentFontListAsync(fonts, token).ConfigureAwait(false);
                var payload = new JObject
                {
                    ["action"] = Actions.BatchReplaceFontCreateDocumentList,
                    ["createdShapeCount"] = result.CreatedShapeCount,
                    ["totalFamilies"] = result.TotalFamilies
                };

                _eventBus.Publish(EventDto.Create(EventTypes.TaskCompleted, payload));
                return ResponseDto.Ok(dto.RequestId, payload, "已在画布生成字体清单。");
            }
            catch (OperationCanceledException)
            {
                PublishFailed(Actions.BatchReplaceFontCreateDocumentList, ErrorCodes.TaskCancelled, "生成字体清单已取消。");
                return ResponseDto.Fail(dto.RequestId, ErrorCodes.TaskCancelled, "生成字体清单已取消。");
            }
            catch (Exception ex)
            {
                _logger.Error("Create document font list failed.", ex);
                PublishFailed(Actions.BatchReplaceFontCreateDocumentList, ErrorCodes.ComException, "生成字体清单失败。");
                return ResponseDto.Fail(dto.RequestId, ErrorCodes.ComException, "生成字体清单失败。");
            }
        }

        private static bool TryCreateOptions(RequestDto dto, out FontManagerApplyOptions options, out string message)
        {
            options = new FontManagerApplyOptions();
            message = string.Empty;

            var range = dto.Payload.Value<string>("range") ?? ToolRange.Selection.ToString();
            if (!Enum.TryParse(range, true, out ToolRange parsedRange))
            {
                message = "字体应用范围不正确。";
                return false;
            }

            var targetFont = (dto.Payload.Value<string>("targetFont") ?? string.Empty).Trim();
            if (string.IsNullOrWhiteSpace(targetFont))
            {
                message = "请选择目标字体。";
                return false;
            }

            var sourceFont = (dto.Payload.Value<string>("sourceFont") ?? string.Empty).Trim();
            if (parsedRange == ToolRange.Document && string.IsNullOrWhiteSpace(sourceFont))
            {
                message = "替换当前文档字体前，请先选择来源字体。";
                return false;
            }

            options.Range = parsedRange;
            options.TargetFont = targetFont;
            options.SourceFont = string.IsNullOrWhiteSpace(sourceFont) ? null : sourceFont;
            return true;
        }

        private void PublishFailed(string errorCode, string message)
        {
            PublishFailed(Actions.FontManagerApplyFont, errorCode, message);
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

        private static IReadOnlyList<FontManagerDocumentFont> ParseDocumentFonts(JArray? array)
        {
            if (array == null)
            {
                return Array.Empty<FontManagerDocumentFont>();
            }

            return array
                .OfType<JObject>()
                .Select(item =>
                {
                    var family = (item.Value<string>("family") ?? string.Empty).Trim();
                    var pages = item["pageNumbers"] is JArray pageArray
                        ? pageArray.Values<int>().ToArray()
                        : Array.Empty<int>();
                    return new FontManagerDocumentFont(family, item.Value<int?>("count") ?? 0, pages.ToList());
                })
                .Where(item => !string.IsNullOrWhiteSpace(item.Family))
                .ToArray();
        }
    }
}
