using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;
using Moyu.Cdr.Bridge.DTO;
using Moyu.Cdr.Core.Host;
using Moyu.Cdr.Core.Selection;
using Moyu.Cdr.Shared;

namespace Moyu.Cdr.Core.Tools.Runtime
{
    public sealed class DetectToolRuntimeService : IToolService
    {
        private readonly ICorelDocumentAdapter _documentAdapter;
        private readonly ISelectionSnapshotService _selectionSnapshotService;

        public DetectToolRuntimeService(ICorelDocumentAdapter documentAdapter, ISelectionSnapshotService selectionSnapshotService)
        {
            _documentAdapter = documentAdapter;
            _selectionSnapshotService = selectionSnapshotService;
        }

        public async Task<ResponseDto> ExecuteAsync(RequestDto dto, CancellationToken token)
        {
            var targetAction = dto.Payload.Value<string>("targetAction");
            if (string.IsNullOrWhiteSpace(targetAction))
            {
                return CreateRuntimeResponse(dto.RequestId, RuntimeState.Error, ErrorCodes.InvalidPayload);
            }

            if (!_documentAdapter.HasOpenDocument)
            {
                return CreateRuntimeResponse(
                    dto.RequestId,
                    RuntimeState.NoDocument,
                    ErrorCodes.NoDocument,
                    snapshot: ToolRuntimeSnapshot.NoDocument(DateTimeOffset.UtcNow));
            }

            // 先抓取一次当前快照，再进入各工具的参数校验。
            // 这样即使参数校验失败，面板也能明确展示“当前没有旧值被沿用”，而不是停留在上一次数据。
            var selectionSnapshot = await _selectionSnapshotService.CaptureAsync(token).ConfigureAwait(false);
            var runtimeSnapshot = ToolRuntimeSnapshot.FromSelectionSnapshot(selectionSnapshot, DateTimeOffset.UtcNow);

            switch (targetAction)
            {
                case Actions.CenterObjects:
                    return await DetectSelectionToolAsync(dto, selectionSnapshot, runtimeSnapshot, token).ConfigureAwait(false);
                case Actions.NormalizeSize:
                    return await DetectNormalizeAsync(dto, selectionSnapshot, runtimeSnapshot, token).ConfigureAwait(false);
                case Actions.CleanupRedundant:
                    return DetectCleanup(dto, runtimeSnapshot);
                case Actions.BatchLayout:
                    return DetectBatchLayout(dto, runtimeSnapshot);
                default:
                    return CreateRuntimeResponse(dto.RequestId, RuntimeState.Error, ErrorCodes.InvalidPayload);
            }
        }

        private async Task<ResponseDto> DetectSelectionToolAsync(
            RequestDto dto,
            SelectionSnapshot snapshot,
            ToolRuntimeSnapshot runtimeSnapshot,
            CancellationToken token)
        {
            if (snapshot.ShapeIds.Count == 0)
            {
                return CreateRuntimeResponse(
                    dto.RequestId,
                    RuntimeState.NoSelection,
                    ErrorCodes.EmptySelection,
                    "未选中对象。",
                    snapshot: runtimeSnapshot);
            }

            if (!await _documentAdapter.CanResolveSelectionSnapshotAsync(snapshot, token).ConfigureAwait(false))
            {
                return CreateRuntimeResponse(
                    dto.RequestId,
                    RuntimeState.NoSelection,
                    ErrorCodes.EmptySelection,
                    "选区对象已失效，请重新选择。",
                    snapshot: runtimeSnapshot);
            }

            var targetAction = dto.Payload.Value<string>("targetAction");
            if (targetAction == Actions.CenterObjects)
            {
                var mode = dto.Payload.Value<string>("mode") ?? "group";
                if (mode != "group" && mode != "individual" && mode != "page")
                {
                    return CreateRuntimeResponse(
                        dto.RequestId,
                        RuntimeState.Error,
                        ErrorCodes.InvalidPayload,
                        snapshot: runtimeSnapshot);
                }

                if (mode == "page" && snapshot.ShapeIds.Count != 1)
                {
                    return CreateRuntimeResponse(
                        dto.RequestId,
                        RuntimeState.Error,
                        ErrorCodes.InvalidPayload,
                        "请选择单个对象。",
                        snapshot: runtimeSnapshot);
                }
            }

            return CreateRuntimeResponse(
                dto.RequestId,
                RuntimeState.Ready,
                null,
                "就绪。",
                new JObject { ["selectionCount"] = snapshot.ShapeIds.Count },
                runtimeSnapshot);
        }

        private async Task<ResponseDto> DetectNormalizeAsync(
            RequestDto dto,
            SelectionSnapshot snapshot,
            ToolRuntimeSnapshot runtimeSnapshot,
            CancellationToken token)
        {
            var width = dto.Payload.Value<double?>("width");
            var height = dto.Payload.Value<double?>("height");
            var outlineWidth = dto.Payload.Value<double?>("outlineWidth");
            if (width == null && height == null && outlineWidth == null)
            {
                return CreateRuntimeResponse(
                    dto.RequestId,
                    RuntimeState.Error,
                    ErrorCodes.InvalidPayload,
                    "请填写参数。",
                    snapshot: runtimeSnapshot);
            }

            if (!IsValidPositiveSize(width) || !IsValidPositiveSize(height) || !IsValidOutlineWidth(outlineWidth))
            {
                return CreateRuntimeResponse(
                    dto.RequestId,
                    RuntimeState.Error,
                    ErrorCodes.InvalidPayload,
                    "参数无效。",
                    snapshot: runtimeSnapshot);
            }

            return await DetectSelectionToolAsync(dto, snapshot, runtimeSnapshot, token).ConfigureAwait(false);
        }

