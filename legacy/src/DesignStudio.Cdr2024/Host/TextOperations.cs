using System;
using System.Collections.Generic;
using System.Drawing.Text;
using System.Globalization;
using System.Linq;
using Corel.Interop.VGCore;
using DesignStudio.Cdr2024.Bridge;

namespace DesignStudio.Cdr2024.Host
{
    internal static class TextOperations
    {
        private const double GeometryTolerance = 0.001;

        internal static TextListResult ListTexts(
            Document document,
            bool pageScope,
            bool includeGeometry,
            bool includeTextPreview,
            int maxItems)
        {
            var page = document.ActivePage;
            var pageIndex = page == null ? 0 : page.Index;
            var collection = TextCollector.Collect(
                document,
                pageScope,
                true,
                maxItems,
                false);

            try
            {
                var items = new List<TextItemSnapshot>();
                foreach (var candidate in collection.Items)
                {
                    var item = new TextItemSnapshot
                    {
                        StaticId = SafeStaticId(candidate.Shape),
                        PageIndex = pageIndex,
                        Name = SafeName(candidate.Shape),
                        Kind = candidate.Kind ?? "unknown",
                        Locked = SafeLocked(candidate.Shape),
                        Rotation = SafeRotation(candidate.Shape),
                        SkipReason = candidate.SkipReason
                    };

                    if (candidate.IsText && candidate.Story != null)
                    {
                        item.FontFamily = ReadFont(candidate.Story);
                        item.FontStyle = TextCollector.FontStyleName(candidate.Story);
                        item.FontSize = ReadFontSize(candidate.Story);
                        item.CharCount = SafeLength(candidate.Story);
                        item.TextPreview = includeTextPreview
                            ? TextCollector.Preview(candidate.Story, 200)
                            : null;
                        item.Fill = TextCollector.ReadFill(candidate.Story);
                        item.Bounds = includeGeometry
                            ? TextBounds.FromShape(candidate.Shape)
                            : null;
                    }
                    else
                    {
                        item.CharCount = 0;
                        item.Fill = new TextFillInfo { Kind = "none", Hex = null };
                        item.Bounds = includeGeometry
                            ? TextBounds.FromShape(candidate.Shape)
                            : null;
                    }

                    items.Add(item);
                }

                return new TextListResult
                {
                    Scope = pageScope ? "page" : "selection",
                    DocumentUnit = document.Unit.ToString(),
                    PageIndex = pageIndex,
                    Total = collection.Total,
                    Returned = items.Count,
                    Truncated = collection.Truncated,
                    Items = items
                };
            }
            finally
            {
                collection.Dispose();
                TextCollector.ReleaseComObject(page);
            }
        }

        internal static FontListResult ListFonts(
            IVGApplication application,
            string query,
            int limit,
            bool includeStyles)
        {
            var result = new FontListResult
            {
                Items = new List<FontInfo>()
            };

            try
            {
                var normalizedQuery = query == null ? null : query.Trim();
                var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                var families = new List<string>();
                using (var installed = new InstalledFontCollection())
                {
                    foreach (var family in installed.Families)
                    {
                        var name = family == null ? null : family.Name;
                        if (string.IsNullOrWhiteSpace(name))
                        {
                            continue;
                        }
                        name = name.Trim();
                        if (!string.IsNullOrEmpty(normalizedQuery) &&
                            name.IndexOf(normalizedQuery, StringComparison.OrdinalIgnoreCase) < 0)
                        {
                            continue;
                        }
                        if (seen.Add(name))
                        {
                            families.Add(name);
                        }
                    }
                }

                families.Sort(StringComparer.OrdinalIgnoreCase);
                result.Total = families.Count;

                foreach (var family in families.Take(limit))
                {
                    result.Items.Add(new FontInfo
                    {
                        Family = family,
                        Style = includeStyles ? "Regular" : null,
                        FullName = family,
                        PostScriptName = null,
                        IsInstalled = true
                    });
                }

                result.Returned = result.Items.Count;
                result.Truncated = result.Total > result.Returned;
                return result;
            }
            catch (HostException)
            {
                throw;
            }
            catch (Exception exception)
            {
                throw new HostException("FONT_ENUM_FAILED", "读取系统字体列表失败：" + exception.Message, exception);
            }
        }

