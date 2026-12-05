using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Newtonsoft.Json.Linq;

namespace Moyu.Cdr.Host.NativePanels.Components
{
    public enum SnapshotPreviewTone
    {
        Neutral,
        Ready,
        Warning,
        Busy,
        Error
    }

    /// <summary>
    /// 只负责把 detectToolRuntime 的快照字段转成面板文案。
    /// 刷新失败或无快照时会主动清空旧文档/旧选区，避免把历史值当成当前值。
    /// </summary>
    public sealed class SnapshotPreviewState
    {
        private SnapshotPreviewState(
            string documentText,
            string selectionText,
            string typeText,
            string statusText,
            string updatedText,
            SnapshotPreviewTone tone,
            bool isFailure)
        {
            DocumentText = documentText;
            SelectionText = selectionText;
            TypeText = typeText;
            StatusText = statusText;
            UpdatedText = updatedText;
            Tone = tone;
            IsFailure = isFailure;
        }

        public string DocumentText { get; }
        public string SelectionText { get; }
        public string TypeText { get; }
        public string StatusText { get; }
        public string UpdatedText { get; }
        public SnapshotPreviewTone Tone { get; }
        public bool IsFailure { get; }

        public static SnapshotPreviewState Waiting()
        {
            return Create("等待读取", "—", "—", "等待刷新", "更新时间 —", SnapshotPreviewTone.Neutral, false);
        }

        public static SnapshotPreviewState Refreshing()
        {
            return Create("读取中…", "—", "—", "刷新中", "更新时间 —", SnapshotPreviewTone.Busy, false);
        }

        public static SnapshotPreviewState NotSupported()
        {
            return Create("当前工具不读取实时快照", "—", "—", "仅显示工具自身状态", "更新时间 —", SnapshotPreviewTone.Neutral, false);
        }

        public static SnapshotPreviewState Failure(string message)
        {
            var status = string.IsNullOrWhiteSpace(message) ? "读取失败" : message;
            return Create("—", "—", "—", status, "更新时间 —", SnapshotPreviewTone.Error, true);
        }

        public static SnapshotPreviewState FromPayload(JObject? payload)
        {
            if (payload?["snapshot"] is not JObject snapshot)
            {
                return Failure("读取失败：未返回快照字段");
            }

            var hasDocument = snapshot.Value<bool?>("hasDocument") ?? false;
            var documentName = (snapshot.Value<string>("documentName") ?? string.Empty).Trim();
            var selectionCount = Math.Max(0, snapshot.Value<int?>("selectionCount") ?? 0);
            var objectTypes = ReadObjectTypes(snapshot["objectTypes"]);
            var updatedText = FormatUpdatedAt(snapshot.Value<string>("updatedAt"));

            if (!hasDocument)
            {
                return Create("无文档", "0 个对象", "—", "无文档", updatedText, SnapshotPreviewTone.Neutral, false);
            }

            var documentText = string.IsNullOrWhiteSpace(documentName) ? "未命名文档" : documentName;
            if (selectionCount == 0)
            {
                return Create(documentText, "0 个对象", "—", "无选区", updatedText, SnapshotPreviewTone.Warning, false);
            }

            var typeText = objectTypes.Count == 0 ? "未知类型" : string.Join("、", objectTypes);
            var status = objectTypes.Count == 0 ? "已读取（类型未知）" : "实时快照";
            return Create(documentText, selectionCount + " 个对象", typeText, status, updatedText, SnapshotPreviewTone.Ready, false);
        }

        private static IReadOnlyList<string> ReadObjectTypes(JToken? token)
        {
            if (token is not JArray array)
            {
                return Array.Empty<string>();
            }

            return array
                .Select(item => item.Value<string>()?.Trim() ?? string.Empty)
                .Where(value => value.Length > 0)
                .Distinct(StringComparer.Ordinal)
                .ToList()
                .AsReadOnly();
        }

        private static string FormatUpdatedAt(string? value)
        {
            if (string.IsNullOrWhiteSpace(value)
                || !DateTimeOffset.TryParse(
                    value,
                    CultureInfo.InvariantCulture,
                    DateTimeStyles.RoundtripKind,
                    out var updatedAt))
            {
                return "更新时间 —";
            }

            return "更新 " + updatedAt.ToLocalTime().ToString("HH:mm:ss", CultureInfo.InvariantCulture);
        }

        private static SnapshotPreviewState Create(
            string documentText,
            string selectionText,
            string typeText,
            string statusText,
            string updatedText,
            SnapshotPreviewTone tone,
            bool isFailure)
        {
            return new SnapshotPreviewState(
                documentText,
                selectionText,
                typeText,
                statusText,
                updatedText,
                tone,
                isFailure);
        }
    }
}
