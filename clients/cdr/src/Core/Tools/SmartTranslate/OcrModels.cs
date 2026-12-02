using System;
using System.Collections.Generic;
using System.Linq;
using Moyu.Cdr.Core.Host;

namespace Moyu.Cdr.Core.Tools.SmartTranslate
{
    public sealed class OcrPoint
    {
        public OcrPoint(double x, double y)
        {
            X = x;
            Y = y;
        }

        public double X { get; }
        public double Y { get; }
    }

    public class OcrTextLine
    {
        public OcrTextLine(
            string text,
            double left,
            double top,
            double width,
            double height,
            double confidence,
            string color,
            IReadOnlyList<OcrPoint>? polygon = null)
        {
            Text = text ?? string.Empty;
            Left = left;
            Top = top;
            Width = width;
            Height = height;
            Confidence = confidence;
            Color = color ?? string.Empty;
            Polygon = polygon ?? Array.Empty<OcrPoint>();
            AngleDegrees = CalculateAngleDegrees(Polygon);
        }

        public string Text { get; }
        public double Left { get; }
        public double Top { get; }
        public double Width { get; }
        public double Height { get; }
        public double Confidence { get; }
        public string Color { get; }
        public IReadOnlyList<OcrPoint> Polygon { get; }
        public double AngleDegrees { get; }

        public OcrTextLine WithBounds(
            double left,
            double top,
            double width,
            double height,
            IReadOnlyList<OcrPoint>? polygon = null)
        {
            return new OcrTextLine(
                Text,
                left,
                top,
                width,
                height,
                Confidence,
                Color,
                polygon ?? Polygon);
        }

        private static double CalculateAngleDegrees(IReadOnlyList<OcrPoint> polygon)
        {
            if (polygon == null || polygon.Count < 2)
            {
                return 0;
            }

            var dx = polygon[1].X - polygon[0].X;
            var dy = polygon[1].Y - polygon[0].Y;
            if (Math.Abs(dx) < 0.000001 && Math.Abs(dy) < 0.000001)
            {
                return 0;
            }

            return Math.Atan2(dy, dx) * 180.0 / Math.PI;
        }
    }

    public sealed class OcrDocument
    {
        public OcrDocument(
            int imageWidth,
            int imageHeight,
            string coordinateSystem,
            IReadOnlyList<OcrTextLine> lines,
            string engine)
        {
            ImageWidth = imageWidth;
            ImageHeight = imageHeight;
            CoordinateSystem = string.IsNullOrWhiteSpace(coordinateSystem) ? "pixel_top_left" : coordinateSystem.Trim();
            Lines = lines ?? Array.Empty<OcrTextLine>();
            Engine = engine ?? string.Empty;
        }

        public int ImageWidth { get; }
        public int ImageHeight { get; }
        public string CoordinateSystem { get; }
        public IReadOnlyList<OcrTextLine> Lines { get; }
        public string Engine { get; }
    }

    public static class OcrDocumentExtensions
    {
        public static IReadOnlyList<SmartTranslateOcrTextLine> ToLegacyLines(this OcrDocument document)
        {
            if (document == null || document.Lines.Count == 0)
            {
                return Array.Empty<SmartTranslateOcrTextLine>();
            }

            return document.Lines
                .Select(line => new SmartTranslateOcrTextLine(
                    line.Text,
                    line.Left,
                    line.Top,
                    line.Width,
                    line.Height,
                    line.Confidence,
                    line.Color,
                    line.Polygon))
                .ToList();
        }
    }
}
