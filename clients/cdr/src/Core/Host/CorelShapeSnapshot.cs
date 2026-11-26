namespace Moyu.Cdr.Core.Host
{
    public sealed class CorelShapeSnapshot
    {
        public CorelShapeSnapshot(
            int id,
            bool isLocked,
            bool isHidden,
            bool isText = false,
            bool hasOutline = false,
            bool isPresetShape = false,
            int shapeType = 0,
            bool isPowerClipContainer = false)
        {
            Id = id;
            IsLocked = isLocked;
            IsHidden = isHidden;
            IsText = isText;
            HasOutline = hasOutline;
            IsPresetShape = isPresetShape;
            ShapeType = shapeType;
            IsPowerClipContainer = isPowerClipContainer;
        }

        public int Id { get; }
        public bool IsLocked { get; }
        public bool IsHidden { get; }
        public bool IsText { get; }
        public bool HasOutline { get; }
        public bool IsPresetShape { get; }
        public int ShapeType { get; }
        public bool IsPowerClipContainer { get; }
    }
}
