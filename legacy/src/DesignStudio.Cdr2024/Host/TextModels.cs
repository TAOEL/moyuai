using System.Collections.Generic;
using Corel.Interop.VGCore;

namespace DesignStudio.Cdr2024.Host
{
    internal sealed class TextBounds
    {
        public double X { get; set; }
        public double Y { get; set; }
        public double Width { get; set; }
        public double Height { get; set; }

        internal static TextBounds FromShape(Shape shape)
        {
            if (shape == null)
            {
                return null;
            }
            return new TextBounds
            {
                X = shape.PositionX,
                Y = shape.PositionY,
                Width = shape.SizeWidth,
                Height = shape.SizeHeight
            };
        }
    }

    internal sealed class TextFillInfo
    {
        public string Kind { get; set; }
        public string Hex { get; set; }
    }

    internal sealed class TextItemSnapshot
    {
        public int StaticId { get; set; }
        public int PageIndex { get; set; }
        public string Name { get; set; }
        public string Kind { get; set; }
        public string FontFamily { get; set; }
        public string FontStyle { get; set; }
        public double? FontSize { get; set; }
        public string TextPreview { get; set; }
        public int CharCount { get; set; }
        public TextFillInfo Fill { get; set; }
        public TextBounds Bounds { get; set; }
        public double Rotation { get; set; }
        public bool Locked { get; set; }
        public string SkipReason { get; set; }
    }

    internal sealed class TextListResult
    {
        public string Scope { get; set; }
        public string DocumentUnit { get; set; }
        public int PageIndex { get; set; }
        public int Total { get; set; }
        public int Returned { get; set; }
        public bool Truncated { get; set; }
        public List<TextItemSnapshot> Items { get; set; }
    }

    internal sealed class FontInfo
    {
        public string Family { get; set; }
        public string Style { get; set; }
        public string FullName { get; set; }
        public string PostScriptName { get; set; }
        public bool IsInstalled { get; set; }
    }

    internal sealed class FontListResult
    {
        public int Total { get; set; }
        public int Returned { get; set; }
        public bool Truncated { get; set; }
        public List<FontInfo> Items { get; set; }
    }

    internal sealed class TextMutationItem
    {
        public int StaticId { get; set; }
        public string Status { get; set; }
        public string Reason { get; set; }
        public string FromFont { get; set; }
        public string ToFont { get; set; }
        public double? BeforeFontSize { get; set; }
        public double? AfterFontSize { get; set; }
        public TextBounds BeforeBounds { get; set; }
        public TextBounds AfterBounds { get; set; }
        public bool? Fits { get; set; }
    }

    internal sealed class TextMutationResult
    {
        public string OperationId { get; set; }
        public int Total { get; set; }
        public int Changed { get; set; }
        public int Skipped { get; set; }
        public int Failed { get; set; }
        public bool ColorShift { get; set; }
        public List<TextMutationItem> Items { get; set; }
    }

    internal sealed class TextPadding
    {
        public double Left { get; set; }
        public double Right { get; set; }
        public double Top { get; set; }
        public double Bottom { get; set; }

        internal static TextPadding None
        {
            get { return new TextPadding(); }
        }
    }
}