        internal static TextMutationResult ReplaceFont(
            IVGApplication application,
            Document document,
            bool pageScope,
            string sourceFont,
            string targetFont,
            string targetStyle,
            bool includeArtistic,
            bool includeParagraph,
            bool expandGroups,
            int maxItems)
        {
            var style = ParseStyle(targetStyle);
            if (!IsFontInstalled(targetFont))
            {
                throw new HostException("FONT_NOT_FOUND", "目标字体不存在：" + targetFont);
            }

            var collection = TextCollector.Collect(
                document,
                pageScope,
                expandGroups,
                maxItems,
                true);
            try
            {
                EnsureHasText(collection);
                var result = NewResult();
                result.Total = collection.Total;

                foreach (var candidate in collection.Items)
                {
                    if (!candidate.IsText || candidate.Story == null)
                    {
                        AddSkipped(result, candidate, "not_text");
                        continue;
                    }
                    if (!IsKindAllowed(candidate.Kind, includeArtistic, includeParagraph))
                    {
                        AddSkipped(result, candidate, "kind_excluded");
                        continue;
                    }
                    if (SafeLocked(candidate.Shape))
                    {
                        AddSkipped(result, candidate, "locked");
                        continue;
                    }
                    if (SafeLength(candidate.Story) == 0)
                    {
                        AddSkipped(result, candidate, "empty_text");
                        continue;
                    }

                    var fromFont = ReadFont(candidate.Story);
                    if (!string.IsNullOrEmpty(sourceFont) &&
                        !string.Equals(fromFont, sourceFont, StringComparison.OrdinalIgnoreCase))
                    {
                        AddSkipped(result, candidate, "source_font_mismatch", fromFont);
                        continue;
                    }

                    try
                    {
                        candidate.Story.Font = targetFont;
                        if (style != null)
                        {
                            candidate.Story.Bold = style.Bold;
                            candidate.Story.Italic = style.Italic;
                        }

                        var toFont = ReadFont(candidate.Story);
                        AddChanged(result, candidate, fromFont, toFont);
                    }
                    catch (Exception exception)
                    {
                        AddFailed(result, candidate, "font_apply_failed", fromFont, exception.Message);
                    }
                }

                return result;
            }
            finally
            {
                collection.Dispose();
            }
        }

