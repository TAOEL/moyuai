namespace Moyu.Cdr.Core.Host
{
    public sealed class FontManagerApplyResult
    {
        public FontManagerApplyResult(int updatedTextCount, int scannedTextCount)
        {
            UpdatedTextCount = updatedTextCount;
            ScannedTextCount = scannedTextCount;
        }

        public int UpdatedTextCount { get; }
        public int ScannedTextCount { get; }
    }
}
