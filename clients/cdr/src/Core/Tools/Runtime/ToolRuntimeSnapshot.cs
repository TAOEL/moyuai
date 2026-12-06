using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;
using Moyu.Cdr.Core.Selection;

namespace Moyu.Cdr.Core.Tools.Runtime
{
    /// <summary>
    /// detectToolRuntime 返回的面板快照，只承载“当前文档/选区”展示所需字段。
    /// 与业务命令参数隔离，避免面板刷新时触发授权或对象修改。
    /// </summary>
    public sealed class ToolRuntimeSnapshot
    {
        private ToolRuntimeSnapshot(
            bool hasDocument,
            string documentName,
            int selectionCount,
            IReadOnlyList<string> objectTypes,
            DateTimeOffset updatedAtUtc)
        {
            HasDocument = hasDocument;
            DocumentName = documentName ?? string.Empty;
            SelectionCount = Math.Max(0, selectionCount);
            ObjectTypes = objectTypes ?? Array.Empty<string>();
            UpdatedAtUtc = updatedAtUtc;
        }

        public bool HasDocument { get; }
        public string DocumentName { get; }
        public int SelectionCount { get; }
        public IReadOnlyList<string> ObjectTypes { get; }
        public DateTimeOffset UpdatedAtUtc { get; }

        public static ToolRuntimeSnapshot NoDocument(DateTimeOffset updatedAtUtc)
        {
            return new ToolRuntimeSnapshot(false, string.Empty, 0, Array.Empty<string>(), updatedAtUtc);
        }

        public static ToolRuntimeSnapshot FromSelectionSnapshot(SelectionSnapshot snapshot, DateTimeOffset updatedAtUtc)
        {
            var shapes = snapshot?.Shapes ?? Array.Empty<SelectionShapeSnapshot>();
            var labels = new List<string>();
            foreach (var shape in shapes)
            {
                var label = CorelShapeTypeLabels.Resolve(shape.ShapeType, shape.TypeName);
                if (!labels.Contains(label, StringComparer.Ordinal))
                {
                    labels.Add(label);
                }
            }

            return new ToolRuntimeSnapshot(
                true,
                snapshot?.DocumentName ?? string.Empty,
                snapshot?.ShapeIds.Count ?? 0,
                labels,
                updatedAtUtc);
        }

        public JObject ToJson()
        {
            var types = new JArray();
            foreach (var label in ObjectTypes)
            {
                types.Add(label);
            }

            return new JObject
            {
                ["hasDocument"] = HasDocument,
                ["documentName"] = DocumentName,
                ["selectionCount"] = SelectionCount,
                ["objectTypes"] = types,
                ["objectTypeCount"] = ObjectTypes.Count,
                ["updatedAt"] = UpdatedAtUtc.ToUniversalTime().ToString("o")
            };
        }
    }
}
