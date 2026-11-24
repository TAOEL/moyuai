using System;
using System.Collections.Generic;
using System.Globalization;
using System.Runtime.InteropServices;
using Corel.Interop.VGCore;

namespace DesignStudio.Cdr2024.Host
{
    internal sealed class TextCandidate : IDisposable
    {
        internal Shape Shape { get; set; }
        internal Text Text { get; set; }
        internal TextRange Story { get; set; }
        internal bool IsText { get; set; }
        internal string Kind { get; set; }
        internal string SkipReason { get; set; }

        public void Dispose()
        {
            TextCollector.ReleaseComObject(Story);
            TextCollector.ReleaseComObject(Text);
            TextCollector.ReleaseComObject(Shape);
        }
    }

    internal sealed class TextCollectionResult : IDisposable
    {
        internal List<TextCandidate> Items { get; set; }
        internal int Total { get; set; }
        internal bool Truncated { get; set; }

        public void Dispose()
        {
            if (Items == null)
            {
                return;
            }
            foreach (var item in Items)
            {
                item.Dispose();
            }
            Items.Clear();
        }
    }

    internal static class TextCollector
    {
        internal static TextCollectionResult Collect(
            Document document,
            bool pageScope,
            bool expandGroups,
            int maxItems,
            bool throwOnOverflow)
        {
            if (document == null)
            {
                throw new HostException("NO_DOCUMENT", "当前没有活动 CDR 文档。");
            }

            var page = document.ActivePage;
            var result = new TextCollectionResult
            {
                Items = new List<TextCandidate>(),
                Total = 0,
                Truncated = false
            };

            try
            {
                if (pageScope)
                {
                    var shapes = page.Shapes;
                    try
                    {
                        VisitCollection(
                            shapes,
                            page.Index,
                            expandGroups,
                            0,
                            maxItems,
                            result,
                            throwOnOverflow);
                    }
                    finally
                    {
                        ReleaseComObject(shapes);
                    }
                }
                else
                {
                    var selection = document.SelectionRange;
                    try
                    {
                        if (selection == null || selection.Count == 0)
                        {
                            throw new HostException("NO_SELECTION", "请先在 CDR 中选中文本或文本组。");
                        }
                        VisitSelection(
                            selection,
                            page.Index,
                            expandGroups,
                            maxItems,
                            result,
                            throwOnOverflow);
                    }
                    finally
                    {
                        ReleaseComObject(selection);
                    }
                }

                if (throwOnOverflow && result.Total > maxItems)
                {
                    throw new HostException(
                        "LIMIT_EXCEEDED",
                        "候选对象 " + result.Total + " 个，超过上限 " + maxItems +
                        "；请缩小选区或分批处理。");
                }

                result.Truncated = result.Total > result.Items.Count;
                return result;
            }
            catch
            {
                result.Dispose();
                throw;
            }
            finally
            {
                ReleaseComObject(page);
            }
        }

        private static void VisitSelection(
            ShapeRange selection,
            int pageIndex,
            bool expandGroups,
            int maxItems,
            TextCollectionResult result,
            bool throwOnOverflow)
        {
            for (var index = 1; index <= selection.Count; index++)
            {
                var shape = selection[index];
                VisitShape(
                    shape,
                    pageIndex,
                    expandGroups,
                    0,
                    maxItems,
                    result,
                    throwOnOverflow);
            }
        }

        private static void VisitCollection(
            Shapes shapes,
            int pageIndex,
            bool expandGroups,
            int depth,
            int maxItems,
            TextCollectionResult result,
            bool throwOnOverflow)
        {
            if (shapes == null)
            {
                return;
            }

            for (var index = 1; index <= shapes.Count; index++)
            {
                var shape = shapes[index];
                VisitShape(
                    shape,
                    pageIndex,
                    expandGroups,
                    depth,
                    maxItems,
                    result,
                    throwOnOverflow);
            }
        }

        private static void VisitShape(
            Shape shape,
            int pageIndex,
            bool expandGroups,
            int depth,
            int maxItems,
            TextCollectionResult result,
            bool throwOnOverflow)
        {
            if (shape == null)
            {
                return;
            }

            try
            {
                if (shape.Type == cdrShapeType.cdrGroupShape)
                {
                    if (!expandGroups || depth >= 3)
                    {
                        return;
                    }

                    var children = shape.Shapes;
                    try
                    {
                        VisitCollection(
                            children,
                            pageIndex,
                            expandGroups,
                            depth + 1,
                            maxItems,
                            result,
                            throwOnOverflow);
                    }
                    finally
                    {
                        ReleaseComObject(children);
                    }
                    return;
                }

                if (shape.Type == cdrShapeType.cdrTextShape)
                {
                    AddTextCandidate(shape, pageIndex, maxItems, result);
                    return;
                }

                if (shape.Type == cdrShapeType.cdrCurveShape)
                {
                    AddNonTextCandidate(
                        shape,
                        pageIndex,
                        "converted_to_curves",
                        maxItems,
                        result);
                    return;
                }
            }
            catch (Exception)
            {
                // A broken shape must not abort the whole collection. It is
                // released below and excluded from the text result.
            }
            finally
            {
                // Candidates take ownership of the shape. Every other path
                // releases it here.
                if (!IsCandidateOwned(shape, result))
                {
                    ReleaseComObject(shape);
                }
            }
        }