        internal static TextMutationResult FitTextSize(
            IVGApplication application,
            Document document,
            bool pageScope,
            int? containerShapeId,
            double? width,
            double? height,
            TextPadding padding,
            double minFontSize,
            double maxFontSize,
            bool includeArtistic,
            bool includeParagraph,
            bool expandGroups,
            int maxItems)
        {
            ValidateFitArguments(containerShapeId, width, height, padding, minFontSize, maxFontSize);
            var box = ResolveContainerBox(document, containerShapeId, width, height);
            var availableWidth = box == null
                ? width.Value - padding.Left - padding.Right
                : box.Width - padding.Left - padding.Right;
            var availableHeight = box == null
                ? height.Value - padding.Top - padding.Bottom
                : box.Height - padding.Top - padding.Bottom;

            var collection = TextCollector.Collect(
                document,
                pageScope,
                expandGroups,
                maxItems,
                true);
            try
            {
                EnsureHasText(collection);
                var result = NewResult();
                result.Total = collection.Total;

                foreach (var candidate in collection.Items)
                {
                    if (!candidate.IsText || candidate.Story == null)
                    {
                        AddSkipped(result, candidate, "not_text");
                        continue;
                    }
                    if (!IsKindAllowed(candidate.Kind, includeArtistic, includeParagraph))
                    {
                        AddSkipped(result, candidate, "kind_excluded");
                        continue;
                    }
                    if (SafeLocked(candidate.Shape))
                    {
                        AddSkipped(result, candidate, "locked");
                        continue;
                    }
                    if (SafeLength(candidate.Story) == 0)
                    {
                        AddSkipped(result, candidate, "empty_text");
                        continue;
                    }

                    var beforeSize = ReadFontSize(candidate.Story);
                    var beforeBounds = TextBounds.FromShape(candidate.Shape);
                    var originalSize = candidate.Story.Size;
                    try
                    {
                        if (MeasureFits(
                            candidate.Shape,
                            candidate.Story,
                            box,
                            padding,
                            availableWidth,
                            availableHeight,
                            originalSize))
                        {
                            AddFitResult(
                                result,
                                candidate,
                                "skipped",
                                "already_fits",
                                beforeSize,
                                beforeSize,
                                beforeBounds,
                                beforeBounds,
                                true);
                            continue;
                        }

                        var best = FindBestSize(
                            candidate.Shape,
                            candidate.Story,
                            box,
                            padding,
                            availableWidth,
                            availableHeight,
                            minFontSize,
                            maxFontSize);

                        if (best < 0)
                        {
                            candidate.Story.Size = originalSize;
                            AddFitResult(
                                result,
                                candidate,
                                "failed",
                                "out_of_bounds",
                                beforeSize,
                                ReadFontSize(candidate.Story),
                                beforeBounds,
                                TextBounds.FromShape(candidate.Shape),
                                false);
                            continue;
                        }

                        candidate.Story.Size = (float)best;
                        AddFitResult(
                            result,
                            candidate,
                            "changed",
                            null,
                            beforeSize,
                            ReadFontSize(candidate.Story),
                            beforeBounds,
                            TextBounds.FromShape(candidate.Shape),
                            true);
                    }
                    catch (Exception exception)
                    {
                        try
                        {
                            candidate.Story.Size = originalSize;
                        }
                        catch (Exception)
                        {
                            // Best-effort restore; the command group still lets
                            // the user undo the whole operation.
                        }
                        AddFailed(result, candidate, "fit_apply_failed", exception.Message);
                    }
                }

                return result;
            }
            finally
            {
                collection.Dispose();
            }
        }

        internal static TextMutationResult SetTextFill(
            IVGApplication application,
            Document document,
            bool pageScope,
            RgbColor color,
            bool includeArtistic,
            bool includeParagraph,
            bool expandGroups,
            int maxItems)
        {
            var createdColor = application.CreateRGBColor(color.Red, color.Green, color.Blue);
            var collection = TextCollector.Collect(
                document,
                pageScope,
                expandGroups,
                maxItems,
                true);
            try
            {
                EnsureHasText(collection);
                var result = NewResult();
                result.Total = collection.Total;

                foreach (var candidate in collection.Items)
                {
                    if (!candidate.IsText || candidate.Story == null)
                    {
                        AddSkipped(result, candidate, "not_text");
                        continue;
                    }
                    if (!IsKindAllowed(candidate.Kind, includeArtistic, includeParagraph))
                    {
                        AddSkipped(result, candidate, "kind_excluded");
                        continue;
                    }
                    if (SafeLocked(candidate.Shape))
                    {
                        AddSkipped(result, candidate, "locked");
                        continue;
                    }

                    Fill fill = null;
                    Color applied = null;
                    try
                    {
                        fill = candidate.Story.Fill;
                        if (fill == null)
                        {
                            AddSkipped(result, candidate, "complex_fill");
                            continue;
                        }
                        if (fill.Type != cdrFillType.cdrUniformFill &&
                            fill.Type != cdrFillType.cdrNoFill)
                        {
                            AddSkipped(result, candidate, "complex_fill");
                            continue;
                        }

                        fill.ApplyUniformFill(createdColor);
                        applied = fill.UniformColor;
                        var actual = TextCollector.ReadColorHex(applied);
                        if (actual != null &&
                            !string.Equals(actual, color.ToHex(), StringComparison.OrdinalIgnoreCase))
                        {
                            result.ColorShift = true;
                        }
                        AddChanged(result, candidate, null, null);
                    }
                    catch (Exception exception)
                    {
                        AddFailed(result, candidate, "fill_apply_failed", exception.Message);
                    }
                    finally
                    {
                        TextCollector.ReleaseComObject(applied);
                        TextCollector.ReleaseComObject(fill);
                    }
                }

                return result;
            }
            finally
            {
                TextCollector.ReleaseComObject(createdColor);
                collection.Dispose();
            }
        }

