namespace Moyu.Cdr.Core.Selection
{
    /// <summary>
    /// 记录单个选中对象的最小元数据。
    /// 面板只读取文档/选区，不执行对象修改，因此这里只保留类型判断所需字段。
    /// </summary>
    public sealed class SelectionShapeSnapshot
    {
        public SelectionShapeSnapshot(int id, int shapeType, string? typeName = null)
        {
            Id = id;
            ShapeType = shapeType;
            TypeName = typeName ?? string.Empty;
        }

        public int Id { get; }
        public int ShapeType { get; }
        public string TypeName { get; }
    }
}
