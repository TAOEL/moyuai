using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace Moyu.Cdr.Host.Environment
{
    /// <summary>
    /// 横幅文字排版助手。负责样式分行与「宽度 + 高度」双约束的字号拟合，
    /// 避免长内容只按页高定字号后横向溢出页面。
    /// </summary>
    internal static class BannerTextLayout
    {
        public const double MaxTextWidthRatio = 0.9;
        public const double MaxTextHeightRatio = 0.68;
        public const double MinFontSizePoints = 4;
        public const double MaxFontSizePoints = 160;

        public static string NormalizeStyle(string? style)
        {
            var text = (style ?? string.Empty).Trim();
            if (text.Length == 0)
            {
                return "default";
            }

            if (string.Equals(text, "单行", StringComparison.OrdinalIgnoreCase)
                || string.Equals(text, "single", StringComparison.OrdinalIgnoreCase))
            {
                return "single";
            }

            if (string.Equals(text, "双行", StringComparison.OrdinalIgnoreCase)
                || string.Equals(text, "double", StringComparison.OrdinalIgnoreCase)
                || string.Equals(text, "twoLines", StringComparison.OrdinalIgnoreCase))
            {
                return "double";
            }

            return "default";
        }

        /// <summary>
        /// 按样式把内容拆成要绘制的文字行。<c>double</c> 在接近中点且更自然的断点处折成两行。
        /// </summary>
        public static IReadOnlyList<string> ResolveLines(string content, string style)
        {
            var text = (content ?? string.Empty).Trim();
            if (text.Length == 0)
            {
                return Array.Empty<string>();
            }

            if (!string.Equals(NormalizeStyle(style), "double", StringComparison.OrdinalIgnoreCase) || text.Length < 4)
            {
                return new[] { text };
            }

            var middle = text.Length / 2;
            var splitIndex = FindBreakIndex(text, middle);
            if (splitIndex <= 0 || splitIndex >= text.Length)
            {
                return new[] { text };
            }

            var first = text.Substring(0, splitIndex).Trim();
            var second = text.Substring(splitIndex).Trim();
            if (first.Length == 0 || second.Length == 0)
            {
                return new[] { text };
            }

            return new[] { first, second };
        }

        /// <summary>
        /// 以「页面可用宽度」和「单行目标高度」双约束迭代拟合字号，返回最终字号（磅）。
        /// 每轮同时读取实际宽高，取更紧的一侧作为修正因子，防止长文本横向溢出。
        /// </summary>
        public static double FitFontSizeToBox(object shape, double maxWidthMm, double maxHeightMm)
        {
            if (shape == null || maxWidthMm <= 0 || maxHeightMm <= 0)
            {
                return 0;
            }

            var fontSize = ConvertMmToPoints(maxHeightMm);
            for (var attempt = 0; attempt < 6; attempt++)
            {
                SetFontSize(shape, fontSize);

                var actualWidth = Measure(shape, "SizeWidth");
                var actualHeight = Measure(shape, "SizeHeight");
                if (actualWidth <= 0.001 || actualHeight <= 0.001)
                {
                    return fontSize;
                }

                var widthFactor = maxWidthMm / actualWidth;
                var heightFactor = maxHeightMm / actualHeight;
                var factor = Math.Min(widthFactor, heightFactor);
                factor = Math.Min(4, Math.Max(0.25, factor));

                if (Math.Abs(1 - factor) < 0.03)
                {
                    return fontSize;
                }

                fontSize = Math.Min(MaxFontSizePoints, Math.Max(MinFontSizePoints, fontSize * factor));
            }

            return fontSize;
        }

        public static double ConvertMmToPoints(double heightMm)
        {
            return heightMm <= 0
                ? 0
                : Math.Min(MaxFontSizePoints, Math.Max(MinFontSizePoints, heightMm * 72.0 / 25.4));
        }

        private static int FindBreakIndex(string text, int middle)
        {
            const string breakChars = " ，,、；;：:·|/-—";

            for (var offset = 0; offset < middle; offset++)
            {
                var right = middle + offset;
                if (right < text.Length && breakChars.IndexOf(text[right]) >= 0)
                {
                    return right + 1;
                }

                var left = middle - offset;
                if (left > 0 && breakChars.IndexOf(text[left]) >= 0)
                {
                    return left + 1;
                }
            }

            return middle;
        }

        private static double Measure(object shape, string propertyName)
        {
            try
            {
                var property = shape.GetType().GetProperty(propertyName);
                if (property != null)
                {
                    var value = property.GetValue(shape, null);
                    if (value != null)
                    {
                        return Convert.ToDouble(value, CultureInfo.InvariantCulture);
                    }
                }
            }
            catch
            {
            }

            try
            {
                dynamic dynamicShape = shape;
                return propertyName == "SizeWidth"
                    ? Convert.ToDouble(dynamicShape.SizeWidth, CultureInfo.InvariantCulture)
                    : Convert.ToDouble(dynamicShape.SizeHeight, CultureInfo.InvariantCulture);
            }
            catch
            {
                return 0;
            }
        }

        private static void SetFontSize(object shape, double fontSize)
        {
            if (fontSize <= 0)
            {
                return;
            }

            object? text = null;
            object? story = null;
            object? fontProperties = null;
            try
            {
                dynamic dynamicShape = shape;
                text = SafeGet(() => dynamicShape.Text);
                if (text == null)
                {
                    return;
                }

                TrySetNumber(text, "Size", fontSize);
                fontProperties = SafeGet(() => ((dynamic)text).FontProperties);
                TrySetNumber(fontProperties, "Size", fontSize);
                story = SafeGet(() => ((dynamic)text).Story);
                TrySetNumber(story, "Size", fontSize);
                TrySetNumber(story, "FontSize", fontSize);
            }
            catch
            {
            }
            finally
            {
                Release(story);
                Release(fontProperties);
                Release(text);
            }
        }

        private static void TrySetNumber(object? target, string name, double value)
        {
            if (target == null)
            {
                return;
            }

            try
            {
                var property = target.GetType().GetProperty(name);
                if (property != null && property.CanWrite)
                {
                    property.SetValue(target, Convert.ChangeType(value, property.PropertyType, CultureInfo.InvariantCulture), null);
                    return;
                }
            }
            catch
            {
            }

            try
            {
                dynamic dynamicTarget = target;
                if (string.Equals(name, "FontSize", StringComparison.Ordinal))
                {
                    dynamicTarget.FontSize = value;
                }
                else
                {
                    dynamicTarget.Size = value;
                }
            }
            catch
            {
            }
        }

        private static object? SafeGet(Func<object?> getter)
        {
            try
            {
                return getter();
            }
            catch
            {
                return null;
            }
        }

        private static void Release(object? value)
        {
            if (value != null && System.Runtime.InteropServices.Marshal.IsComObject(value))
            {
                try
                {
                    System.Runtime.InteropServices.Marshal.ReleaseComObject(value);
                }
                catch
                {
                }
            }
        }
    }
}
