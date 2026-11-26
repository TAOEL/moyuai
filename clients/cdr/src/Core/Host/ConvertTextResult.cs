namespace Moyu.Cdr.Core.Host
{
    public sealed class ConvertTextResult
    {
        public ConvertTextResult(int converted, int skipped, int total)
            : this(converted, skipped, total, 0, 0, 0)
        {
        }

        public ConvertTextResult(int converted, int skipped, int total, int textCount, int outlineCount, int shapeCount)
        {
            Converted = converted;
            Skipped = skipped;
            Total = total;
            TextCount = textCount;
            OutlineCount = outlineCount;
            ShapeCount = shapeCount;
        }

        public int Converted { get; }
        public int Skipped { get; }
        public int Total { get; }
        public int TextCount { get; }
        public int OutlineCount { get; }
        public int ShapeCount { get; }
    }
}
