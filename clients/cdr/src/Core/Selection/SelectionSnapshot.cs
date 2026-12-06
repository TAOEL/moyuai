using System.Collections.Generic;
using System.Linq;

namespace Moyu.Cdr.Core.Selection
{
    public sealed class SelectionSnapshot
    {
        public SelectionSnapshot(IEnumerable<int> shapeIds)
            : this(
                string.Empty,
                (shapeIds ?? Enumerable.Empty<int>())
                    .Select(id => new SelectionShapeSnapshot(id, 0)))
        {
        }

        public SelectionSnapshot(string? documentName, IEnumerable<SelectionShapeSnapshot> shapes)
        {
            var materialized = (shapes ?? Enumerable.Empty<SelectionShapeSnapshot>()).ToList();
            DocumentName = documentName ?? string.Empty;
            Shapes = materialized.AsReadOnly();
            ShapeIds = materialized.Select(shape => shape.Id).ToList().AsReadOnly();
        }

        /// <summary>
        /// 宿主当前活动文档名。无文档时为空字符串，由展示层明确显示“无文档”。
        /// </summary>
        public string DocumentName { get; }

        /// <summary>
        /// 选中对象的轻量元数据；旧构造函数只填 Id，类型未知时展示层必须显示未知，不能猜测。
        /// </summary>
        public IReadOnlyList<SelectionShapeSnapshot> Shapes { get; }

        public IReadOnlyList<int> ShapeIds { get; }
    }
}
