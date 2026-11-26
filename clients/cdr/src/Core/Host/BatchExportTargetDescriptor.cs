namespace Moyu.Cdr.Core.Host
{
    public sealed class BatchExportTargetDescriptor
    {
        public BatchExportTargetDescriptor(int index, int? pageIndex, int? shapeId, string kind)
        {
            Index = index;
            PageIndex = pageIndex;
            ShapeId = shapeId;
            Kind = kind ?? string.Empty;
        }

        public int Index { get; }
        public int? PageIndex { get; }
        public int? ShapeId { get; }
        public string Kind { get; }
    }
}