        private static void ValidateFitArguments(
            int? containerShapeId,
            double? width,
            double? height,
            TextPadding padding,
            double minFontSize,
            double maxFontSize)
        {
            if (!containerShapeId.HasValue && (!width.HasValue || !height.HasValue))
            {
                throw new HostException(
                    "INVALID_ARGUMENT",
                    "fitSize 需要 containerShapeId，或同时提供 width/height。");
            }
            if (containerShapeId.HasValue && containerShapeId.Value <= 0)
            {
                throw new HostException("INVALID_ARGUMENT", "containerShapeId 必须是正整数。");
            }
            if (width.HasValue) ValidatePositive(width.Value, "width");
            if (height.HasValue) ValidatePositive(height.Value, "height");
            if (padding == null || padding.Left < 0 || padding.Right < 0 ||
                padding.Top < 0 || padding.Bottom < 0)
            {
                throw new HostException("INVALID_ARGUMENT", "padding 不能为负数。");
            }
            if (!(minFontSize > 0) || !(maxFontSize > minFontSize) ||
                double.IsNaN(minFontSize) || double.IsInfinity(minFontSize) ||
                double.IsNaN(maxFontSize) || double.IsInfinity(maxFontSize))
            {
                throw new HostException("INVALID_ARGUMENT", "minFontSize/maxFontSize 不合法。");
            }
        }

        private static void ValidatePositive(double value, string name)
        {
            if (double.IsNaN(value) || double.IsInfinity(value) || value <= 0 || value > 1000000)
            {
                throw new HostException("INVALID_ARGUMENT", name + " 必须是正数且不超过 1000000。");
            }
        }

        private sealed class FitBox
        {
            internal double X;
            internal double Y;
            internal double Width;
            internal double Height;
        }

        private static FitBox ResolveContainerBox(
            Document document,
            int? containerShapeId,
            double? width,
            double? height)
        {
            if (!containerShapeId.HasValue)
            {
                return null;
            }

            var page = document.ActivePage;
            Shapes shapes = null;
            Shape container = null;
            try
            {
                shapes = page.Shapes;
                container = FindShapeById(shapes, containerShapeId.Value, 0);
                if (container == null)
                {
                    throw new HostException(
                        "CONTAINER_NOT_FOUND",
                        "找不到 containerShapeId=" + containerShapeId.Value + "。");
                }

                return new FitBox
                {
                    X = container.PositionX,
                    Y = container.PositionY,
                    Width = container.SizeWidth,
                    Height = container.SizeHeight
                };
            }
            finally
            {
                TextCollector.ReleaseComObject(container);
                TextCollector.ReleaseComObject(shapes);
                TextCollector.ReleaseComObject(page);
            }
        }

        private static Shape FindShapeById(Shapes shapes, int staticId, int depth)
        {
            if (shapes == null || depth > 3)
            {
                return null;
            }

            for (var index = 1; index <= shapes.Count; index++)
            {
                var shape = shapes[index];
                try
                {
                    if (shape.StaticID == staticId)
                    {
                        var found = shape;
                        shape = null;
                        return found;
                    }

                    if (shape.Type == cdrShapeType.cdrGroupShape)
                    {
                        var children = shape.Shapes;
                        try
                        {
                            var found = FindShapeById(children, staticId, depth + 1);
                            if (found != null)
                            {
                                return found;
                            }
                        }
                        finally
                        {
                            TextCollector.ReleaseComObject(children);
                        }
                    }
                }
                finally
                {
                    TextCollector.ReleaseComObject(shape);
                }
            }

            return null;
        }