        private ResponseDto DetectCleanup(RequestDto dto, ToolRuntimeSnapshot runtimeSnapshot)
        {
            if (dto.Payload.Value<bool?>("confirmed") != true)
            {
                return CreateRuntimeResponse(
                    dto.RequestId,
                    RuntimeState.NoTargetObject,
                    null,
                    "请先确认。",
                    snapshot: runtimeSnapshot);
            }

            return CreateRuntimeResponse(
                dto.RequestId,
                RuntimeState.Ready,
                null,
                "就绪。",
                snapshot: runtimeSnapshot);
        }

        private ResponseDto DetectBatchLayout(RequestDto dto, ToolRuntimeSnapshot runtimeSnapshot)
        {
            var perRow = dto.Payload.Value<int?>("perRow") ?? 3;
            var pageMargin = dto.Payload.Value<double?>("pageMargin") ?? 0;
            var hSpacing = dto.Payload.Value<double?>("horizontalSpacing") ?? 0;
            var vSpacing = dto.Payload.Value<double?>("verticalSpacing") ?? 0;
            var autoPageStartPage = dto.Payload.Value<int?>("autoPageStartPage") ?? 2;
            _ = dto.Payload.Value<bool?>("groupLayouts") ?? true;
            if (perRow < 1 || perRow > 24
                || !IsValidNonNegativeSize(pageMargin)
                || !IsValidNonNegativeSize(hSpacing)
                || !IsValidNonNegativeSize(vSpacing)
                || autoPageStartPage < 1
                || autoPageStartPage > 999)
            {
                return CreateRuntimeResponse(
                    dto.RequestId,
                    RuntimeState.Error,
                    ErrorCodes.InvalidPayload,
                    "参数无效。",
                    snapshot: runtimeSnapshot);
            }

            var rowCount = ReadRowCount(dto.Payload);
            if (rowCount == 0)
            {
                return CreateRuntimeResponse(
                    dto.RequestId,
                    RuntimeState.NoTargetObject,
                    null,
                    "请先导入数据。",
                    snapshot: runtimeSnapshot);
            }

            var templateShapeIds = ReadTemplateShapeIds(dto.Payload["templateShapeIds"]);
            if (templateShapeIds.Count == 0)
            {
                return CreateRuntimeResponse(
                    dto.RequestId,
                    RuntimeState.NoSelection,
                    ErrorCodes.EmptySelection,
                    "请先设为模板。",
                    snapshot: runtimeSnapshot);
            }

            if (dto.Payload["bindings"] is not JArray bindings || bindings.Count == 0)
            {
                return CreateRuntimeResponse(
                    dto.RequestId,
                    RuntimeState.NoTargetObject,
                    null,
                    "请先绑定对象。",
                    snapshot: runtimeSnapshot);
            }

            var templateIdSet = new HashSet<int>(templateShapeIds);
            var boundShapeIds = new HashSet<int>();
            foreach (var binding in bindings.OfType<JObject>())
            {
                var shapeIds = ReadTemplateShapeIds(binding["shapeIds"]);
                if (shapeIds.Count == 0)
                {
                    return CreateRuntimeResponse(
                        dto.RequestId,
                        RuntimeState.NoTargetObject,
                        ErrorCodes.EmptySelection,
                        "请先绑定对象。",
                        snapshot: runtimeSnapshot);
                }

                foreach (var shapeId in shapeIds)
                {
                    if (!boundShapeIds.Add(shapeId))
                    {
                        return CreateRuntimeResponse(
                            dto.RequestId,
                            RuntimeState.NoTargetObject,
                            ErrorCodes.InvalidPayload,
                            "绑定重复。",
                            snapshot: runtimeSnapshot);
                    }

                    if (!templateIdSet.Contains(shapeId))
                    {
                        return CreateRuntimeResponse(
                            dto.RequestId,
                            RuntimeState.NoTargetObject,
                            ErrorCodes.EmptySelection,
                            "绑定不在模板内。",
                            snapshot: runtimeSnapshot);
                    }
                }
            }

            return CreateRuntimeResponse(
                dto.RequestId,
                RuntimeState.Ready,
                null,
                "就绪。",
                new JObject
                {
                    // 这里的 selectionCount 仍是“模板对象数”，不要和快照里的当前选区混用。
                    ["selectionCount"] = templateShapeIds.Count,
                    ["rowCount"] = rowCount
                },
                runtimeSnapshot);
        }

        private static int ReadRowCount(JObject payload)
        {
            if (payload["rows"] is JArray rows)
            {
                return rows.Count;
            }

            var rowCount = payload.Value<int?>("rowCount") ?? 0;
            return Math.Max(0, rowCount);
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

        private static bool IsValidPositiveSize(double? value)
        {
            return value == null || (!double.IsNaN(value.Value) && !double.IsInfinity(value.Value) && value.Value > 0);
        }

        private static bool IsValidOutlineWidth(double? value)
        {
            return value == null || (!double.IsNaN(value.Value) && !double.IsInfinity(value.Value) && value.Value >= 0);
        }

        private static bool IsValidNonNegativeSize(double? value)
        {
            return value == null || (!double.IsNaN(value.Value) && !double.IsInfinity(value.Value) && value.Value >= 0 && value.Value <= 1000);
        }

        private static ResponseDto CreateRuntimeResponse(
            string requestId,
            RuntimeState state,
            string? errorCode,
            string? message = null,
            JObject? payload = null,
            ToolRuntimeSnapshot? snapshot = null)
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

            if (snapshot != null)
            {
                responsePayload["snapshot"] = snapshot.ToJson();
            }

            return ResponseDto.Ok(requestId, responsePayload, result.Message);
        }
    }
}
