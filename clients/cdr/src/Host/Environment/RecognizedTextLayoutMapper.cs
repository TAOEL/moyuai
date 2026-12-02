using System;
using System.Collections.Generic;
using System.Linq;
using Moyu.Cdr.Core.Host;

namespace Moyu.Cdr.Host.Environment
{
    internal sealed class RecognizedTextPlacement
    {
        public RecognizedTextPlacement(double left, double top, double height, double angleDegrees)
        {
            Left = left;
            Top = top;
            Height = height;
            AngleDegrees = angleDegrees;
        }

        public double Left { get; }
        public double Top { get; }
        public double Height { get; }
        public double AngleDegrees { get; }
    }

    internal static class RecognizedTextLayoutMapper
    {
        public static RecognizedTextPlacement Map(
            SmartTranslateOcrTextLine line,
            int imageWidth,
            int imageHeight,
            double selectionLeft,
            double selectionTop,
            double selectionWidth,
            double selectionHeight,
            int offsetX,
            int offsetY)
        {
            if (line.Polygon != null && line.Polygon.Count >= 4)
            {
                var points = line.Polygon
                    .Select(point => MapPoint(
                        point.X,
                        point.Y,
                        imageWidth,
                        imageHeight,
                        selectionLeft,
                        selectionTop,
                        selectionWidth,
                        selectionHeight,
                        offsetX,
                        offsetY))
                    .ToList();

                var left = points.Min(point => point.X);
                var top = points.Min(point => point.Y);
                var height = ResolvePolygonHeight(points);
                return new RecognizedTextPlacement(
                    left,
                    top,
                    Math.Max(0.1, height),
                    line.AngleDegrees);
            }

            return new RecognizedTextPlacement(
                selectionLeft + (line.Left / imageWidth * selectionWidth) + offsetX,
                selectionTop - (line.Top / imageHeight * selectionHeight) + offsetY,
                Math.Max(0.1, line.Height / imageHeight * selectionHeight),
                0);
        }

        private static LayoutPoint MapPoint(
            double x,
            double y,
            int imageWidth,
            int imageHeight,
            double selectionLeft,
            double selectionTop,
            double selectionWidth,
            double selectionHeight,
            int offsetX,
            int offsetY)
        {
            return new LayoutPoint(
                selectionLeft + (x / imageWidth * selectionWidth) + offsetX,
                selectionTop - (y / imageHeight * selectionHeight) + offsetY);
        }

        private static double ResolvePolygonHeight(IReadOnlyList<LayoutPoint> points)
        {
            var edgeA = Distance(points[0], points[3]);
            var edgeB = Distance(points[1], points[2]);
            var height = (edgeA + edgeB) / 2;
            if (height > 0.001)
            {
                return height;
            }

            return points.Max(point => point.Y) - points.Min(point => point.Y);
        }

        private static double Distance(LayoutPoint first, LayoutPoint second)
        {
            var dx = second.X - first.X;
            var dy = second.Y - first.Y;
            return Math.Sqrt(dx * dx + dy * dy);
        }

        private readonly struct LayoutPoint
        {
            public LayoutPoint(double x, double y)
            {
                X = x;
                Y = y;
            }

            public double X { get; }
            public double Y { get; }
        }
    }
}