        private static bool MeasureFits(
            Shape shape,
            TextRange story,
            FitBox box,
            TextPadding padding,
            double availableWidth,
            double availableHeight,
            float size)
        {
            story.Size = size;
            if (shape.SizeWidth > availableWidth + GeometryTolerance ||
                shape.SizeHeight > availableHeight + GeometryTolerance)
            {
                return false;
            }

            if (box == null)
            {
                return true;
            }

            return shape.LeftX >= box.X + padding.Left - GeometryTolerance &&
                   shape.TopY >= box.Y + padding.Top - GeometryTolerance &&
                   shape.RightX <= box.X + box.Width - padding.Right + GeometryTolerance &&
                   shape.BottomY <= box.Y + box.Height - padding.Bottom + GeometryTolerance;
        }

        private static double FindBestSize(
            Shape shape,
            TextRange story,
            FitBox box,
            TextPadding padding,
            double availableWidth,
            double availableHeight,
            double minFontSize,
            double maxFontSize)
        {
            var low = minFontSize;
            var high = maxFontSize;
            var best = -1.0;

            if (!MeasureFits(
                shape,
                story,
                box,
                padding,
                availableWidth,
                availableHeight,
                (float)minFontSize))
            {
                return -1.0;
            }

            best = minFontSize;
            if (MeasureFits(
                shape,
                story,
                box,
                padding,
                availableWidth,
                availableHeight,
                (float)maxFontSize))
            {
                return maxFontSize;
            }

            for (var iteration = 0; iteration < 8; iteration++)
            {
                var mid = (low + high) / 2.0;
                if (MeasureFits(
                    shape,
                    story,
                    box,
                    padding,
                    availableWidth,
                    availableHeight,
                    (float)mid))
                {
                    best = mid;
                    low = mid;
                }
                else
                {
                    high = mid;
                }
            }

            return best;
        }

        private static FontStyleChoice ParseStyle(string targetStyle)
        {
            if (string.IsNullOrWhiteSpace(targetStyle))
            {
                return null;
            }

            var normalized = targetStyle.Trim()
                .Replace(" ", string.Empty)
                .Replace("-", string.Empty)
                .ToLowerInvariant();
            switch (normalized)
            {
                case "regular":
                case "normal":
                case "常规":
                case "正常":
                    return new FontStyleChoice(false, false);
                case "bold":
                case "粗体":
                case "加粗":
                    return new FontStyleChoice(true, false);
                case "italic":
                case "斜体":
                    return new FontStyleChoice(false, true);
                case "bolditalic":
                case "粗斜体":
                case "粗体斜体":
                    return new FontStyleChoice(true, true);
                default:
                    throw new HostException(
                        "INVALID_ARGUMENT",
                        "targetStyle 仅支持 Regular / Bold / Italic / BoldItalic。");
            }
        }

        private sealed class FontStyleChoice
        {
            internal FontStyleChoice(bool bold, bool italic)
            {
                Bold = bold;
                Italic = italic;
            }

            internal bool Bold { get; private set; }
            internal bool Italic { get; private set; }
        }

        private static bool IsFontInstalled(string family)
        {
            if (string.IsNullOrWhiteSpace(family))
            {
                return false;
            }
            try
            {
                using (var installed = new InstalledFontCollection())
                {
                    foreach (var candidate in installed.Families)
                    {
                        if (candidate != null &&
                            string.Equals(candidate.Name, family.Trim(), StringComparison.OrdinalIgnoreCase))
                        {
                            return true;
                        }
                    }
                }
                return false;
            }
            catch (Exception)
            {
                return false;
            }
        }

        private static void EnsureHasText(TextCollectionResult collection)
        {
            if (collection.Total == 0 || collection.Items.Count == 0)
            {
                throw new HostException("TEXT_NOT_FOUND", "指定范围内没有可处理文本。");
            }
        }

        private static bool IsKindAllowed(string kind, bool includeArtistic, bool includeParagraph)
        {
            if (string.Equals(kind, "artistic", StringComparison.OrdinalIgnoreCase))
            {
                return includeArtistic;
            }
            if (string.Equals(kind, "paragraph", StringComparison.OrdinalIgnoreCase))
            {
                return includeParagraph;
            }
            return true;
        }