        private static bool IsCandidateOwned(Shape shape, TextCollectionResult result)
        {
            foreach (var item in result.Items)
            {
                if (item.Shape == shape)
                {
                    return true;
                }
            }
            return false;
        }

        private static void AddTextCandidate(
            Shape shape,
            int pageIndex,
            int maxItems,
            TextCollectionResult result)
        {
            result.Total++;
            if (result.Items.Count >= maxItems)
            {
                return;
            }

            var candidate = new TextCandidate
            {
                Shape = shape,
                IsText = true,
                Kind = "unknown"
            };

            try
            {
                candidate.Text = shape.Text;
                if (candidate.Text == null)
                {
                    candidate.IsText = false;
                    candidate.SkipReason = "text_read_failed";
                    result.Items.Add(candidate);
                    return;
                }

                candidate.Kind = KindName(candidate.Text);
                candidate.Story = candidate.Text.Story;
                if (candidate.Story == null)
                {
                    candidate.IsText = false;
                    candidate.SkipReason = "text_read_failed";
                    result.Items.Add(candidate);
                    return;
                }

                if (candidate.Story.Length == 0)
                {
                    candidate.SkipReason = "empty_text";
                }
                result.Items.Add(candidate);
            }
            catch (Exception)
            {
                candidate.IsText = false;
                candidate.SkipReason = "text_read_failed";
                result.Items.Add(candidate);
            }
        }

        private static void AddNonTextCandidate(
            Shape shape,
            int pageIndex,
            string reason,
            int maxItems,
            TextCollectionResult result)
        {
            result.Total++;
            if (result.Items.Count >= maxItems)
            {
                return;
            }

            result.Items.Add(new TextCandidate
            {
                Shape = shape,
                IsText = false,
                Kind = "unknown",
                SkipReason = reason
            });
        }

        internal static string KindName(Text text)
        {
            try
            {
                switch (text.Type)
                {
                    case cdrTextType.cdrArtisticText:
                    case cdrTextType.cdrArtisticFittedText:
                        return "artistic";
                    case cdrTextType.cdrParagraphText:
                    case cdrTextType.cdrParagraphFittedText:
                        return "paragraph";
                    default:
                        return text.IsArtisticText ? "artistic" : "paragraph";
                }
            }
            catch (Exception)
            {
                return "unknown";
            }
        }

        internal static string FontStyleName(TextRange story)
        {
            try
            {
                var bold = story.Bold;
                var italic = story.Italic;
                if (bold && italic) return "BoldItalic";
                if (bold) return "Bold";
                if (italic) return "Italic";
                return "Regular";
            }
            catch (Exception)
            {
                try
                {
                    return story.Style.ToString().Replace("cdr", string.Empty)
                        .Replace("FontStyle", string.Empty);
                }
                catch (Exception)
                {
                    return null;
                }
            }
        }

        internal static TextFillInfo ReadFill(TextRange story)
        {
            Fill fill = null;
            Color color = null;
            try
            {
                fill = story.Fill;
                if (fill == null || fill.Type == cdrFillType.cdrNoFill)
                {
                    return new TextFillInfo { Kind = "none", Hex = null };
                }
                if (fill.Type != cdrFillType.cdrUniformFill)
                {
                    return new TextFillInfo { Kind = "complex", Hex = null };
                }

                color = fill.UniformColor;
                return new TextFillInfo
                {
                    Kind = "uniform",
                    Hex = ReadColorHex(color)
                };
            }
            catch (Exception)
            {
                return new TextFillInfo { Kind = "unknown", Hex = null };
            }
            finally
            {
                ReleaseComObject(color);
                ReleaseComObject(fill);
            }
        }

        internal static string ReadColorHex(Color color)
        {
            if (color == null)
            {
                return null;
            }
            try
            {
                var hex = color.HexValue;
                if (!string.IsNullOrWhiteSpace(hex) && hex.Length == 7 && hex[0] == '#')
                {
                    return hex.ToUpperInvariant();
                }
            }
            catch (Exception)
            {
                // Fall back to RGB members below.
            }

            try
            {
                return string.Format(
                    CultureInfo.InvariantCulture,
                    "#{0:X2}{1:X2}{2:X2}",
                    color.RGBRed,
                    color.RGBGreen,
                    color.RGBBlue);
            }
            catch (Exception)
            {
                return null;
            }
        }

        internal static string Preview(TextRange story, int maxLength)
        {
            try
            {
                var text = story.Text;
                if (text == null)
                {
                    return null;
                }
                text = text.Replace("\r", " ").Replace("\n", " ");
                if (text.Length > maxLength)
                {
                    text = text.Substring(0, maxLength) + "…";
                }
                return text;
            }
            catch (Exception)
            {
                return null;
            }
        }

        internal static void ReleaseComObject(object value)
        {
            if (value == null)
            {
                return;
            }
            try
            {
                if (Marshal.IsComObject(value))
                {
                    Marshal.ReleaseComObject(value);
                }
            }
            catch (Exception exception)
            {
                Logging.PocLog.Error("host.comRelease", "ReleaseComObject failed.", exception);
            }
        }
    }
}
