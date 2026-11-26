using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;
using Moyu.Cdr.Bridge.DTO;
using Moyu.Cdr.Bridge.Events;
using Moyu.Cdr.Core.Host;
using Moyu.Cdr.Core.Selection;
using Moyu.Cdr.Infrastructure.Logging;
using Moyu.Cdr.Shared;

namespace Moyu.Cdr.Core.Tools.Layout
{
    public sealed class BatchLayoutService : IToolService
    {
        private readonly ICorelDocumentAdapter _documentAdapter;
        private readonly ISelectionSnapshotService _selectionSnapshotService;
        private readonly EventBus _eventBus;
        private readonly ILogger _logger;

        public BatchLayoutService(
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

        public async Task<ResponseDto> ExecuteAsync(RequestDto dto, CancellationToken token)
        {
            var documentBlock = await CreateDocumentBlockingResponseAsync(dto, token).ConfigureAwait(false);
            if (documentBlock != null)
            {
                return documentBlock;
            }

            if (!TryCreateOptions(dto, out var options, out var validationMessage))
            {
                _logger.Warn("Batch layout payload validation failed: " + validationMessage);
                return ResponseDto.Fail(dto.RequestId, ErrorCodes.InvalidPayload, validationMessage);
            }

            var missingImagePaths = FindMissingImagePaths(options);
            if (missingImagePaths.Count > 0)
            {
                _logger.Warn("Batch layout blocked: missing image path count=" + missingImagePaths.Count);
                foreach (var missing in missingImagePaths)
                {
                    _logger.Warn("Batch layout missing image path: row=" + missing.RowIndex + ", field='" + missing.Field + "', path=" + missing.Path);
                }

                var response = ResponseDto.Fail(dto.RequestId, ErrorCodes.InvalidPayload, "图片路径不存在。");
                response.Payload["missingImagePaths"] = CreateMissingImagePathPayload(missingImagePaths);
                return response;
            }

            var snapshot = new SelectionSnapshot(options.TemplateShapeIds);

            var canResolve = await _documentAdapter.CanResolveSelectionSnapshotAsync(snapshot, token).ConfigureAwait(false);
            if (!canResolve)
            {
                _logger.Warn("Batch layout blocked: template snapshot cannot be resolved.");
                return ResponseDto.Fail(dto.RequestId, ErrorCodes.EmptySelection, "模板对象已失效，请重新框选并设为模板。");
            }

            try
            {
                var result = await _documentAdapter.BatchLayoutAsync(snapshot, options, PublishProgress, token).ConfigureAwait(false);
                _logger.Info(
                    "Batch layout completed: arranged=" + result.Arranged
                    + ", rows=" + result.Rows
                    + ", pages=" + result.Pages
                    + ", perRow=" + options.PerRow);

                _eventBus.Publish(EventDto.Create(EventTypes.TaskCompleted, new JObject
                {
                    ["action"] = Actions.BatchLayout,
                    ["arranged"] = result.Arranged,
                    ["rows"] = result.Rows,
                    ["pages"] = result.Pages
                }));

                return ResponseDto.Ok(dto.RequestId, new JObject
                {
                    ["arranged"] = result.Arranged,
                    ["rows"] = result.Rows,
                    ["pages"] = result.Pages
                }, "批量排版完成。");
            }
            catch (OperationCanceledException)
            {
                PublishFailed(ErrorCodes.TaskCancelled, "批量排版已取消。");
                return ResponseDto.Fail(dto.RequestId, ErrorCodes.TaskCancelled, "批量排版已取消。");
            }
            catch (Exception ex)
            {
                _logger.Error("Batch layout failed.", ex);
                PublishFailed(ErrorCodes.ComException, "CorelDRAW 批量排版操作失败。");
                return ResponseDto.Fail(dto.RequestId, ErrorCodes.ComException, "CorelDRAW 批量排版操作失败。");
            }
        }

        private async Task<ResponseDto?> CreateDocumentBlockingResponseAsync(RequestDto dto, CancellationToken token)
        {
            if (!_documentAdapter.HasOpenDocument && !AllowsLazyHostResolution(_documentAdapter))
            {
                _logger.Warn("Batch layout blocked: document adapter reports no open CorelDRAW document.");
                return ResponseDto.Fail(dto.RequestId, ErrorCodes.NoDocument, "当前没有打开的 CorelDRAW 文档。");
            }

            IReadOnlyList<CorelShapeSnapshot> documentShapes;
            try
            {
                documentShapes = await _documentAdapter.GetShapeSnapshotsAsync(
                    ToolRange.Document,
                    null,
                    includeHidden: false,
                    token).ConfigureAwait(false);
            }
            catch (Exception ex) when (!_documentAdapter.HasOpenDocument)
            {
                _logger.Warn("Batch layout blocked: document probe could not resolve an open CorelDRAW document. " + ex.Message);
                return ResponseDto.Fail(dto.RequestId, ErrorCodes.NoDocument, "当前没有打开的 CorelDRAW 文档。");
            }

            if (!_documentAdapter.HasOpenDocument && documentShapes.Count == 0)
            {
                _logger.Warn("Batch layout blocked: document probe resolved no open CorelDRAW document.");
                return ResponseDto.Fail(dto.RequestId, ErrorCodes.NoDocument, "当前没有打开的 CorelDRAW 文档。");
            }

            if (documentShapes.Count == 0)
            {
                _logger.Warn("Batch layout blocked: active document has no content objects.");
                return ResponseDto.Fail(dto.RequestId, ErrorCodes.EmptyDocument, "当前文档没有内容对象。");
            }

            return null;
        }

        private static bool TryCreateOptions(RequestDto dto, out BatchLayoutOptions options, out string message)
        {
            options = new BatchLayoutOptions();
            message = string.Empty;

            options.PerRow = ReadInt(dto.Payload, "perRow", 3);
            options.PageMargin = ReadDouble(dto.Payload, "pageMargin", 0);
            options.HorizontalSpacing = ReadDouble(dto.Payload, "horizontalSpacing", 0);
            options.VerticalSpacing = ReadDouble(dto.Payload, "verticalSpacing", 0);
            options.ImageFit = dto.Payload.Value<string>("imageFit") ?? "fill";
            options.AutoPage = dto.Payload.Value<bool?>("autoPage") ?? false;
            options.AutoPageStartPage = ReadInt(dto.Payload, "autoPageStartPage", 2);
            options.GroupLayouts = dto.Payload.Value<bool?>("groupLayouts") ?? true;
            options.SkipFirstRow = dto.Payload.Value<bool?>("skipFirstRow") ?? true;
            options.DataSource = dto.Payload.Value<string>("dataSource") ?? "excel";
            options.HasTemplate = dto.Payload.Value<bool?>("hasTemplate") ?? false;
            options.TemplateShapeIds = ReadTemplateShapeIds(dto.Payload["templateShapeIds"]);
            options.Bindings = ReadBindings(dto.Payload["bindings"]);
            options.Rows = ReadRows(dto.Payload["rows"]);

            if (options.PerRow < 1 || options.PerRow > 24)
            {
                message = "每行排数量必须在 1 到 24 之间。";
                return false;
            }

            if (options.PageMargin < 0 || options.HorizontalSpacing < 0 || options.VerticalSpacing < 0)
            {
                message = "页边距和间距不能为负数。";
                return false;
            }

            if (options.PageMargin > 1000 || options.HorizontalSpacing > 1000 || options.VerticalSpacing > 1000)
            {
                message = "页边距或间距数值过大。";
                return false;
            }

            if (options.AutoPageStartPage < 1 || options.AutoPageStartPage > 999)
            {
                message = "自动分页起始页必须在 1 到 999 之间。";
                return false;
            }

            if (options.Rows.Count == 0)
            {
                message = "请先导入数据。";
                return false;
            }

            if (options.TemplateShapeIds.Count == 0)
            {
                message = "请先框选母版对象并点击设为模板。";
                return false;
            }

            if (options.Bindings.Count == 0)
            {
                message = "请至少绑定一个模板对象到数据列。";
                return false;
            }

            var templateShapeIds = new HashSet<int>(options.TemplateShapeIds);
            if (!IsKnownImageFit(options.ImageFit))
            {
                message = "不支持当前图片适配方式。";
                return false;
            }

            if (!IsKnownDataSource(options.DataSource))
            {
                message = "不支持当前数据源类型。";
                return false;
            }

            var boundShapeIds = new HashSet<int>();
            foreach (var binding in options.Bindings)
            {
                if (!IsKnownBindingTarget(binding.TargetType))
                {
                    message = "不支持当前绑定目标类型。";
                    return false;
                }

                if (binding.ShapeIds.Count == 0)
                {
                    message = "绑定字段前，请先选中模板中的目标对象。";
                    return false;
                }

                foreach (var shapeId in binding.ShapeIds)
                {
                    if (!boundShapeIds.Add(shapeId))
                    {
                        message = "同一对象只能绑定一个数据列。";
                        return false;
                    }

                    if (!string.Equals(binding.TargetType, "image", StringComparison.OrdinalIgnoreCase)
                        && !templateShapeIds.Contains(shapeId))
                    {
                        message = "已绑定对象必须包含在当前模板选区内。";
                        return false;
                    }
                }

                var fieldExists = false;
                foreach (var row in options.Rows)
                {
                    if (row.ContainsKey(binding.Field))
                    {
                        fieldExists = true;
                        break;
                    }
                }

                if (!fieldExists)
                {
                    message = "绑定字段在已导入数据中不存在。";
                    return false;
                }
            }

            return true;
        }

        private static IReadOnlyList<MissingImagePath> FindMissingImagePaths(BatchLayoutOptions options)
        {
            var result = new List<MissingImagePath>();
            foreach (var binding in options.Bindings)
            {
                if (!string.Equals(binding.TargetType, "image", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                for (var index = 0; index < options.Rows.Count; index++)
                {
                    var row = options.Rows[index];
                    var path = NormalizeImagePath(row.TryGetValue(binding.Field, out var rawPath) ? rawPath : null);
                    if (string.IsNullOrWhiteSpace(path) || !LooksLikeLocalImagePath(path))
                    {
                        continue;
                    }

                    if (!File.Exists(path))
                    {
                        result.Add(new MissingImagePath(index + 1, binding.Field, path));
                    }
                }
            }

            return result;
        }

        private static JArray CreateMissingImagePathPayload(IReadOnlyList<MissingImagePath> missingImagePaths)
        {
            var array = new JArray();
            foreach (var item in missingImagePaths)
            {
                array.Add(new JObject
                {
                    ["rowIndex"] = item.RowIndex,
                    ["field"] = item.Field,
                    ["path"] = item.Path
                });
            }

            return array;
        }

        private static string NormalizeImagePath(string? path)
        {
            if (string.IsNullOrWhiteSpace(path))
            {
                return string.Empty;
            }

            var value = Environment.ExpandEnvironmentVariables((path ?? string.Empty).Trim().Trim('"', '\''));
            if (Uri.TryCreate(value, UriKind.Absolute, out var uri) && uri.IsFile)
            {
                return uri.LocalPath;
            }

            return value;
        }

        private static bool LooksLikeLocalImagePath(string path)
        {
            try
            {
                if (Path.IsPathRooted(path))
                {
                    return true;
                }
            }
            catch
            {
                return false;
            }

            return false;
        }

        private static IReadOnlyList<int> ReadTemplateShapeIds(JToken? token)
        {
            var result = new List<int>();
            if (token is not JArray array)
            {
                return result;
            }

            foreach (var item in array)
            {
                var value = item.Value<int?>();
                if (value != null && value.Value > 0)
                {
                    result.Add(value.Value);
                }
            }

            return result;
        }

        private static bool IsKnownImageFit(string value)
        {
            return string.Equals(value, "fill", StringComparison.OrdinalIgnoreCase)
                || string.Equals(value, "fit", StringComparison.OrdinalIgnoreCase)
                || string.Equals(value, "stretch", StringComparison.OrdinalIgnoreCase)
                || string.Equals(value, "center", StringComparison.OrdinalIgnoreCase)
                || string.Equals(value, "contain", StringComparison.OrdinalIgnoreCase)
                || string.Equals(value, "cover", StringComparison.OrdinalIgnoreCase);
        }

        private static bool IsKnownDataSource(string value)
        {
            return string.Equals(value, "excel", StringComparison.OrdinalIgnoreCase)
                || string.Equals(value, "paste", StringComparison.OrdinalIgnoreCase)
                || string.Equals(value, "manual", StringComparison.OrdinalIgnoreCase);
        }

        private static bool IsKnownBindingTarget(string value)
        {
            return string.Equals(value, "text", StringComparison.OrdinalIgnoreCase)
                || string.Equals(value, "image", StringComparison.OrdinalIgnoreCase);
        }

        private static int ReadInt(JObject payload, string key, int fallback)
        {
            var value = payload.Value<int?>(key);
            return value ?? fallback;
        }

        private static double ReadDouble(JObject payload, string key, double fallback)
        {
            var value = payload.Value<double?>(key);
            return value ?? fallback;
        }

        private static IReadOnlyList<BatchLayoutBinding> ReadBindings(JToken? token)
        {
            var result = new List<BatchLayoutBinding>();
            if (token is not JArray array)
            {
                return result;
            }

            foreach (var item in array)
            {
                var field = item.Value<string>("field");
                var targetType = item.Value<string>("targetType");
                if (string.IsNullOrWhiteSpace(field) || string.IsNullOrWhiteSpace(targetType))
                {
                    continue;
                }

                result.Add(new BatchLayoutBinding(field!.Trim(), targetType!.Trim(), ReadShapeIds(item["shapeIds"])));
            }

            return result;
        }

        private static IReadOnlyList<int> ReadShapeIds(JToken? token)
        {
            var result = new List<int>();
            if (token is not JArray array)
            {
                return result;
            }

            foreach (var item in array)
            {
                var value = item.Value<int?>();
                if (value != null && value.Value > 0)
                {
                    result.Add(value.Value);
                }
            }

            return result;
        }

        private static IReadOnlyList<IDictionary<string, string>> ReadRows(JToken? token)
        {
            var result = new List<IDictionary<string, string>>();
            if (token is not JArray array)
            {
                return result;
            }

            foreach (var item in array)
            {
                if (item is not JObject rowObject)
                {
                    continue;
                }

                var row = new Dictionary<string, string>();
                foreach (var property in rowObject.Properties())
                {
                    row[property.Name] = property.Value.Type == JTokenType.Null ? string.Empty : property.Value.ToString();
                }

                if (row.Count > 0)
                {
                    result.Add(row);
                }
            }

            return result;
        }

        private void PublishFailed(string errorCode, string message)
        {
            _eventBus.Publish(EventDto.Create(EventTypes.TaskFailed, new JObject
            {
                ["action"] = Actions.BatchLayout,
                ["errorCode"] = errorCode,
                ["message"] = message
            }));
        }

        private void PublishProgress(BatchLayoutProgress progress)
        {
            var rows = Math.Max(0, progress.Rows);
            var arranged = Math.Max(0, progress.Arranged);
            var percent = rows <= 0
                ? 0
                : Math.Max(0, Math.Min(100, (int)Math.Round(arranged * 100.0 / rows)));

            _eventBus.Publish(EventDto.Create(EventTypes.TaskProgress, new JObject
            {
                ["action"] = Actions.BatchLayout,
                ["arranged"] = arranged,
                ["rows"] = rows,
                ["pages"] = Math.Max(0, progress.Pages),
                ["percent"] = percent
            }));
        }

        private static bool AllowsLazyHostResolution(ICorelDocumentAdapter adapter)
        {
            var typeName = adapter.GetType().FullName ?? string.Empty;
            return typeName.StartsWith("Moyu.Cdr.Host.Environment.", StringComparison.Ordinal);
        }

        private sealed class MissingImagePath
        {
            public MissingImagePath(int rowIndex, string field, string path)
            {
                RowIndex = rowIndex;
                Field = field;
                Path = path;
            }

            public int RowIndex { get; }

            public string Field { get; }

            public string Path { get; }
        }
    }
}