        private static TextMutationResult NewResult()
        {
            return new TextMutationResult
            {
                OperationId = "text-" + Guid.NewGuid().ToString("N"),
                Items = new List<TextMutationItem>()
            };
        }

        private static void AddChanged(
            TextMutationResult result,
            TextCandidate candidate,
            string fromFont,
            string toFont)
        {
            result.Changed++;
            result.Items.Add(new TextMutationItem
            {
                StaticId = SafeStaticId(candidate.Shape),
                Status = "changed",
                Reason = null,
                FromFont = fromFont,
                ToFont = toFont
            });
        }

        private static void AddSkipped(
            TextMutationResult result,
            TextCandidate candidate,
            string reason)
        {
            AddSkipped(result, candidate, reason, null);
        }

        private static void AddSkipped(
            TextMutationResult result,
            TextCandidate candidate,
            string reason,
            string fromFont)
        {
            result.Skipped++;
            result.Items.Add(new TextMutationItem
            {
                StaticId = SafeStaticId(candidate.Shape),
                Status = "skipped",
                Reason = reason,
                FromFont = fromFont
            });
        }

        private static void AddFailed(
            TextMutationResult result,
            TextCandidate candidate,
            string reason,
            string detail)
        {
            AddFailed(result, candidate, reason, null, detail);
        }

        private static void AddFailed(
            TextMutationResult result,
            TextCandidate candidate,
            string reason,
            string fromFont,
            string detail)
        {
            result.Failed++;
            result.Items.Add(new TextMutationItem
            {
                StaticId = SafeStaticId(candidate.Shape),
                Status = "failed",
                Reason = reason + (string.IsNullOrEmpty(detail) ? string.Empty : "：" + detail),
                FromFont = fromFont
            });
        }

        private static void AddFitResult(
            TextMutationResult result,
            TextCandidate candidate,
            string status,
            string reason,
            double? beforeSize,
            double? afterSize,
            TextBounds beforeBounds,
            TextBounds afterBounds,
            bool fits)
        {
            if (string.Equals(status, "changed", StringComparison.Ordinal))
            {
                result.Changed++;
            }
            else if (string.Equals(status, "failed", StringComparison.Ordinal))
            {
                result.Failed++;
            }
            else
            {
                result.Skipped++;
            }

            result.Items.Add(new TextMutationItem
            {
                StaticId = SafeStaticId(candidate.Shape),
                Status = status,
                Reason = reason,
                BeforeFontSize = beforeSize,
                AfterFontSize = afterSize,
                BeforeBounds = beforeBounds,
                AfterBounds = afterBounds,
                Fits = fits
            });
        }

        private static string ReadFont(TextRange story)
        {
            try
            {
                var font = story.Font;
                return string.IsNullOrWhiteSpace(font) ? null : font.Trim();
            }
            catch (Exception)
            {
                return null;
            }
        }

        private static double? ReadFontSize(TextRange story)
        {
            try
            {
                var size = story.Size;
                return size <= 0 ? (double?)null : size;
            }
            catch (Exception)
            {
                return null;
            }
        }

        private static int SafeLength(TextRange story)
        {
            try
            {
                return story.Length;
            }
            catch (Exception)
            {
                return 0;
            }
        }

        private static int SafeStaticId(Shape shape)
        {
            try
            {
                return shape == null ? 0 : shape.StaticID;
            }
            catch (Exception)
            {
                return 0;
            }
        }

        private static string SafeName(Shape shape)
        {
            try
            {
                return shape == null ? null : shape.Name;
            }
            catch (Exception)
            {
                return null;
            }
        }

        private static bool SafeLocked(Shape shape)
        {
            try
            {
                return shape != null && shape.Locked;
            }
            catch (Exception)
            {
                return false;
            }
        }

        private static double SafeRotation(Shape shape)
        {
            try
            {
                return shape == null ? 0 : shape.RotationAngle;
            }
            catch (Exception)
            {
                return 0;
            }
        }
    }
}
