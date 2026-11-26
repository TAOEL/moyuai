namespace Moyu.Cdr.Core.Host
{
    public sealed class FontManagerCreateDocumentFontListResult
    {
        public FontManagerCreateDocumentFontListResult(int createdShapeCount, int totalFamilies)
        {
            CreatedShapeCount = createdShapeCount;
            TotalFamilies = totalFamilies;
        }

        public int CreatedShapeCount { get; }
        public int TotalFamilies { get; }
    }
}
