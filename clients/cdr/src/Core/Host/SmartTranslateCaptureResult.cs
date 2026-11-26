namespace Moyu.Cdr.Core.Host
{
    public sealed class SmartTranslateCaptureResult
    {
        public SmartTranslateCaptureResult(string imageData, string mimeType)
            : this(imageData, mimeType, 0, 0, 0, 0, 0, 0)
        {
        }

        public SmartTranslateCaptureResult(
            string imageData,
            string mimeType,
            int imageWidth,
            int imageHeight,
            double selectionLeft,
            double selectionTop,
            double selectionWidth,
            double selectionHeight)
        {
            ImageData = imageData ?? string.Empty;
            MimeType = mimeType ?? string.Empty;
            ImageWidth = imageWidth;
            ImageHeight = imageHeight;
            SelectionLeft = selectionLeft;
            SelectionTop = selectionTop;
            SelectionWidth = selectionWidth;
            SelectionHeight = selectionHeight;
        }

        public string ImageData { get; }
        public string MimeType { get; }
        public int ImageWidth { get; }
        public int ImageHeight { get; }
        public double SelectionLeft { get; }
        public double SelectionTop { get; }
        public double SelectionWidth { get; }
        public double SelectionHeight { get; }
    }
}
