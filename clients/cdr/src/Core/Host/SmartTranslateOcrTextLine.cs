using System.Collections.Generic;
using Moyu.Cdr.Core.Tools.SmartTranslate;

namespace Moyu.Cdr.Core.Host
{
    public sealed class SmartTranslateOcrTextLine : OcrTextLine
    {
        public SmartTranslateOcrTextLine(
            string text,
            double left,
            double top,
            double width,
            double height,
            double confidence,
            string color)
            : this(text, left, top, width, height, confidence, color, null)
        {
        }

        public SmartTranslateOcrTextLine(
            string text,
            double left,
            double top,
            double width,
            double height,
            double confidence,
            string color,
            IReadOnlyList<OcrPoint>? polygon)
            : base(text, left, top, width, height, confidence, color, polygon)
        {
        }
    }
}
