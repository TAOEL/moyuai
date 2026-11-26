using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace Moyu.Cdr.Host.Environment
{
    /// <summary>
    /// 竖排与备注模板的纯逻辑部分，便于单元测试，不触碰 COM。
    /// </summary>
    internal static class BannerLayoutRules
    {
        /// <summary>
        /// 真竖排：逐字竖列。标点跟随上一字，常见右标点下沉保留在下方。
        /// </summary>
        public static IReadOnlyList<string> BuildVerticalColumns(IReadOnlyList<string> lines)
        {
            if (lines == null || lines.Count == 0)
            {
                return Array.Empty<string>();
            }

            var columns = new List<string>();
            foreach (var line in lines)
            {
                var text = (line ?? string.Empty).Trim();
                if (text.Length == 0)
                {
                    continue;
                }

                var builder = new StringBuilder();
                foreach (var ch in text)
                {
                    if (char.IsWhiteSpace(ch))
                    {
                        continue;
                    }

                    builder.Append(ch);
                }

                if (builder.Length > 0)
                {
                    columns.Add(builder.ToString());
                }
            }

            return columns;
        }

        /// <summary>
        /// 备注模板插值：支持 [长] [宽] [数量] [内容] [方向] [序号] [落款]。
        /// 长度按米输出（保留两位小数），宽按毫米输出。
        /// </summary>
        public static string RenderNoteTemplate(
            string template,
            double lengthMm,
            double widthMm,
            int quantity,
            string content,
            string direction,
            int copyIndex,
            string signature)
        {
            var text = string.IsNullOrWhiteSpace(template) ? "[长]x[宽]mm  [方向]  #[序号]" : template;
            var directionText = string.Equals(direction, "vertical", StringComparison.OrdinalIgnoreCase) ? "竖" : "横";
            return text
                .Replace("[长]", (lengthMm / 1000.0).ToString("0.##", CultureInfo.InvariantCulture))
                .Replace("[宽]", widthMm.ToString("0.##", CultureInfo.InvariantCulture))
                .Replace("[数量]", quantity.ToString(CultureInfo.InvariantCulture))
                .Replace("[内容]", content ?? string.Empty)
                .Replace("[方向]", directionText)
                .Replace("[序号]", copyIndex.ToString(CultureInfo.InvariantCulture))
                .Replace("[落款]", signature ?? string.Empty);
        }

        /// <summary>
        /// 解析备注位置为页面归一化坐标（0-1），返回 X/Y 与水平对齐方式。
        /// </summary>
        public static (double X, double Y, bool AlignRight, bool AlignBottom) ResolveNoteAnchor(string? position)
        {
            var text = (position ?? string.Empty).Trim();
            if (string.Equals(text, "topRight", StringComparison.OrdinalIgnoreCase))
            {
                return (0.98, 0.98, true, false);
            }

            if (string.Equals(text, "bottomLeft", StringComparison.OrdinalIgnoreCase))
            {
                return (0.02, 0.02, false, true);
            }

            if (string.Equals(text, "bottomRight", StringComparison.OrdinalIgnoreCase))
            {
                return (0.98, 0.02, true, true);
            }

            if (string.Equals(text, "center", StringComparison.OrdinalIgnoreCase))
            {
                return (0.5, 0.5, false, false);
            }

            if (string.Equals(text, "top", StringComparison.OrdinalIgnoreCase))
            {
                return (0.5, 0.98, false, false);
            }

            if (string.Equals(text, "bottom", StringComparison.OrdinalIgnoreCase))
            {
                return (0.5, 0.02, false, true);
            }

            return (0.02, 0.98, false, false);
        }

        /// <summary>
        /// 按边距与内容计算可用文字区域（毫米）。
        /// </summary>
        public static (double X, double Y, double Width, double Height) ResolveTextArea(
            double pageWidth,
            double pageHeight,
            double marginHorizontal,
            double marginVertical)
        {
            var marginX = Math.Max(0, marginHorizontal);
            var marginY = Math.Max(0, marginVertical);
            var width = Math.Max(1, pageWidth - marginX * 2);
            var height = Math.Max(1, pageHeight - marginY * 2);
            return (marginX, marginY, width, height);
        }

        /// <summary>
        /// 自动字距：内容越短，字距系数越大，让短内容铺满可用宽度；长内容不额外加字距。
        /// 返回值范围 1.0-1.6。
        /// </summary>
        public static double ResolveAutoTracking(int characterCount, double availableWidthMm, double textHeightMm)
        {
            if (characterCount <= 0 || availableWidthMm <= 0 || textHeightMm <= 0)
            {
                return 1;
            }

            var estimatedNaturalWidth = characterCount * textHeightMm;
            if (estimatedNaturalWidth >= availableWidthMm)
            {
                return 1;
            }

            var ratio = availableWidthMm / estimatedNaturalWidth;
            return Math.Min(1.6, Math.Max(1, ratio));
        }
    }
}
