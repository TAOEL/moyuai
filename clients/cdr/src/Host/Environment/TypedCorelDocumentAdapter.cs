using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Threading;
using Moyu.Cdr.Core.Host;
using Moyu.Cdr.Core.Selection;
using Moyu.Cdr.Core.Tools.ConvertText;
using Moyu.Cdr.Infrastructure.COM;
using Moyu.Cdr.Infrastructure.Logging;
using Moyu.Cdr.Shared;
using VGCore;

namespace Moyu.Cdr.Host.Environment
{
    public sealed class TypedCorelDocumentAdapter : ICorelDocumentAdapter
    {
        private readonly Application _application;
        private readonly IComDispatcher _comDispatcher;
        private readonly ILogger _logger;

        public TypedCorelDocumentAdapter(object corelApplication, IComDispatcher comDispatcher, ILogger logger)
        {
            _application = (Application)corelApplication;
            _comDispatcher = comDispatcher;
            _logger = logger;
        }

        public bool HasOpenDocument
        {
            get
            {
                Document? document = null;
                try
                {
                    document = _application.ActiveDocument;
                    return document != null;
                }
                catch
                {
                    return false;
                }
                finally
                {
                    ReleaseComObject(document);
                }
            }
        }

        public Task<SelectionSnapshot> CaptureSelectionSnapshotAsync(CancellationToken token)
        {
            return _comDispatcher.InvokeAsync(() =>
            {
                Document? document = null;
                ShapeRange? range = null;
                var shapes = new List<SelectionShapeSnapshot>();
                var documentName = string.Empty;

                try
                {
                    document = _application.ActiveDocument;
                    if (document == null)
                    {
                        return new SelectionSnapshot(string.Empty, shapes);
                    }

                    documentName = SafeString(() => document.Name);
                    range = _application.ActiveSelectionRange;
                    if (range == null)
                    {
                        return new SelectionSnapshot(documentName, shapes);
                    }

                    ForEachShape(range, token, shape =>
                    {
                        shapes.Add(new SelectionShapeSnapshot(
                            SafeInt(() => shape.StaticID),
                            SafeInt(() => shape.Type)));
                    });
                    return new SelectionSnapshot(documentName, shapes);
                }
                finally
                {
                    ReleaseComObject(range);
                    ReleaseComObject(document);
                }
            }, token);
        }

        public Task<IReadOnlyList<CorelShapeSnapshot>> GetShapeSnapshotsAsync(ToolRange range, SelectionSnapshot? selectionSnapshot, bool includeHidden, CancellationToken token)
        {
            return _comDispatcher.InvokeAsync<IReadOnlyList<CorelShapeSnapshot>>(() =>
            {
                ShapeRange? shapeRange = null;
                var shapes = new List<CorelShapeSnapshot>();

                try
                {
                    shapeRange = ResolveShapeRange(range, selectionSnapshot);
                    if (shapeRange == null)
                    {
                        return shapes;
                    }

                    ForEachShape(shapeRange, token, shape =>
                    {
                        var isHidden = SafeBool(() => !shape.Visible);
                        if (!includeHidden && isHidden)
                        {
                            return;
                        }

                        var classification = ClassifyConvertTarget(shape);
                        var shapeType = SafeInt(() => shape.Type);
                        shapes.Add(new CorelShapeSnapshot(
                            SafeInt(() => shape.StaticID),
                            SafeBool(() => shape.Locked),
                            isHidden,
                            classification.IsText,
                            classification.HasOutline,
                            classification.IsPresetShape,
                            shapeType,
                            HasPowerClipContainer(shape)));
                    });

                    return shapes;
                }
                finally
                {
                    ReleaseComObject(shapeRange);
                }
            }, token);
        }

        public Task<IReadOnlyList<CorelShapeSnapshot>> GetBatchLayoutShapeSnapshotsAsync(SelectionSnapshot selectionSnapshot, bool includeHidden, CancellationToken token)
        {
            return _comDispatcher.InvokeAsync<IReadOnlyList<CorelShapeSnapshot>>(() =>
            {
                ShapeRange? shapeRange = null;
                var shapes = new List<CorelShapeSnapshot>();

                try
                {
                    shapeRange = ResolveShapeRange(ToolRange.Selection, selectionSnapshot);
                    if (shapeRange == null)
                    {
                        return shapes;
                    }

                    ForEachBatchLayoutShape(shapeRange, token, shape =>
                    {
                        var isHidden = SafeBool(() => !shape.Visible);
                        if (!includeHidden && isHidden)
                        {
                            return;
                        }

                        var classification = ClassifyConvertTarget(shape);
                        var shapeType = SafeInt(() => shape.Type);
                        shapes.Add(new CorelShapeSnapshot(
                            SafeInt(() => shape.StaticID),
                            SafeBool(() => shape.Locked),
                            isHidden,
                            classification.IsText,
                            classification.HasOutline,
                            classification.IsPresetShape,
                            shapeType,
                            HasPowerClipContainer(shape)));
                    });

                    return shapes;
                }
                finally
                {
                    ReleaseComObject(shapeRange);
                }
            }, token);
        }

        public Task<bool> CanResolveSelectionSnapshotAsync(SelectionSnapshot selectionSnapshot, CancellationToken token)
        {
            return _comDispatcher.InvokeAsync(() =>
            {
                ShapeRange? range = null;

                try
                {
                    range = ResolveSelectionSnapshotRange(selectionSnapshot);
                    return range != null && SafeInt(() => range.Count) == selectionSnapshot.ShapeIds.Count;
                }
                finally
                {
                    ReleaseComObject(range);
                }
            }, token);
        }

        public Task<ConvertTextResult> ConvertTextAsync(ToolRange range, SelectionSnapshot? selectionSnapshot, ConvertTextOptions options, int batchSize, Action<ConvertTextResult> progress, CancellationToken token)
        {
            return _comDispatcher.InvokeAsync(() =>
            {
                return ExecuteDocumentCommandGroup("Moyu.Cdr Convert Text", () =>
                {
                    var stopwatch = Stopwatch.StartNew();
                    ShapeRange? shapeRange = null;
                    long resolveTargetMs = 0;
                    long traverseConvertMs = 0;
                    var converted = 0;
                    var skipped = 0;
                    var processed = 0;
                    var textCount = 0;
                    var outlineCount = 0;
                    var shapeCount = 0;

                    try
                    {
                        using (BeginCorelOptimizationScope("Typed convert text"))
                        {
                            var resolveStopwatch = Stopwatch.StartNew();
                            shapeRange = ResolveShapeRange(range, selectionSnapshot);
                            resolveStopwatch.Stop();
                            resolveTargetMs = resolveStopwatch.ElapsedMilliseconds;
                            if (shapeRange == null)
                            {
                                return new ConvertTextResult(0, 0, 0);
                            }

                            var progressTracker = new ConvertTextProgressTracker(GetConvertTextProgressBatchSize(batchSize), -1, progress);
                            var traverseStopwatch = Stopwatch.StartNew();
                            ForEachShape(shapeRange, token, shape =>
                            {
                                if (!options.IncludeHidden && SafeBool(() => !shape.Visible))
                                {
                                    skipped++;
                                    processed++;
                                    progressTracker.ReportProcessed(converted, skipped, processed, textCount, outlineCount, shapeCount);
                                    return;
                                }

                                var classification = ClassifyConvertTarget(shape, options);
                                if (classification.IsText)
                                {
                                    textCount++;
                                }

                                if (classification.HasOutline)
                                {
                                    outlineCount++;
                                }

                                if (classification.IsPresetShape)
                                {
                                    shapeCount++;
                                }

                                if (!ShouldConvert(classification, options))
                                {
                                    skipped++;
                                    processed++;
                                    progressTracker.ReportProcessed(converted, skipped, processed, textCount, outlineCount, shapeCount);
                                    return;
                                }

                                if (ConvertShapeByOptions(shape))
                                {
                                    converted++;
                                }
                                else
                                {
                                    skipped++;
                                }

                                processed++;
                                progressTracker.ReportProcessed(converted, skipped, processed, textCount, outlineCount, shapeCount);
                            });
                            traverseStopwatch.Stop();
                            traverseConvertMs = traverseStopwatch.ElapsedMilliseconds;

                            stopwatch.Stop();
                            _logger.Info(
                                "Typed convert text finished: converted=" + converted
                                + ", skipped=" + skipped
                                + ", processed=" + processed
                                + ", textCount=" + textCount
                                + ", outlineCount=" + outlineCount
                                + ", shapeCount=" + shapeCount
                                + ", progressEventCount=" + progressTracker.PublishedCount
                                + ", resolveTargetMs=" + resolveTargetMs
                                + ", traverseConvertMs=" + traverseConvertMs
                                + ", elapsedMs=" + stopwatch.ElapsedMilliseconds);
                            return new ConvertTextResult(converted, skipped, processed, textCount, outlineCount, shapeCount);
                        }
                    }
                    finally
                    {
                        ReleaseComObject(shapeRange);
                    }
                });
            }, token);
        }

        public Task<int> CenterObjectsAsync(SelectionSnapshot selectionSnapshot, string mode, CancellationToken token)
        {
            return _comDispatcher.InvokeAsync(() =>
            {
                return ExecuteDocumentCommandGroup("Moyu.Cdr Center Objects", () =>
                {
                    ShapeRange? range = null;
                    Page? page = null;

                    try
                    {
                        range = ResolveShapeRange(ToolRange.Selection, selectionSnapshot);
                        page = _application.ActivePage;
                        if (range == null || page == null)
                        {
                            return 0;
                        }

                        return CenterResolvedRange(range, page, mode, token);
                    }
                    finally
                    {
                        ReleaseComObject(page);
                        ReleaseComObject(range);
                    }
                });
            }, token);
        }

        public Task<int> NormalizeSizeAsync(SelectionSnapshot selectionSnapshot, NormalizeSizeOptions options, CancellationToken token)
        {
            return _comDispatcher.InvokeAsync(() =>
            {
                return ExecuteDocumentCommandGroup("Moyu.Cdr Normalize Size", () =>
                {
                    ShapeRange? range = null;
                    var count = 0;

                    try
                    {
                        range = ResolveShapeRange(ToolRange.Selection, selectionSnapshot);
                        if (range == null)
                        {
                            return 0;
                        }

                        ForEachShape(range, token, shape =>
                        {
                            ApplyNormalizeSize(shape, options);
                            count++;
                        });

                        return count;
                    }
                    finally
                    {
                        ReleaseComObject(range);
                    }
                });
            }, token);
        }

        public Task<int> CleanupRedundantAsync(CancellationToken token)
        {
            return _comDispatcher.InvokeAsync(() =>
            {
                return ExecuteDocumentCommandGroup("Moyu.Cdr Cleanup Redundant", () =>
                {
                    var removed = 0;

                    token.ThrowIfCancellationRequested();
                    removed += DeleteActivePageGuides(token);

                    token.ThrowIfCancellationRequested();
                    removed += DeleteHiddenEmptyLayers(token);

                    token.ThrowIfCancellationRequested();
                    removed += DeleteEmptyTextShapes(token);

                    return removed;
                });
            }, token);
        }

        public Task<BatchExportDocumentInfo> GetBatchExportDocumentInfoAsync(CancellationToken token)
        {
            return _comDispatcher.InvokeAsync(() =>
            {
                Document? document = null;
                try
                {
                    document = _application.ActiveDocument;
                    if (document == null)
                    {
                        return new BatchExportDocumentInfo(string.Empty, string.Empty, string.Empty);
                    }

                    var name = SafeString(() => document.Name);
                    var fullName = SafeString(() => document.FullFileName);
                    var directory = string.IsNullOrWhiteSpace(fullName)
                        ? SafeString(() => document.FilePath)
                        : Path.GetDirectoryName(fullName) ?? string.Empty;
                    var pageCount = SafeInt(() => document.Pages.Count);

                    return new BatchExportDocumentInfo(
                        name,
                        Path.GetFileNameWithoutExtension(name),
                        directory ?? string.Empty,
                        pageCount);
                }
                finally
                {
                    ReleaseComObject(document);
                }
            }, token);
        }

        public Task<BatchExportResult> BatchExportAsync(BatchExportOptions options, Action<int, int, string?> progress, CancellationToken token)
        {
            return _comDispatcher.InvokeAsync(() =>
            {
                Document? document = null;
                Pages? pages = null;
                cdrUnit? originalUnit = null;
                var documentUnitChanged = false;
                var exportedFiles = new List<string>();

                try
                {
                    document = _application.ActiveDocument;
                    if (document == null)
                    {
                        return new BatchExportResult(0, options.OutputFolder, exportedFiles);
                    }

                    documentUnitChanged = TrySetDocumentUnitToMillimeters(document, out originalUnit);
                    using (BeginCorelOptimizationScope("Typed batch export"))
                    {
                        if (options.Range == ToolRange.Document && options.SeparatePages)
                        {
                            pages = document.Pages;
                            var pageCount = SafeInt(() => pages.Count);
                            var pageFrom = Math.Max(1, options.PageFrom ?? 1);
                            var pageTo = Math.Min(pageCount, options.PageTo ?? pageCount);

                            foreach (object pageObject in pages)
                            {
                                token.ThrowIfCancellationRequested();
                                Page? page = null;
                                try
                                {
                                    page = (Page)pageObject;
                                    var pageIndex = SafeInt(() => page.Index);
                                    if (pageIndex < pageFrom || pageIndex > pageTo)
                                    {
                                        continue;
                                    }

                                    page.Activate();
                                    var targetIndex = exportedFiles.Count + 1;
                                    var documentName = CreateSafeFileBaseName(document.Name, options, FormatSpecSizeForOptions(
                                        SafeDouble(() => page.SizeWidth),
                                        SafeDouble(() => page.SizeHeight),
                                        options),
                                        targetIndex);
                                    var fileName = documentName + "." + GetExportExtension(options.Format);
                                    var filePath = Path.Combine(options.OutputFolder, fileName);
                                    ExportDocument(document, filePath, options.Format, ToolRange.CurrentPage, options);
                                    exportedFiles.Add(filePath);
                                    progress(exportedFiles.Count, pageTo - pageFrom + 1, filePath);
                                }
                                finally
                                {
                                    ReleaseComObject(page);
                                }
                            }
                        }
                        else
                        {
                            token.ThrowIfCancellationRequested();
                            var documentName = CreateSafeFileBaseName(document.Name, options, ResolveCurrentExportSpec(document, options.Range, options), 1);
                            var filePath = Path.Combine(options.OutputFolder, documentName + "." + GetExportExtension(options.Format));
                            ExportDocument(document, filePath, options.Format, options.Range, options);
                            exportedFiles.Add(filePath);
                            progress(1, 1, filePath);
                        }
                    }

                    return new BatchExportResult(exportedFiles.Count, options.OutputFolder, exportedFiles);
                }
                finally
                {
                    RestoreDocumentUnit(document, originalUnit, documentUnitChanged);
                    ReleaseComObject(pages);
                    ReleaseComObject(document);
                }
            }, token);
        }

        public Task<IReadOnlyList<FontManagerDocumentFont>> GetDocumentFontsAsync(ToolRange range, SelectionSnapshot? selectionSnapshot, CancellationToken token)
        {
            return _comDispatcher.InvokeAsync<IReadOnlyList<FontManagerDocumentFont>>(() =>
            {
                ShapeRange? shapeRange = null;
                try
                {
                    shapeRange = ResolveFontManagerShapeRange(range, selectionSnapshot);
                    if (shapeRange == null)
                    {
                        return Array.Empty<FontManagerDocumentFont>();
                    }

                    var map = new Dictionary<string, FontUsage>(StringComparer.CurrentCultureIgnoreCase);
                    ForEachBatchLayoutShape(shapeRange, token, shape =>
                    {
                        token.ThrowIfCancellationRequested();
                        if (SafeInt(() => (int)shape.Type) != 6)
                        {
                            return;
                        }

                        var font = ReadShapeFontFamily(shape);
                        if (string.IsNullOrWhiteSpace(font))
                        {
                            return;
                        }

                        if (!map.TryGetValue(font, out var usage))
                        {
                            usage = new FontUsage(font);
                            map[font] = usage;
                        }

                        usage.Count++;
                        var pageNumber = ReadShapePageNumber(shape);
                        if (pageNumber > 0)
                        {
                            usage.PageNumbers.Add(pageNumber);
                        }
                    });

                    return map.Values
                        .OrderBy(item => item.Family, StringComparer.CurrentCultureIgnoreCase)
                        .Select(item => new FontManagerDocumentFont(item.Family, item.Count, item.PageNumbers.ToArray()))
                        .ToArray();
                }
                finally
                {
                    ReleaseComObject(shapeRange);
                }
            }, token);
        }

        public Task<string> GetSelectionTextAsync(SelectionSnapshot selectionSnapshot, CancellationToken token)
        {
            return _comDispatcher.InvokeAsync(() =>
            {
                ShapeRange? range = null;
                try
                {
                    range = ResolveFontManagerSelectionRange(selectionSnapshot);
                    if (range == null)
                    {
                        return string.Empty;
                    }

                    var values = new List<string>();
                    ForEachBatchLayoutShape(range, token, shape =>
                    {
                        token.ThrowIfCancellationRequested();
                        if (SafeInt(() => (int)shape.Type) != 6)
                        {
                            return;
                        }

                        var text = ReadShapeTextContent(shape);
                        if (!string.IsNullOrWhiteSpace(text))
                        {
                            values.Add(text.Trim());
                        }
                    });

                    return string.Join(System.Environment.NewLine, values).Trim();
                }
                finally
                {
                    ReleaseComObject(range);
                }
            }, token);
        }

        public Task<FontManagerApplyResult> ApplyFontAsync(FontManagerApplyOptions options, SelectionSnapshot? selectionSnapshot, CancellationToken token)
        {
            return _comDispatcher.InvokeAsync(() =>
            {
                return ExecuteDocumentCommandGroup("Moyu.Cdr Font Manager Apply", () =>
                {
                    ShapeRange? range = null;
                    var scanned = 0;
                    var updated = 0;

                    try
                    {
                        range = ResolveFontManagerShapeRange(options.Range, selectionSnapshot);
                        if (range == null)
                        {
                            return new FontManagerApplyResult(0, 0);
                        }

                        ForEachBatchLayoutShape(range, token, shape =>
                        {
                            token.ThrowIfCancellationRequested();
                            if (SafeInt(() => (int)shape.Type) != 6)
                            {
                                return;
                            }

                            scanned++;
                            if (!string.IsNullOrWhiteSpace(options.SourceFont))
                            {
                                var currentFont = ReadShapeFontFamily(shape);
                                if (!string.Equals(currentFont, options.SourceFont, StringComparison.CurrentCultureIgnoreCase))
                                {
                                    return;
                                }
                            }

                            if (ApplyShapeFontFamily(
                                    shape,
                                    options.TargetFont,
                                    options.Range == ToolRange.Selection && string.IsNullOrWhiteSpace(options.SourceFont)))
                            {
                                updated++;
                            }
                        });

                        _logger.Info("Typed font manager applied font: range=" + options.Range + ", updated=" + updated + ", scanned=" + scanned);
                        return new FontManagerApplyResult(updated, scanned);
                    }
                    finally
                    {
                        ReleaseComObject(range);
                    }
                });
            }, token);
        }

        public Task<IReadOnlyList<FontManagerAvailableFont>> GetAvailableFontsAsync(CancellationToken token)
        {
            return _comDispatcher.InvokeAsync<IReadOnlyList<FontManagerAvailableFont>>(() =>
            {
                FontList? fontList = null;
                try
                {
                    fontList = _application.FontList;
                    return ReadAvailableFontList(fontList, token);
                }
                finally
                {
                    ReleaseComObject(fontList);
                }
            }, token);
        }

        public Task<FontManagerCreateDocumentFontListResult> CreateDocumentFontListAsync(IReadOnlyList<FontManagerDocumentFont> fonts, CancellationToken token)
        {
            return _comDispatcher.InvokeAsync(() =>
            {
                return ExecuteDocumentCommandGroup("Moyu.Cdr Batch Replace Font List", () =>
                {
                    Document? document = null;
                    object? page = null;
                    object? layer = null;
                    object? textShape = null;

                    try
                    {
                        if (fonts.Count == 0)
                        {
                            return new FontManagerCreateDocumentFontListResult(0, 0);
                        }

                        document = _application.ActiveDocument;
                        page = document == null ? null : SafeObject(() => document.ActivePage);
                        if (page == null)
                        {
                            page = SafeObject(() => _application.ActivePage);
                        }

                        if (page == null)
                        {
                            return new FontManagerCreateDocumentFontListResult(0, fonts.Count);
                        }

                        dynamic dynamicPage = page;
                        layer = SafeObject(() => dynamicPage.ActiveLayer);
                        if (layer == null && document != null)
                        {
                            layer = SafeObject(() => ((dynamic)document).ActiveLayer);
                        }

                        if (layer == null)
                        {
                            return new FontManagerCreateDocumentFontListResult(0, fonts.Count);
                        }

                        token.ThrowIfCancellationRequested();
                        TryActivateLayer(layer);
                        var pageHeight = SafeDynamicDouble(() => dynamicPage.SizeHeight);
                        var y = pageHeight > 0 ? pageHeight - 10 : 0;
                        textShape = SafeObject(() => ((dynamic)layer).CreateArtisticText(10, y, BuildDocumentFontListText(fonts)));
                        return new FontManagerCreateDocumentFontListResult(textShape == null ? 0 : 1, fonts.Count);
                    }
                    finally
                    {
                        ReleaseComObject(textShape);
                        ReleaseComObject(layer);
                        ReleaseComObject(page);
                        ReleaseComObject(document);
                    }
                });
            }, token);
        }

        public Task<SmartTranslateApplyResult> ReplaceSelectionTextAsync(SelectionSnapshot selectionSnapshot, string replacementText, CancellationToken token)
        {
            return _comDispatcher.InvokeAsync(() =>
            {
                return ExecuteDocumentCommandGroup("Moyu.Cdr Smart Translate Apply", () =>
                {
                    ShapeRange? range = null;
                    var scanned = 0;
                    var updated = 0;

                    try
                    {
                        range = ResolveFontManagerSelectionRange(selectionSnapshot);
                        if (range == null)
                        {
                            return new SmartTranslateApplyResult(0, 0);
                        }

                        ForEachBatchLayoutShape(range, token, shape =>
                        {
                            token.ThrowIfCancellationRequested();
                            if (SafeInt(() => (int)shape.Type) != 6)
                            {
                                return;
                            }

                            scanned++;
                            if (WriteShapeTextContent(shape, replacementText))
                            {
                                updated++;
                            }
                        });

                        return new SmartTranslateApplyResult(updated, scanned);
                    }
                    finally
                    {
                        ReleaseComObject(range);
                    }
                });
            }, token);
        }

        public Task<SmartTranslateInsertResult> InsertTranslatedTextAsync(string text, SelectionSnapshot? selectionSnapshot, int offsetX, int offsetY, bool deleteOriginal, string fontName, string textColor, CancellationToken token)
        {
            return _comDispatcher.InvokeAsync(() =>
            {
                return ExecuteDocumentCommandGroup("Moyu.Cdr Smart Translate Insert", () =>
                {
                    Document? document = null;
                    object? page = null;
                    object? layer = null;
                    ShapeRange? range = null;
                    ShapeRange? createdRange = null;
                    object? textShape = null;

                    try
                    {
                        if (string.IsNullOrWhiteSpace(text))
                        {
                            return new SmartTranslateInsertResult(0);
                        }

                        document = _application.ActiveDocument;
                        page = document == null ? null : SafeObject(() => document.ActivePage);
                        if (page == null)
                        {
                            page = SafeObject(() => _application.ActivePage);
                        }

                        if (page == null)
                        {
                            return new SmartTranslateInsertResult(0);
                        }

                        dynamic dynamicPage = page;
                        layer = SafeObject(() => dynamicPage.ActiveLayer);
                        if (layer == null && document != null)
                        {
                            layer = SafeObject(() => ((dynamic)document).ActiveLayer);
                        }

                        if (layer == null)
                        {
                            return new SmartTranslateInsertResult(0);
                        }

                        token.ThrowIfCancellationRequested();
                        TryActivateLayer(layer);
                        double x = 10;
                        var pageHeight = SafeDynamicDouble(() => dynamicPage.SizeHeight);
                        double y = pageHeight > 0 ? pageHeight - 24 : 0;
                        if (selectionSnapshot != null && selectionSnapshot.ShapeIds.Count > 0)
                        {
                            range = ResolveSelectionSnapshotRange(selectionSnapshot);
                            if (range == null)
                            {
                                range = SafeObject(() => _application.ActiveSelectionRange) as ShapeRange;
                            }

                            if (range == null || SafeInt(() => range.Count) == 0)
                            {
                                return new SmartTranslateInsertResult(0);
                            }
                            else
                            {
                                x = SafeDynamicDouble(() => range.LeftX) + offsetX;
                                y = SafeDynamicDouble(() => range.TopY) + offsetY;
                            }
                        }

                        textShape = SafeObject(() => ((dynamic)layer).CreateArtisticText(10, y, text));
                        if (textShape != null)
                        {
                            dynamic shape = textShape;
                            TrySetRecognizedTextFontName(shape, fontName);
                            TrySetRecognizedTextColor(shape, textColor);
                            if (range != null)
                            {
                                shape.LeftX = x;
                                shape.TopY = y;
                                if (deleteOriginal)
                                {
                                    range.Delete();
                                }
                            }

                            createdRange = _application.CreateShapeRange();
                            TryAddGeneratedShapeToRange(createdRange, textShape);
                            TrySelectGeneratedShapes(createdRange);
                        }

                        return new SmartTranslateInsertResult(textShape == null ? 0 : 1);
                    }
                    finally
                    {
                        ReleaseComObject(textShape);
                        ReleaseComObject(createdRange);
                        ReleaseComObject(range);
                        ReleaseComObject(layer);
                        ReleaseComObject(page);
                        ReleaseComObject(document);
                    }
                });
            }, token);
        }

        public Task<SmartTranslateInsertResult> InsertRecognizedTextLayoutAsync(
            IReadOnlyList<SmartTranslateOcrTextLine> lines,
            SelectionSnapshot selectionSnapshot,
            int imageWidth,
            int imageHeight,
            double selectionLeft,
            double selectionTop,
            double selectionWidth,
            double selectionHeight,
            int offsetX,
            int offsetY,
            bool deleteOriginal,
            string fontName,
            string textColor,
            CancellationToken token)
        {
            return _comDispatcher.InvokeAsync(() =>
            {
                return ExecuteDocumentCommandGroup("Moyu.Cdr Smart OCR Layout Insert", () =>
                {
                    Document? document = null;
                    object? page = null;
                    object? layer = null;
                    ShapeRange? range = null;
                    ShapeRange? createdRange = null;
                    cdrUnit? originalUnit = null;
                    var documentUnitChanged = false;
                    var created = 0;

                    try
                    {
                        if (lines.Count == 0 || imageWidth <= 0 || imageHeight <= 0 || selectionWidth <= 0 || selectionHeight <= 0)
                        {
                            return new SmartTranslateInsertResult(0);
                        }

                        document = _application.ActiveDocument;
                        documentUnitChanged = TrySetDocumentUnitToMillimeters(document, out originalUnit);
                        page = document == null ? null : SafeObject(() => document.ActivePage);
                        if (page == null)
                        {
                            page = SafeObject(() => _application.ActivePage);
                        }

                        if (page == null)
                        {
                            return new SmartTranslateInsertResult(0);
                        }

                        dynamic dynamicPage = page;
                        layer = SafeObject(() => dynamicPage.ActiveLayer);
                        if (layer == null && document != null)
                        {
                            layer = SafeObject(() => ((dynamic)document).ActiveLayer);
                        }

                        if (layer == null)
                        {
                            return new SmartTranslateInsertResult(0);
                        }

                        range = ResolveSelectionSnapshotRange(selectionSnapshot);
                        if (range == null)
                        {
                            range = SafeObject(() => _application.ActiveSelectionRange) as ShapeRange;
                        }

                        token.ThrowIfCancellationRequested();
                        TryActivateLayer(layer);
                        foreach (var line in lines.Where(item => !string.IsNullOrWhiteSpace(item.Text) && item.Width > 0 && item.Height > 0))
                        {
                            token.ThrowIfCancellationRequested();
                            object? textShape = null;
                            try
                            {
                                var placement = RecognizedTextLayoutMapper.Map(
                                    line,
                                    imageWidth,
                                    imageHeight,
                                    selectionLeft,
                                    selectionTop,
                                    selectionWidth,
                                    selectionHeight,
                                    offsetX,
                                    offsetY);
                                textShape = SafeObject(() => ((dynamic)layer).CreateArtisticText(placement.Left, placement.Top, line.Text));
                                if (textShape == null)
                                {
                                    continue;
                                }

                                dynamic shape = textShape;
                                TrySetRecognizedTextFontName(shape, fontName);
                                TryFitRecognizedTextFontSize(shape, placement.Height);
                                TrySetRecognizedTextColor(shape, string.IsNullOrWhiteSpace(textColor) ? line.Color : textColor);
                                shape.LeftX = placement.Left;
                                shape.TopY = placement.Top;
                                createdRange ??= _application.CreateShapeRange();
                                TryAddGeneratedShapeToRange(createdRange, textShape);
                                created++;
                            }
                            finally
                            {
                                ReleaseComObject(textShape);
                            }
                        }

                        if (created > 0 && deleteOriginal && range != null)
                        {
                            range.Delete();
                        }

                        if (created > 0)
                        {
                            TrySelectGeneratedShapes(createdRange);
                        }

                        return new SmartTranslateInsertResult(created);
                    }
                    finally
                    {
                        RestoreDocumentUnit(document, originalUnit, documentUnitChanged);
                        ReleaseComObject(createdRange);
                        ReleaseComObject(range);
                        ReleaseComObject(layer);
                        ReleaseComObject(page);
                        ReleaseComObject(document);
                    }
                });
            }, token);
        }

        public Task<SmartTranslateCaptureResult> CaptureSelectionImageAsync(SelectionSnapshot selectionSnapshot, CancellationToken token)
        {
            return _comDispatcher.InvokeAsync(() =>
            {
                Document? document = null;
                ShapeRange? range = null;
                cdrUnit? originalUnit = null;
                var documentUnitChanged = false;
                string? filePath = null;

                try
                {
                    document = _application.ActiveDocument;
                    if (document == null)
                    {
                        return new SmartTranslateCaptureResult(string.Empty, string.Empty);
                    }

                    documentUnitChanged = TrySetDocumentUnitToMillimeters(document, out originalUnit);
                    range = ResolveSelectionSnapshotRange(selectionSnapshot);
                    if (range == null)
                    {
                        range = SafeObject(() => _application.ActiveSelectionRange) as ShapeRange;
                    }

                    if (range == null || SafeInt(() => range.Count) == 0)
                    {
                        return new SmartTranslateCaptureResult(string.Empty, string.Empty);
                    }

                    var selectionLeft = SafeDynamicDouble(() => range.LeftX);
                    var selectionTop = SafeDynamicDouble(() => range.TopY);
                    var selectionWidth = SafeDynamicDouble(() => range.SizeWidth);
                    var selectionHeight = SafeDynamicDouble(() => range.SizeHeight);

                    token.ThrowIfCancellationRequested();
                    range.CreateSelection();
                    filePath = CreateSmartTranslateCapturePath();
                    ExportDocument(document, filePath, "PNG", ToolRange.Selection, new BatchExportOptions
                    {
                        Format = "PNG",
                        Dpi = 300,
                        SmoothEdges = true,
                        TransparentBackground = false,
                        ColorMode = "RGB"
                    });

                    if (!File.Exists(filePath))
                    {
                        return new SmartTranslateCaptureResult(string.Empty, string.Empty);
                    }

                    var bytes = File.ReadAllBytes(filePath);
                    var imageSize = ReadImageSize(filePath);
                    return bytes.Length == 0
                        ? new SmartTranslateCaptureResult(string.Empty, string.Empty)
                        : new SmartTranslateCaptureResult(Convert.ToBase64String(bytes), "image/png", imageSize.Width, imageSize.Height, selectionLeft, selectionTop, selectionWidth, selectionHeight);
                }
                finally
                {
                    RestoreDocumentUnit(document, originalUnit, documentUnitChanged);
                    ReleaseComObject(range);
                    ReleaseComObject(document);
                    DeleteTemporaryFileQuietly(filePath);
                }
            }, token);
        }

        public Task BindBatchLayoutSelectionAsync(SelectionSnapshot selectionSnapshot, string field, string targetType, CancellationToken token)
        {
            return _comDispatcher.InvokeAsync(() =>
            {
                return ExecuteDocumentCommandGroup("Moyu.Cdr Batch Layout Bind Selection", () =>
                {
                    ShapeRange? range = null;
                    try
                    {
                        range = ResolveSelectionSnapshotRange(selectionSnapshot);
                        if (range == null)
                        {
                            throw new InvalidOperationException("Batch layout bind selection could not resolve the current CorelDRAW selection.");
                        }

                        ForEachShape(range, token, shape =>
                        {
                            token.ThrowIfCancellationRequested();
                        });
                        return 0;
                    }
                    finally
                    {
                        ReleaseComObject(range);
                    }
                });
            }, token);
        }

        public Task<BatchLayoutResult> BatchLayoutAsync(SelectionSnapshot selectionSnapshot, BatchLayoutOptions options, Action<BatchLayoutProgress> progress, CancellationToken token)
        {
            return _comDispatcher.InvokeAsync(() =>
            {
                return ExecuteDocumentCommandGroup("Moyu.Cdr Batch Layout", () =>
                {
                    Document? document = null;
                    ShapeRange? templateRange = null;
                    object? duplicateRange = null;
                    Page? page = null;
                    cdrUnit? originalUnit = null;
                    var documentUnitChanged = false;

                    try
                    {
                        using (BeginCorelOptimizationScope("Typed batch layout"))
                        {
                            document = _application.ActiveDocument;
                            documentUnitChanged = TrySetDocumentUnitToMillimeters(document, out originalUnit);

                            templateRange = ResolveShapeRange(ToolRange.Selection, selectionSnapshot);
                            if (templateRange == null)
                            {
                                return new BatchLayoutResult(0, options.Rows.Count, 0);
                            }

                            dynamic template = templateRange;
                            var templateWidth = Math.Max(0.001, SafeDynamicDouble(() => template.SizeWidth));
                            var templateHeight = Math.Max(0.001, SafeDynamicDouble(() => template.SizeHeight));
                            var originLeft = SafeDynamicDouble(() => template.LeftX);
                            var originTop = SafeDynamicDouble(() => template.TopY);
                            var imagePlaceholders = CreateBatchLayoutImagePlaceholders(
                                templateRange,
                                options.Bindings,
                                originLeft,
                                originTop,
                                token);
                            var textPlaceholders = CreateBatchLayoutTextPlaceholders(
                                templateRange,
                                options.Bindings,
                                originLeft,
                                originTop,
                                token);
                            _logger.Info("Batch layout image placeholder snapshot count=" + imagePlaceholders.Count);
                            _logger.Info("Batch layout text placeholder snapshot count=" + textPlaceholders.Count);
                            var activePageNumber = options.AutoPage ? Math.Max(1, options.AutoPageStartPage) : 0;
                            page = ResolveBatchLayoutPage(activePageNumber);
                            var pageWidth = page == null ? 0 : SafeDouble(() => page.SizeWidth);
                            var pageHeight = page == null ? 0 : SafeDouble(() => page.SizeHeight);
                            var columnsPerPage = options.AutoPage
                                ? CalculateColumnsPerPage(options, templateWidth, pageWidth)
                                : Math.Max(1, options.PerRow);
                            var rowsPerPage = CalculateRowsPerPage(options, templateHeight, pageHeight);
                            var itemsPerPage = Math.Max(1, columnsPerPage * rowsPerPage);
                            var slotOnPage = 0;
                            var arranged = 0;
                            _logger.Info(
                                "Batch layout placement initialized: rows=" + options.Rows.Count
                                + ", startPage=" + activePageNumber
                                + ", pageWidth=" + pageWidth.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture)
                                + ", pageHeight=" + pageHeight.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture)
                                + ", templateWidth=" + templateWidth.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture)
                                + ", templateHeight=" + templateHeight.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture)
                                + ", columnsPerPage=" + columnsPerPage
                                + ", rowsPerPage=" + rowsPerPage
                                + ", itemsPerPage=" + itemsPerPage);

                            for (var index = 0; index < options.Rows.Count; index++)
                            {
                                token.ThrowIfCancellationRequested();
                                ReleaseComObject(duplicateRange);
                                duplicateRange = null;

                                if (options.AutoPage && index > 0 && slotOnPage >= itemsPerPage)
                                {
                                    ReleaseComObject(page);
                                    activePageNumber++;
                                    page = ResolveBatchLayoutPage(activePageNumber);
                                    pageWidth = page == null ? 0 : SafeDouble(() => page.SizeWidth);
                                    pageHeight = page == null ? 0 : SafeDouble(() => page.SizeHeight);
                                    columnsPerPage = CalculateColumnsPerPage(options, templateWidth, pageWidth);
                                    rowsPerPage = CalculateRowsPerPage(options, templateHeight, pageHeight);
                                    itemsPerPage = Math.Max(1, columnsPerPage * rowsPerPage);
                                    slotOnPage = 0;
                                    _logger.Info(
                                        "Batch layout advanced to page " + activePageNumber
                                        + ": pageWidth=" + pageWidth.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture)
                                        + ", pageHeight=" + pageHeight.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture)
                                        + ", columnsPerPage=" + columnsPerPage
                                        + ", rowsPerPage=" + rowsPerPage
                                        + ", itemsPerPage=" + itemsPerPage);
                                }

                                var indexOnPage = options.AutoPage ? slotOnPage : index;
                                var gridRow = indexOnPage / columnsPerPage;
                                var rowOnPage = options.AutoPage ? gridRow % rowsPerPage : gridRow;
                                ActivateBatchLayoutPage(page);
                                object layoutRangeObject = templateRange;
                                if (index > 0)
                                {
                                    duplicateRange = template.Duplicate();
                                    MoveRangeToPageLayer(duplicateRange, page);
                                    layoutRangeObject = duplicateRange;
                                }
                                else
                                {
                                    MoveRangeToPageLayer(templateRange, page);
                                }

                                var column = indexOnPage % columnsPerPage;
                                var startLeft = options.PageMargin;
                                var startTop = pageHeight > 0 ? pageHeight - options.PageMargin : originTop;
                                var targetLeft = startLeft + column * (templateWidth + options.HorizontalSpacing);
                                var targetTop = startTop - rowOnPage * (templateHeight + options.VerticalSpacing);
                                MoveRangeTo(layoutRangeObject, targetLeft, targetTop, originLeft, originTop);
                                if (layoutRangeObject is ShapeRange layoutRange)
                                {
                                    ApplyBatchLayoutBindings(layoutRange, options.Rows[index], options.Bindings, textPlaceholders, imagePlaceholders, options.ImageFit, token);
                                    if (options.GroupLayouts)
                                    {
                                        TryGroupBatchLayoutRange(layoutRange);
                                    }
                                }
                                arranged++;
                                slotOnPage++;
                                progress(new BatchLayoutProgress(arranged, options.Rows.Count, activePageNumber));
                                FlushDispatcherForBatchLayoutProgress();
                            }

                            var pages = options.AutoPage
                                ? Math.Max(Math.Max(1, options.AutoPageStartPage), activePageNumber)
                                : EstimateLayoutPages(options, templateWidth, templateHeight, pageWidth, pageHeight);
                            return new BatchLayoutResult(arranged, options.Rows.Count, pages);
                        }
                    }
                    finally
                    {
                        RestoreDocumentUnit(document, originalUnit, documentUnitChanged);
                        ReleaseComObject(page);
                        ReleaseComObject(duplicateRange);
                        ReleaseComObject(templateRange);
                        ReleaseComObject(document);
                    }
                });
            }, token);
        }

        public Task<BannerBatchMakeResult> BannerBatchMakeAsync(BannerBatchMakeOptions options, Action<BannerBatchMakeProgress> progress, CancellationToken token)
        {
            return _comDispatcher.InvokeAsync(() =>
            {
                return ExecuteDocumentCommandGroup("Moyu.Cdr Banner Batch Make", () =>
                {
                    Document? document = null;
                    Page? page = null;
                    cdrUnit? originalUnit = null;
                    var documentUnitChanged = false;
                    var generated = 0;
                    var total = Math.Max(0, options.TotalQuantity);
                    var startPageCount = 0;

                    try
                    {
                        using (BeginCorelOptimizationScope("Typed banner batch make"))
                        {
                            document = _application.ActiveDocument;
                            if (document == null)
                            {
                                return new BannerBatchMakeResult(0, options.Rows.Count, 0);
                            }

                            documentUnitChanged = TrySetDocumentUnitToMillimeters(document, out originalUnit);
                            startPageCount = SafeInt(() => document.Pages.Count);
                            foreach (var row in options.Rows)
                            {
                                for (var copy = 0; copy < row.Quantity; copy++)
                                {
                                    token.ThrowIfCancellationRequested();
                                    ReleaseComObject(page);
                                    page = ResolveBatchLayoutPage(startPageCount + generated + 1);
                                    DrawBannerPage(page, row, copy + 1, options.ConvertToCurves, options.ShowNote, options.CutMarkMm);
                                    generated++;
                                    progress(new BannerBatchMakeProgress(generated, total, startPageCount + generated));
                                    FlushDispatcherForBatchLayoutProgress();
                                }
                            }

                            return new BannerBatchMakeResult(generated, options.Rows.Count, generated);
                        }
                    }
                    finally
                    {
                        RestoreDocumentUnit(document, originalUnit, documentUnitChanged);
                        ReleaseComObject(page);
                        ReleaseComObject(document);
                    }
                });
            }, token);
        }

        private void DrawBannerPage(Page? page, BannerBatchMakeRow row, int copyIndex, bool convertToCurves, bool showNote, double cutMarkMm)
        {
            if (page == null)
            {
                return;
            }

            var isVertical = string.Equals(row.Direction, "vertical", StringComparison.OrdinalIgnoreCase);
            var pageWidth = Math.Max(1, isVertical ? row.WidthMm : row.LengthMm);
            var pageHeight = Math.Max(1, isVertical ? row.LengthMm : row.WidthMm);
            if (!CorelPageSizer.TryApplySize(page, pageWidth, pageHeight))
            {
                throw new InvalidOperationException(
                    "CorelDRAW 无法设置横幅页面尺寸："
                    + pageWidth.ToString("0.##", CultureInfo.InvariantCulture)
                    + "x"
                    + pageHeight.ToString("0.##", CultureInfo.InvariantCulture)
                    + "mm。");
            }

            ActivateBatchLayoutPage(page);

            object? layer = null;
            object? background = null;
            object? ribbon = null;
            object? border = null;
            object? text = null;
            object? signature = null;
            object? note = null;
            try
            {
                layer = ResolveBatchLayoutPageLayer(page);
                if (layer == null)
                {
                    throw new InvalidOperationException("CorelDRAW 横幅页面没有可用图层。");
                }

                TryActivateLayer(layer);
                dynamic activeLayer = layer;
                background = CreateBannerRectangle(activeLayer, 0, 0, pageWidth, pageHeight);
                if (background == null)
                {
                    throw new InvalidOperationException("CorelDRAW 无法创建横幅底色矩形。");
                }

                TrySetRecognizedTextColor(background, row.ClothColor);

                border = CreateBannerRectangle(activeLayer, 0, 0, pageWidth, pageHeight);
                if (border == null)
                {
                    throw new InvalidOperationException("CorelDRAW 无法创建横幅边框。");
                }

                TrySetBannerOutline(border, "#000000", 0.4);
                TryRemoveBannerFill(border);

                if (row.RibbonWidthMm > 0)
                {
                    var ribbonHeight = Math.Min(row.RibbonWidthMm, pageHeight / 2);
                    ribbon = CreateBannerRectangle(activeLayer, 0, pageHeight - ribbonHeight, pageWidth, ribbonHeight);
                    if (ribbon == null)
                    {
                        throw new InvalidOperationException("CorelDRAW 无法创建横幅色带参考线。");
                    }

                    TrySetRecognizedTextColor(ribbon, row.TextColor);
                    TrySetBannerTransparency(ribbon, 80);
                    TrySetBannerOutline(ribbon, row.TextColor, 0.2);
                }

                var lines = BannerTextLayout.ResolveLines(row.Content, row.Style);
                var textContent = lines.Count == 0 ? row.Content : string.Join(System.Environment.NewLine, lines);
                text = SafeObject(() => activeLayer.CreateArtisticText(pageWidth / 2, pageHeight / 2, textContent));
                if (text == null)
                {
                    throw new InvalidOperationException("CorelDRAW 无法创建横幅主文字。");
                }

                if (text != null)
                {
                    dynamic textShape = text;
                    TrySetRecognizedTextColor(textShape, row.TextColor);
                    TryCenterBannerTextInBox(textShape, pageWidth, pageHeight, lines.Count);
                    if (isVertical)
                    {
                        TrySetDynamicNumberProperty(textShape, "RotationAngle", 90);
                        TryCenterShape(textShape, pageWidth / 2, pageHeight / 2);
                    }

                    if (convertToCurves)
                    {
                        TryConvertShapeToCurves(textShape);
                    }
                }

                if (!string.IsNullOrWhiteSpace(row.Signature))
                {
                    var x = ResolveBannerSignatureX(row.SignaturePosition, pageWidth);
                    signature = SafeObject(() => activeLayer.CreateArtisticText(x, Math.Max(8, pageHeight * 0.18), row.Signature));
                    if (signature == null)
                    {
                        throw new InvalidOperationException("CorelDRAW 无法创建横幅落款。");
                    }

                    if (signature != null)
                    {
                        dynamic signatureShape = signature;
                        TrySetRecognizedTextColor(signatureShape, row.TextColor);
                        TryFitRecognizedTextFontSize(signatureShape, Math.Max(5, pageHeight * 0.16));
                        TryCenterShape(signatureShape, x, Math.Max(8, pageHeight * 0.18));
                        if (convertToCurves)
                        {
                            TryConvertShapeToCurves(signatureShape);
                        }
                    }
                }

                if (showNote)
                {
                    note = SafeObject(() => activeLayer.CreateArtisticText(4, 8, CreateBannerNote(row, copyIndex)));
                    if (note == null)
                    {
                        throw new InvalidOperationException("CorelDRAW 无法创建横幅备注。");
                    }

                    dynamic noteShape = note;
                    TrySetRecognizedTextColor(noteShape, "#333333");
                    TryFitRecognizedTextFontSize(noteShape, 5);
                }

                DrawBannerCutMarks(activeLayer, pageWidth, pageHeight, cutMarkMm);
            }
            finally
            {
                ReleaseComObject(note);
                ReleaseComObject(signature);
                ReleaseComObject(text);
                ReleaseComObject(border);
                ReleaseComObject(ribbon);
                ReleaseComObject(background);
                ReleaseComObject(layer);
            }
        }

        /// <summary>
        /// CorelDRAW 的 CreateRectangle2 第 2 个参数是矩形底边 Y（Y 轴向上），从底边向上延伸 height。
        /// 早期实现误当作顶边并传入 pageHeight，导致底色落在页面外。
        /// </summary>
        private static object? CreateBannerRectangle(dynamic layer, double left, double bottom, double width, double height)
        {
            var rectangle = SafeObject(() => layer.CreateRectangle2(left, bottom, width, height));
            return rectangle ?? SafeObject(() => layer.CreateRectangle(left, bottom + height, left + width, bottom));
        }

        /// <summary>
        /// 主文字同时受页面可用宽度和单行目标高度约束，长内容不再横向溢出。
        /// </summary>
        private static void TryCenterBannerTextInBox(dynamic shape, double pageWidth, double pageHeight, int lineCount)
        {
            var maxWidth = Math.Max(1, pageWidth * BannerTextLayout.MaxTextWidthRatio);
            var maxHeight = Math.Max(8, pageHeight * BannerTextLayout.MaxTextHeightRatio);
            if (lineCount > 1)
            {
                maxHeight = Math.Max(8, maxHeight / Math.Max(1, lineCount * 0.85));
            }

            BannerTextLayout.FitFontSizeToBox(shape, maxWidth, maxHeight);
            TryCenterShape(shape, pageWidth / 2, pageHeight / 2);
        }

        private static void DrawBannerCutMarks(dynamic layer, double width, double height, double mark)
        {
            object? a = null;
            object? b = null;
            object? c = null;
            object? d = null;
            try
            {
                if (mark <= 0)
                {
                    return;
                }

                a = SafeObject(() => layer.CreateLineSegment(0, height, mark, height));
                b = SafeObject(() => layer.CreateLineSegment(width - mark, height, width, height));
                c = SafeObject(() => layer.CreateLineSegment(0, 0, mark, 0));
                d = SafeObject(() => layer.CreateLineSegment(width - mark, 0, width, 0));
                if (a == null || b == null || c == null || d == null)
                {
                    throw new InvalidOperationException("CorelDRAW 无法创建横幅裁切线。");
                }
            }
            finally
            {
                ReleaseComObject(d);
                ReleaseComObject(c);
                ReleaseComObject(b);
                ReleaseComObject(a);
            }
        }

        private static double ResolveBannerSignatureX(string position, double pageWidth)
        {
            if (string.Equals(position, "left", StringComparison.OrdinalIgnoreCase))
            {
                return pageWidth * 0.18;
            }

            if (string.Equals(position, "center", StringComparison.OrdinalIgnoreCase))
            {
                return pageWidth * 0.5;
            }

            return pageWidth * 0.82;
        }

        private static string CreateBannerNote(BannerBatchMakeRow row, int copyIndex)
        {
            return row.LengthMm.ToString("0.##", CultureInfo.InvariantCulture)
                + "x"
                + row.WidthMm.ToString("0.##", CultureInfo.InvariantCulture)
                + "mm  "
                + row.Direction
                + "  #"
                + copyIndex.ToString(CultureInfo.InvariantCulture);
        }

        private static void TryCenterShape(dynamic shape, double x, double y)
        {
            TrySetDynamicNumberProperty(shape, "CenterX", x);
            TrySetDynamicNumberProperty(shape, "CenterY", y);
        }

        private static void TryConvertShapeToCurves(dynamic shape)
        {
            try
            {
                shape.ConvertToCurves();
            }
            catch (Exception ex)
            {
                throw new InvalidOperationException("CorelDRAW 横幅文字转曲失败。", ex);
            }
        }

        private static void TrySetBannerOutline(object? shapeObject, string color, double width)
        {
            if (shapeObject == null)
            {
                return;
            }

            object? outline = null;
            try
            {
                outline = SafeObject(() => ((dynamic)shapeObject).Outline);
                if (outline == null)
                {
                    return;
                }

                TrySetDynamicNumberProperty(outline, "Width", width);
                TrySetOutlineColor(outline, color);
            }
            finally
            {
                ReleaseComObject(outline);
            }
        }

        private static void TrySetOutlineColor(object outlineObject, string color)
        {
            if (!TryParseHexColor(color, out var r, out var g, out var b))
            {
                return;
            }

            object? outlineColor = null;
            try
            {
                outlineColor = SafeObject(() => ((dynamic)outlineObject).Color);
                if (outlineColor != null)
                {
                    try
                    {
                        ((dynamic)outlineColor).RGBAssign(r, g, b);
                    }
                    catch
                    {
                        ((dynamic)outlineColor).RGBAssign(r, g, b, 255);
                    }
                }
            }
            finally
            {
                ReleaseComObject(outlineColor);
            }
        }

        private static void TryRemoveBannerFill(object? shapeObject)
        {
            object? fill = null;
            try
            {
                fill = shapeObject == null ? null : SafeObject(() => ((dynamic)shapeObject).Fill);
                if (fill != null)
                {
                    SafeObject(() => ((dynamic)fill).ApplyNoFill());
                }
            }
            finally
            {
                ReleaseComObject(fill);
            }
        }

        private static void TrySetBannerTransparency(object? shapeObject, double value)
        {
            object? transparency = null;
            try
            {
                transparency = shapeObject == null ? null : SafeObject(() => ((dynamic)shapeObject).Transparency);
                if (transparency != null)
                {
                    TrySetDynamicNumberProperty(transparency, "Uniform", value);
                }
            }
            finally
            {
                ReleaseComObject(transparency);
            }
        }

        private bool TrySetDocumentUnitToMillimeters(Document? document, out cdrUnit? originalUnit)
        {
            originalUnit = null;
            if (document == null)
            {
                return false;
            }

            try
            {
                originalUnit = document.Unit;
                document.Unit = cdrUnit.cdrMillimeter;
                return true;
            }
            catch (Exception ex)
            {
                _logger.Warn("Batch layout could not switch document unit to millimeters: " + ex.Message);
                return false;
            }
        }

        private void RestoreDocumentUnit(Document? document, cdrUnit? originalUnit, bool changed)
        {
            if (!changed || document == null || originalUnit == null)
            {
                return;
            }

            try
            {
                document.Unit = originalUnit.Value;
            }
            catch (Exception ex)
            {
                _logger.Warn("Batch layout could not restore document unit: " + ex.Message);
            }
        }

        private static void FlushDispatcherForBatchLayoutProgress()
        {
            var dispatcher = Dispatcher.FromThread(Thread.CurrentThread);
            if (dispatcher == null)
            {
                return;
            }

            var frame = new DispatcherFrame();
            dispatcher.BeginInvoke(
                new Action(() => frame.Continue = false),
                DispatcherPriority.Background);
            Dispatcher.PushFrame(frame);
        }

        private static void MoveRangeTo(object rangeObject, double targetLeft, double targetTop, double fallbackLeft, double fallbackTop)
        {
            dynamic range = rangeObject;
            var currentLeft = SafeDynamicDouble(() => range.LeftX);
            var currentTop = SafeDynamicDouble(() => range.TopY);
            if (Math.Abs(currentLeft) < 0.0001 && Math.Abs(currentTop) < 0.0001)
            {
                currentLeft = fallbackLeft;
                currentTop = fallbackTop;
            }

            range.Move(targetLeft - currentLeft, targetTop - currentTop);
        }

        private static int EstimateLayoutPages(BatchLayoutOptions options, double templateWidth, double templateHeight, double pageWidth, double pageHeight)
        {
            if (options.Rows.Count == 0)
            {
                return 0;
            }

            if (!options.AutoPage)
            {
                return 1;
            }

            var columnsPerPage = CalculateColumnsPerPage(options, templateWidth, pageWidth);
            var rowsPerPage = CalculateRowsPerPage(options, templateHeight, pageHeight);
            var itemsPerPage = Math.Max(1, columnsPerPage * rowsPerPage);
            var contentPages = Math.Max(1, (int)Math.Ceiling(options.Rows.Count / (double)itemsPerPage));
            return Math.Max(1, options.AutoPageStartPage - 1 + contentPages);
        }

        private static int CalculateColumnsPerPage(BatchLayoutOptions options, double templateWidth, double pageWidth)
        {
            return Math.Max(1, options.PerRow);
        }

        private static int CalculateRowsPerPage(BatchLayoutOptions options, double templateHeight, double pageHeight)
        {
            if (pageHeight <= options.PageMargin * 2 || templateHeight <= 0)
            {
                return 1;
            }

            return Math.Max(1, (int)Math.Floor((pageHeight - options.PageMargin * 2 + options.VerticalSpacing) / (templateHeight + options.VerticalSpacing)));
        }

        private Page? ResolveBatchLayoutPage(int pageNumber)
        {
            Document? document = null;
            Pages? pages = null;

            try
            {
                document = _application.ActiveDocument;
                if (document == null || pageNumber < 1)
                {
                    return _application.ActivePage;
                }

                pages = document.Pages;
                var page = TryGetBatchLayoutPage(pages, pageNumber);
                if (page == null)
                {
                    page = EnsureBatchLayoutPage(document, pageNumber, ref pages);
                }

                page?.Activate();
                return page;
            }
            catch (Exception ex)
            {
                _logger.Warn("Resolve batch layout start page failed; using active page: " + ex.Message);
                return _application.ActivePage;
            }
            finally
            {
                ReleaseComObject(pages);
                ReleaseComObject(document);
            }
        }

        private Page? EnsureBatchLayoutPage(Document document, int pageNumber, ref Pages? pages)
        {
            var pageCount = pages == null ? 0 : SafeInt(() => pages.Count);
            var addCount = pageCount > 0 ? Math.Max(0, pageNumber - pageCount) : Math.Max(0, pageNumber - 1);
            if (addCount == 0)
            {
                addCount = 1;
            }

            for (var attempt = 0; attempt < addCount + 2; attempt++)
            {
                TryAddBatchLayoutPage(document);
                ReleaseComObject(pages);
                pages = SafeObject(() => document.Pages) as Pages;
                if (pages == null)
                {
                    return null;
                }

                var page = TryGetBatchLayoutPage(pages, pageNumber);
                if (page != null)
                {
                    return page;
                }
            }

            return null;
        }

        private void TryAddBatchLayoutPage(Document document)
        {
            object? result = null;
            try
            {
                result = SafeObject(() => ((dynamic)document).AddPages(1));
                return;
            }
            catch (Exception ex)
            {
                _logger.Warn("Batch layout document.AddPages failed: " + ex.Message);
            }
            finally
            {
                ReleaseComObject(result);
            }

            result = null;
            try
            {
                result = SafeObject(() => ((dynamic)document).InsertPages(1));
            }
            catch (Exception ex)
            {
                _logger.Warn("Batch layout document.InsertPages failed: " + ex.Message);
            }
            finally
            {
                ReleaseComObject(result);
            }
        }

        private static Page? TryGetBatchLayoutPage(Pages pages, int pageNumber)
        {
            if (pageNumber < 1)
            {
                return null;
            }

            var page = SafeObject(() => pages[pageNumber]) as Page;
            if (page != null)
            {
                return page;
            }

            return SafeObject(() => ((dynamic)pages).Item(pageNumber)) as Page;
        }

        private static void ActivateBatchLayoutPage(Page? page)
        {
            if (page == null)
            {
                return;
            }

            try
            {
                page.Activate();
            }
            catch
            {
            }
        }

        private void MoveRangeToPageLayer(object rangeObject, Page? page)
        {
            if (page == null)
            {
                return;
            }

            object? layer = null;
            try
            {
                ActivateBatchLayoutPage(page);
                layer = ResolveBatchLayoutPageLayer(page);
                if (layer != null)
                {
                    TryActivateLayer(layer);
                    ((dynamic)rangeObject).MoveToLayer(layer);
                }
            }
            catch (Exception ex)
            {
                _logger.Warn("Batch layout could not move duplicated range to target page layer: " + ex.Message);
            }
            finally
            {
                ReleaseComObject(layer);
            }
        }

        private object? ResolveBatchLayoutPageLayer(Page page)
        {
            dynamic dynamicPage = page;
            var activeLayer = SafeObject(() => dynamicPage.ActiveLayer);
            if (activeLayer != null)
            {
                return activeLayer;
            }

            dynamic? layers = null;
            try
            {
                layers = SafeObject(() => dynamicPage.Layers);
                if (layers == null)
                {
                    return null;
                }

                var layer = SafeObject(() => layers.Item(1));
                if (layer != null)
                {
                    return layer;
                }

                return SafeObject(() => layers[1]);
            }
            finally
            {
                ReleaseComObject(layers);
            }
        }

        private static void TryActivateLayer(object layerObject)
        {
            try
            {
                ((dynamic)layerObject).Activate();
            }
            catch
            {
            }
        }

        private void ApplyBatchLayoutBindings(
            ShapeRange range,
            IDictionary<string, string> row,
            IReadOnlyList<BatchLayoutBinding> bindings,
            IReadOnlyList<BatchLayoutTextPlaceholder> textPlaceholders,
            IReadOnlyList<BatchLayoutImagePlaceholder> imagePlaceholders,
            string imageFit,
            CancellationToken token)
        {
            if (bindings.Count == 0 || row.Count == 0)
            {
                return;
            }

            dynamic dynamicRange = range;
            var rangeLeft = SafeDynamicDouble(() => dynamicRange.LeftX);
            var rangeTop = SafeDynamicDouble(() => dynamicRange.TopY);
            var imageBindingFields = bindings
                .Where(binding => string.Equals(binding.TargetType, "image", StringComparison.OrdinalIgnoreCase))
                .Select(binding => binding.Field)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();
            var appliedImageFields = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var field in imageBindingFields)
            {
                var path = NormalizeImagePath(row.TryGetValue(field, out var rawPath) ? rawPath : null);
                if (string.IsNullOrWhiteSpace(path))
                {
                    _logger.Warn("Batch layout image field has no path in row: field='" + field + "'.");
                }
                else if (!File.Exists(path))
                {
                    _logger.Warn("Batch layout image path not found for field '" + field + "': " + path);
                }
            }

            ForEachShape(range, token, shape =>
            {
                var type = SafeInt(() => (int)shape.Type);
                if (type != 6)
                {
                    ApplyBatchLayoutImageBindings(range, shape, row, bindings, imagePlaceholders, rangeLeft, rangeTop, imageFit, appliedImageFields);
                    return;
                }

                ReplaceTextPlaceholders(shape, row, bindings, textPlaceholders, rangeLeft, rangeTop);
                ApplyBatchLayoutImageBindings(range, shape, row, bindings, imagePlaceholders, rangeLeft, rangeTop, imageFit, appliedImageFields);
            });

            foreach (var field in imageBindingFields)
            {
                if (!appliedImageFields.Contains(field))
                {
                    _logger.Warn("Batch layout image placeholder was not matched in duplicated template: field='" + field + "'.");
                }
            }
        }

        private void TryGroupBatchLayoutRange(ShapeRange range)
        {
            if (SafeInt(() => range.Count) <= 1)
            {
                return;
            }

            Shape? group = null;
            try
            {
                group = range.Group();
            }
            catch (Exception ex)
            {
                _logger.Warn("Batch layout grouping failed: " + ex.Message);
            }
            finally
            {
                ReleaseComObject(group);
            }
        }

        private void MarkBatchLayoutTextPlaceholder(Shape shape, string marker)
        {
            dynamic dynamicShape = shape;
            object? text = null;
            object? story = null;

            try
            {
                text = SafeObject(() => dynamicShape.Text);
                if (text == null)
                {
                    return;
                }

                dynamic dynamicText = text;
                story = SafeObject(() => dynamicText.Story);
                if (story != null)
                {
                    ((dynamic)story).Text = marker;
                }
                else
                {
                    dynamicText.Contents = marker;
                }
            }
            catch (Exception ex)
            {
                _logger.Warn("Batch layout text placeholder bind skipped one shape: " + ex.Message);
            }
            finally
            {
                ReleaseComObject(story);
                ReleaseComObject(text);
            }
        }

        private void ReplaceTextPlaceholders(
            Shape shape,
            IDictionary<string, string> row,
            IReadOnlyList<BatchLayoutBinding> bindings,
            IReadOnlyList<BatchLayoutTextPlaceholder> textPlaceholders,
            double rangeLeft,
            double rangeTop)
        {
            dynamic dynamicShape = shape;
            object? text = null;
            object? story = null;

            try
            {
                text = SafeObject(() => dynamicShape.Text);
                if (text == null)
                {
                    return;
                }

                dynamic dynamicText = text;
                story = SafeObject(() => dynamicText.Story);
                var current = story != null
                    ? SafeString(() => ((dynamic)story).Text)
                    : SafeString(() => dynamicText.Contents);
                var next = ResolveBoundTextValue(shape, current, row, bindings, textPlaceholders, rangeLeft, rangeTop);
                if (next == null || next == current)
                {
                    return;
                }

                if (story != null)
                {
                    ((dynamic)story).Text = next;
                }
                else
                {
                    dynamicText.Contents = next;
                }
            }
            catch (Exception ex)
            {
                _logger.Warn("Batch layout text binding skipped one shape: " + ex.Message);
            }
            finally
            {
                ReleaseComObject(story);
                ReleaseComObject(text);
            }
        }

        private static string? ResolveBoundTextValue(
            object shapeObject,
            string current,
            IDictionary<string, string> row,
            IReadOnlyList<BatchLayoutBinding> bindings,
            IReadOnlyList<BatchLayoutTextPlaceholder> textPlaceholders,
            double rangeLeft,
            double rangeTop)
        {
            foreach (var binding in bindings)
            {
                if (!string.Equals(binding.TargetType, "text", StringComparison.OrdinalIgnoreCase)
                    || !row.TryGetValue(binding.Field, out var value))
                {
                    continue;
                }

                if (IsTextPlaceholderSnapshotMatch(shapeObject, binding.Field, textPlaceholders, rangeLeft, rangeTop))
                {
                    return value ?? string.Empty;
                }
            }

            if (string.IsNullOrEmpty(current))
            {
                return null;
            }

            var legacy = ReplaceBoundText(current, row, bindings);
            return legacy == current ? null : legacy;
        }

        private static string ReplaceBoundText(string current, IDictionary<string, string> row, IReadOnlyList<BatchLayoutBinding> bindings)
        {
            var next = current;
            foreach (var binding in bindings)
            {
                if (!string.Equals(binding.TargetType, "text", StringComparison.OrdinalIgnoreCase)
                    || !row.TryGetValue(binding.Field, out var value))
                {
                    continue;
                }

                next = next.Replace("{" + binding.Field + "}", value ?? string.Empty);
                if (string.Equals(next, binding.Field, StringComparison.Ordinal))
                {
                    next = value ?? string.Empty;
                }
            }

            return next;
        }

        private void ApplyBatchLayoutImageBindings(
            ShapeRange layoutRange,
            object placeholderObject,
            IDictionary<string, string> row,
            IReadOnlyList<BatchLayoutBinding> bindings,
            IReadOnlyList<BatchLayoutImagePlaceholder> imagePlaceholders,
            double rangeLeft,
            double rangeTop,
            string imageFit,
            ISet<string> appliedImageFields)
        {
            foreach (var binding in bindings)
            {
                var imagePath = NormalizeImagePath(row.TryGetValue(binding.Field, out var rawPath) ? rawPath : null);
                if (!string.Equals(binding.TargetType, "image", StringComparison.OrdinalIgnoreCase)
                    || string.IsNullOrWhiteSpace(imagePath))
                {
                    continue;
                }

                if (!File.Exists(imagePath))
                {
                    _logger.Warn("Batch layout image path not found for field '" + binding.Field + "': " + imagePath);
                    continue;
                }

                if (!IsImagePlaceholder(placeholderObject, binding.Field)
                    && !IsImagePlaceholderSnapshotMatch(placeholderObject, binding.Field, imagePlaceholders, rangeLeft, rangeTop))
                {
                    continue;
                }

                BatchLayoutImageImportResult? importResult = null;
                try
                {
                    importResult = ImportImageIntoPlaceholder(imagePath, placeholderObject, imageFit);
                    if (importResult == null || !importResult.Success)
                    {
                        _logger.Warn("Batch layout image import did not produce a shape for field '" + binding.Field + "': " + imagePath);
                    }
                    else
                    {
                        if (importResult.ShapeToAdd != null)
                        {
                            TryAddImportedObjectToLayoutRange(layoutRange, importResult.ShapeToAdd);
                        }

                        _logger.Info(
                            "Batch layout image imported for field '" + binding.Field + "': "
                            + Path.GetFileName(imagePath)
                            + (importResult.UsedPowerClip ? " (PowerClip)" : string.Empty));
                        appliedImageFields.Add(binding.Field);
                    }
                }
                finally
                {
                    ReleaseComObject(importResult?.ShapeToAdd);
                }

                return;
            }
        }

        private IReadOnlyList<BatchLayoutTextPlaceholder> CreateBatchLayoutTextPlaceholders(
            ShapeRange templateRange,
            IReadOnlyList<BatchLayoutBinding> bindings,
            double templateLeft,
            double templateTop,
            CancellationToken token)
        {
            var placeholders = new List<BatchLayoutTextPlaceholder>();
            foreach (var binding in bindings)
            {
                if (!string.Equals(binding.TargetType, "text", StringComparison.OrdinalIgnoreCase)
                    || binding.ShapeIds.Count == 0)
                {
                    continue;
                }

                foreach (var shapeId in binding.ShapeIds)
                {
                    token.ThrowIfCancellationRequested();
                    Shape? shape = null;

                    try
                    {
                        shape = FindShapeByStaticId(shapeId);
                        if (shape == null)
                        {
                            _logger.Warn("Batch layout text placeholder shape not found: field='" + binding.Field + "', shapeId=" + shapeId);
                            continue;
                        }

                        placeholders.Add(CreateBatchLayoutTextPlaceholder(binding.Field, shape, templateLeft, templateTop));
                    }
                    finally
                    {
                        ReleaseComObject(shape);
                    }
                }
            }

            return placeholders;
        }

        private static BatchLayoutTextPlaceholder CreateBatchLayoutTextPlaceholder(
            string field,
            Shape shape,
            double templateLeft,
            double templateTop)
        {
            return new BatchLayoutTextPlaceholder(
                field,
                SafeDouble(() => shape.LeftX) - templateLeft,
                SafeDouble(() => shape.TopY) - templateTop,
                SafeDouble(() => shape.SizeWidth),
                SafeDouble(() => shape.SizeHeight));
        }

        private static string NormalizeImagePath(string? path)
        {
            if (string.IsNullOrWhiteSpace(path))
            {
                return string.Empty;
            }

            var value = System.Environment.ExpandEnvironmentVariables((path ?? string.Empty).Trim().Trim('"', '\''));
            if (Uri.TryCreate(value, UriKind.Absolute, out var uri) && uri.IsFile)
            {
                return uri.LocalPath;
            }

            return value;
        }

        private IReadOnlyList<BatchLayoutImagePlaceholder> CreateBatchLayoutImagePlaceholders(
            ShapeRange templateRange,
            IReadOnlyList<BatchLayoutBinding> bindings,
            double templateLeft,
            double templateTop,
            CancellationToken token)
        {
            var placeholders = new List<BatchLayoutImagePlaceholder>();
            var imageBindings = new List<BatchLayoutBinding>();
            foreach (var binding in bindings)
            {
                if (string.Equals(binding.TargetType, "image", StringComparison.OrdinalIgnoreCase)
                    && binding.ShapeIds.Count > 0)
                {
                    imageBindings.Add(binding);
                }
            }

            if (imageBindings.Count == 0)
            {
                return placeholders;
            }

            var resolvedShapeIds = new HashSet<int>();
            foreach (var binding in imageBindings)
            {
                foreach (var shapeId in binding.ShapeIds)
                {
                    token.ThrowIfCancellationRequested();
                    Shape? shape = null;

                    try
                    {
                        shape = FindShapeByStaticId(shapeId);
                        if (shape == null)
                        {
                            _logger.Warn("Batch layout image placeholder shape not found: field='" + binding.Field + "', shapeId=" + shapeId);
                            continue;
                        }

                        placeholders.Add(CreateBatchLayoutImagePlaceholder(
                            binding.Field,
                            shape,
                            SafeInt(() => (int)shape.Type),
                            templateLeft,
                            templateTop));
                        resolvedShapeIds.Add(shapeId);
                    }
                    finally
                    {
                        ReleaseComObject(shape);
                    }
                }
            }

            ForEachBatchLayoutShape(templateRange, token, shape =>
            {
                var shapeId = SafeInt(() => shape.StaticID);
                if (shapeId == 0 || resolvedShapeIds.Contains(shapeId))
                {
                    return;
                }

                foreach (var binding in imageBindings)
                {
                    if (!ContainsShapeId(binding.ShapeIds, shapeId)
                        && !IsImagePlaceholder(shape, binding.Field))
                    {
                        continue;
                    }

                    var placeholder = CreateBatchLayoutImagePlaceholder(
                        binding.Field,
                        shape,
                        SafeInt(() => (int)shape.Type),
                        templateLeft,
                        templateTop);
                    if (ContainsEquivalentImagePlaceholder(placeholders, placeholder))
                    {
                        continue;
                    }

                    _logger.Info(
                        "Batch layout image placeholder captured: field='" + binding.Field
                        + "', shapeId=" + shapeId
                        + ", left=" + placeholder.RelativeLeft.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture)
                        + ", top=" + placeholder.RelativeTop.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture)
                        + ", width=" + placeholder.Width.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture)
                        + ", height=" + placeholder.Height.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture));
                    placeholders.Add(placeholder);
                    resolvedShapeIds.Add(shapeId);
                }
            });

            _logger.Info("Batch layout image placeholder direct snapshot count=" + resolvedShapeIds.Count);
            return placeholders;
        }

        private static bool ContainsEquivalentImagePlaceholder(
            IReadOnlyList<BatchLayoutImagePlaceholder> placeholders,
            BatchLayoutImagePlaceholder candidate)
        {
            foreach (var placeholder in placeholders)
            {
                if (string.Equals(placeholder.Field, candidate.Field, StringComparison.OrdinalIgnoreCase)
                    && IsNear(placeholder.RelativeLeft, candidate.RelativeLeft)
                    && IsNear(placeholder.RelativeTop, candidate.RelativeTop)
                    && IsNear(placeholder.Width, candidate.Width)
                    && IsNear(placeholder.Height, candidate.Height))
                {
                    return true;
                }
            }

            return false;
        }

        private static BatchLayoutImagePlaceholder CreateBatchLayoutImagePlaceholder(
            string field,
            Shape shape,
            int shapeType,
            double templateLeft,
            double templateTop)
        {
            return new BatchLayoutImagePlaceholder(
                field,
                shapeType,
                SafeDouble(() => shape.LeftX) - templateLeft,
                SafeDouble(() => shape.TopY) - templateTop,
                SafeDouble(() => shape.SizeWidth),
                SafeDouble(() => shape.SizeHeight));
        }

        private static bool ContainsShapeId(IReadOnlyList<int> shapeIds, int shapeId)
        {
            for (var index = 0; index < shapeIds.Count; index++)
            {
                if (shapeIds[index] == shapeId)
                {
                    return true;
                }
            }

            return false;
        }

        private static bool IsImagePlaceholderSnapshotMatch(
            object shapeObject,
            string field,
            IReadOnlyList<BatchLayoutImagePlaceholder> imagePlaceholders,
            double rangeLeft,
            double rangeTop)
        {
            if (imagePlaceholders.Count == 0)
            {
                return false;
            }

            var relativeLeft = SafeDynamicDouble(() => ((dynamic)shapeObject).LeftX) - rangeLeft;
            var relativeTop = SafeDynamicDouble(() => ((dynamic)shapeObject).TopY) - rangeTop;
            var width = SafeDynamicDouble(() => ((dynamic)shapeObject).SizeWidth);
            var height = SafeDynamicDouble(() => ((dynamic)shapeObject).SizeHeight);

            foreach (var placeholder in imagePlaceholders)
            {
                if (!string.Equals(placeholder.Field, field, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                if (IsNear(relativeLeft, placeholder.RelativeLeft)
                    && IsNear(relativeTop, placeholder.RelativeTop)
                    && IsNear(width, placeholder.Width)
                    && IsNear(height, placeholder.Height))
                {
                    return true;
                }
            }

            return false;
        }

        private static bool IsTextPlaceholderSnapshotMatch(
            object shapeObject,
            string field,
            IReadOnlyList<BatchLayoutTextPlaceholder> textPlaceholders,
            double rangeLeft,
            double rangeTop)
        {
            if (textPlaceholders.Count == 0)
            {
                return false;
            }

            var relativeLeft = SafeDynamicDouble(() => ((dynamic)shapeObject).LeftX) - rangeLeft;
            var relativeTop = SafeDynamicDouble(() => ((dynamic)shapeObject).TopY) - rangeTop;
            var width = SafeDynamicDouble(() => ((dynamic)shapeObject).SizeWidth);
            var height = SafeDynamicDouble(() => ((dynamic)shapeObject).SizeHeight);

            foreach (var placeholder in textPlaceholders)
            {
                if (!string.Equals(placeholder.Field, field, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                if (IsNear(relativeLeft, placeholder.RelativeLeft)
                    && IsNear(relativeTop, placeholder.RelativeTop)
                    && IsNear(width, placeholder.Width)
                    && IsNear(height, placeholder.Height))
                {
                    return true;
                }
            }

            return false;
        }

        private static bool IsNear(double actual, double expected)
        {
            var tolerance = Math.Max(0.5, Math.Abs(expected) * 0.01);
            return Math.Abs(actual - expected) <= tolerance;
        }

        private static bool IsImagePlaceholder(object shapeObject, string field)
        {
            dynamic shape = shapeObject;
            var name = SafeString(() => shape.Name);
            if (string.Equals(name, field, StringComparison.OrdinalIgnoreCase)
                || string.Equals(name, "{" + field + "}", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            var text = SafeObject(() => shape.Text);
            if (text == null)
            {
                return false;
            }

            try
            {
                dynamic dynamicText = text;
                var contents = SafeString(() => dynamicText.Contents);
                return contents.Contains("{" + field + "}") || string.Equals(contents.Trim(), field, StringComparison.OrdinalIgnoreCase);
            }
            finally
            {
                ReleaseComObject(text);
            }
        }

        private BatchLayoutImageImportResult? ImportImageIntoPlaceholder(string imagePath, object placeholderObject, string imageFit)
        {
            object? page = null;
            object? layer = null;
            object? imported = null;
            string? optimizedImagePath = null;

            try
            {
                dynamic placeholder = placeholderObject;
                layer = SafeObject(() => placeholder.Layer);
                page = SafeObject(() => placeholder.Layer.Page) ?? _application.ActivePage;
                if (layer == null)
                {
                    layer = page is Page typedPage
                        ? ResolveBatchLayoutPageLayer(typedPage)
                        : SafeObject(() => ((dynamic)page).ActiveLayer);
                    if (layer == null)
                    {
                        return null;
                    }
                }

                TryActivateLayer(layer);
                optimizedImagePath = PrepareBatchLayoutImportImage(imagePath, placeholderObject);
                imported = ImportImageWithFallback(layer, optimizedImagePath ?? imagePath);
                if (imported == null)
                {
                    return null;
                }

                TryMoveImportedImageToLayer(imported, layer);
                FitImportedRangeToPlaceholder(imported, placeholderObject, imageFit);
                if (TryPutImageIntoPowerClip(imported, placeholderObject))
                {
                    ReleaseComObject(imported);
                    imported = null;
                    return BatchLayoutImageImportResult.PowerClip();
                }

                _logger.Warn("Batch layout image PowerClip fallback used; placeholder will be replaced.");
                TryDeleteShape(placeholderObject);
                var result = imported;
                imported = null;
                return BatchLayoutImageImportResult.Replacement(result);
            }
            catch (Exception ex)
            {
                _logger.Warn("Batch layout image binding skipped: " + ex.Message);
                return null;
            }
            finally
            {
                ReleaseComObject(imported);
                ReleaseComObject(layer);
                ReleaseComObject(page);
                TryDeleteOptimizedImage(optimizedImagePath, imagePath);
            }
        }

        private void TryAddImportedObjectToLayoutRange(ShapeRange layoutRange, object importedObject)
        {
            try
            {
                if (importedObject is Shape shape)
                {
                    layoutRange.Add(shape);
                    return;
                }

                ForEachShape((ShapeRange)importedObject, CancellationToken.None, shapeObject => layoutRange.Add(shapeObject));
            }
            catch (Exception ex)
            {
                _logger.Warn("Batch layout imported image could not be added to layout group: " + ex.Message);
            }
        }

        private void TryAddGeneratedShapeToRange(ShapeRange range, object shape)
        {
            try
            {
                dynamic dynamicRange = range;
                dynamic dynamicShape = shape;
                dynamicRange.Add(dynamicShape);
            }
            catch (Exception ex)
            {
                _logger.Warn("Generated OCR text could not be added to selection: " + ex.Message);
            }
        }

        private void TrySelectGeneratedShapes(ShapeRange? range)
        {
            if (range == null || SafeInt(() => range.Count) == 0)
            {
                return;
            }

            try
            {
                range.CreateSelection();
            }
            catch (Exception ex)
            {
                _logger.Warn("Generated OCR text selection failed: " + ex.Message);
            }
        }

        private void TryMoveImportedImageToLayer(object importedObject, object layerObject)
        {
            try
            {
                ((dynamic)importedObject).MoveToLayer(layerObject);
            }
            catch (Exception ex)
            {
                _logger.Warn("Batch layout imported image could not be moved to placeholder layer: " + ex.Message);
            }
        }

        private object? ImportImageWithFallback(object layerObject, string imagePath)
        {
            var imported = TryImportImage(layerObject, imagePath, logFailure: true);
            if (imported != null)
            {
                return imported;
            }

            string? tempPath = null;
            try
            {
                var extension = Path.GetExtension(imagePath);
                if (string.IsNullOrWhiteSpace(extension))
                {
                    extension = ".img";
                }

                var tempDirectory = Path.Combine(Path.GetTempPath(), "Moyu.Cdr", "BatchLayoutImages");
                Directory.CreateDirectory(tempDirectory);
                tempPath = Path.Combine(tempDirectory, Guid.NewGuid().ToString("N") + extension);
                File.Copy(imagePath, tempPath, true);
                return TryImportImage(layerObject, tempPath, logFailure: true);
            }
            catch (Exception ex)
            {
                _logger.Warn("Batch layout image import temp path fallback failed: " + ex.Message);
                return null;
            }
            finally
            {
                if (!string.IsNullOrWhiteSpace(tempPath))
                {
                    TryDeleteTempFile(tempPath!);
                }
            }
        }

        private object? TryImportImage(object layerObject, string imagePath, bool logFailure)
        {
            object? importOptions = null;
            object? importFilter = null;

            try
            {
                var beforeShapeIds = CaptureLayerShapeIds(layerObject);
                importOptions = CreateImageImportOptions();
                importFilter = SafeObject(() => ((dynamic)layerObject).ImportEx(imagePath, MapImportFilter(imagePath), importOptions));
                if (importFilter == null)
                {
                    if (logFailure)
                    {
                        _logger.Warn("Batch layout image ImportEx returned no filter: " + imagePath);
                    }

                    return null;
                }

                return FinishImageImport(importFilter, layerObject, beforeShapeIds);
            }
            catch (Exception ex)
            {
                if (logFailure)
                {
                    _logger.Warn("Batch layout image ImportEx failed: " + ex.Message);
                }

                return null;
            }
            finally
            {
                ReleaseComObject(importFilter);
                ReleaseComObject(importOptions);
            }
        }

        private string PrepareBatchLayoutImportImage(string imagePath, object placeholderObject)
        {
            try
            {
                var boxWidthMm = Math.Max(1, SafeDynamicDouble(() => ((dynamic)placeholderObject).SizeWidth));
                var boxHeightMm = Math.Max(1, SafeDynamicDouble(() => ((dynamic)placeholderObject).SizeHeight));
                return CreateOptimizedBatchLayoutImage(imagePath, boxWidthMm, boxHeightMm, _logger);
            }
            catch (Exception ex)
            {
                _logger.Warn("Batch layout image optimization skipped: " + ex.Message);
                return imagePath;
            }
        }

        private static string CreateOptimizedBatchLayoutImage(string imagePath, double boxWidthMm, double boxHeightMm, ILogger logger)
        {
            const double targetDpi = 300;
            const int maxPixelEdge = 1800;
            const int minPixelEdge = 96;
            const double upscaleTolerance = 1.15;

            using (var source = System.Drawing.Image.FromFile(imagePath))
            {
                var targetWidth = Math.Min(maxPixelEdge, Math.Max(minPixelEdge, (int)Math.Ceiling(boxWidthMm / 25.4 * targetDpi)));
                var targetHeight = Math.Min(maxPixelEdge, Math.Max(minPixelEdge, (int)Math.Ceiling(boxHeightMm / 25.4 * targetDpi)));
                var scale = Math.Min((double)targetWidth / source.Width, (double)targetHeight / source.Height);
                if (scale >= 1 / upscaleTolerance)
                {
                    return imagePath;
                }

                var width = Math.Max(1, (int)Math.Round(source.Width * scale));
                var height = Math.Max(1, (int)Math.Round(source.Height * scale));
                var tempDirectory = Path.Combine(Path.GetTempPath(), "Moyu.Cdr", "BatchLayoutImages");
                Directory.CreateDirectory(tempDirectory);
                var preserveAlpha = System.Drawing.Image.IsAlphaPixelFormat(source.PixelFormat);
                var tempPath = Path.Combine(tempDirectory, Guid.NewGuid().ToString("N") + (preserveAlpha ? ".png" : ".jpg"));

                using (var bitmap = new Bitmap(width, height, preserveAlpha ? PixelFormat.Format32bppArgb : PixelFormat.Format24bppRgb))
                {
                    bitmap.SetResolution((float)targetDpi, (float)targetDpi);
                    using (var graphics = Graphics.FromImage(bitmap))
                    {
                        graphics.CompositingMode = CompositingMode.SourceCopy;
                        graphics.CompositingQuality = CompositingQuality.HighQuality;
                        graphics.InterpolationMode = InterpolationMode.HighQualityBicubic;
                        graphics.SmoothingMode = SmoothingMode.HighQuality;
                        graphics.PixelOffsetMode = PixelOffsetMode.HighQuality;
                        graphics.DrawImage(source, 0, 0, width, height);
                    }

                    if (preserveAlpha)
                    {
                        bitmap.Save(tempPath, ImageFormat.Png);
                    }
                    else
                    {
                        SaveJpeg(bitmap, tempPath, 88L);
                    }
                }

                logger.Info(
                    "Batch layout image optimized: "
                    + Path.GetFileName(imagePath)
                    + " " + source.Width + "x" + source.Height
                    + " -> " + width + "x" + height);
                return tempPath;
            }
        }

        private static void SaveJpeg(System.Drawing.Image image, string path, long quality)
        {
            var codec = ImageCodecInfo.GetImageEncoders().FirstOrDefault(item => string.Equals(item.MimeType, "image/jpeg", StringComparison.OrdinalIgnoreCase));
            if (codec == null)
            {
                image.Save(path, ImageFormat.Jpeg);
                return;
            }

            using (var parameters = new EncoderParameters(1))
            {
                parameters.Param[0] = new EncoderParameter(Encoder.Quality, quality);
                image.Save(path, codec, parameters);
            }
        }

        private static void TryDeleteOptimizedImage(string? optimizedImagePath, string originalImagePath)
        {
            if (string.IsNullOrWhiteSpace(optimizedImagePath)
                || string.Equals(optimizedImagePath, originalImagePath, StringComparison.OrdinalIgnoreCase))
            {
                return;
            }

            TryDeleteTempFile(optimizedImagePath!);
        }

        private object? CreateImageImportOptions()
        {
            var options = SafeObject(() => _application.CreateStructImportOptions());
            if (options == null)
            {
                return null;
            }

            try
            {
                dynamic dynamicOptions = options;
                dynamicOptions.Mode = 0;
                dynamicOptions.LinkBitmapExternally = false;
                dynamicOptions.CombineMultilayerBitmaps = true;
                dynamicOptions.MaintainLayers = false;
            }
            catch (Exception ex)
            {
                _logger.Warn("Batch layout image import options setup skipped: " + ex.Message);
            }

            return options;
        }

        private static cdrFilter MapImportFilter(string imagePath)
        {
            switch ((Path.GetExtension(imagePath) ?? string.Empty).TrimStart('.').ToUpperInvariant())
            {
                case "PNG":
                    return cdrFilter.cdrPNG;
                case "JPG":
                case "JPEG":
                    return cdrFilter.cdrJPEG;
                case "TIF":
                case "TIFF":
                    return cdrFilter.cdrTIFF;
                case "WEBP":
                    return cdrFilter.cdrWEBP;
                case "BMP":
                    return cdrFilter.cdrBMP;
                default:
                    return cdrFilter.cdrAutoSense;
            }
        }

        private object? FinishImageImport(object? importObject, object layerObject, ISet<int> beforeShapeIds)
        {
            if (importObject == null)
            {
                return null;
            }

            try
            {
                ((dynamic)importObject).Finish();
                var importedShape = FindNewShapeOnLayer(layerObject, beforeShapeIds);
                if (importedShape != null)
                {
                    return importedShape;
                }

                var activeSelection = SafeObject(() => _application.ActiveSelectionRange);
                if (activeSelection != null && SafeDynamicInt(() => ((dynamic)activeSelection).Count) > 0)
                {
                    return activeSelection;
                }
            }
            catch (Exception ex)
            {
                _logger.Warn("Batch layout image import finish skipped: " + ex.Message);
            }

            return null;
        }

        private static ISet<int> CaptureLayerShapeIds(object layerObject)
        {
            var result = new HashSet<int>();
            var shapes = SafeObject(() => ((dynamic)layerObject).Shapes);
            if (shapes == null)
            {
                return result;
            }

            try
            {
                if (shapes is System.Collections.IEnumerable enumerable)
                {
                    foreach (object item in enumerable)
                    {
                        try
                        {
                            var shapeId = SafeDynamicInt(() => ((dynamic)item).StaticID);
                            if (shapeId > 0)
                            {
                                result.Add(shapeId);
                            }
                        }
                        finally
                        {
                            ReleaseComObject(item);
                        }
                    }
                }
            }
            finally
            {
                ReleaseComObject(shapes);
            }

            return result;
        }

        private static object? FindNewShapeOnLayer(object layerObject, ISet<int> beforeShapeIds)
        {
            var shapes = SafeObject(() => ((dynamic)layerObject).Shapes);
            if (shapes == null)
            {
                return null;
            }

            try
            {
                if (shapes is System.Collections.IEnumerable enumerable)
                {
                    foreach (object item in enumerable)
                    {
                        var shapeId = SafeDynamicInt(() => ((dynamic)item).StaticID);
                        if (shapeId > 0 && !beforeShapeIds.Contains(shapeId))
                        {
                            return item;
                        }

                        ReleaseComObject(item);
                    }

                    return null;
                }

                dynamic collection = shapes;
                var count = SafeDynamicInt(() => collection.Count);
                for (var index = 1; index <= count; index++)
                {
                    object? item = null;
                    try
                    {
                        item = collection.Item(index);
                        if (item == null)
                        {
                            continue;
                        }

                        var shapeId = SafeDynamicInt(() => ((dynamic)item).StaticID);
                        if (shapeId > 0 && !beforeShapeIds.Contains(shapeId))
                        {
                            var found = item;
                            item = null;
                            return found;
                        }
                    }
                    finally
                    {
                        ReleaseComObject(item);
                    }
                }

                return null;
            }
            finally
            {
                ReleaseComObject(shapes);
            }
        }

        private static void TryDeleteTempFile(string path)
        {
            try
            {
                if (File.Exists(path))
                {
                    File.Delete(path);
                }
            }
            catch
            {
            }
        }

        private static void FitImportedRangeToPlaceholder(object importedObject, object placeholderObject, string imageFit)
        {
            dynamic imported = importedObject;
            dynamic placeholder = placeholderObject;
            var boxWidth = Math.Max(0.001, SafeDynamicDouble(() => placeholder.SizeWidth));
            var boxHeight = Math.Max(0.001, SafeDynamicDouble(() => placeholder.SizeHeight));
            var imageWidth = Math.Max(0.001, SafeDynamicDouble(() => imported.SizeWidth));
            var imageHeight = Math.Max(0.001, SafeDynamicDouble(() => imported.SizeHeight));
            var mode = imageFit ?? "fill";
            if (string.Equals(mode, "center", StringComparison.OrdinalIgnoreCase))
            {
                imported.SizeWidth = imageWidth;
                imported.SizeHeight = imageHeight;
            }
            else if (string.Equals(mode, "stretch", StringComparison.OrdinalIgnoreCase))
            {
                imported.SizeWidth = boxWidth;
                imported.SizeHeight = boxHeight;
            }
            else
            {
                var fitScale = string.Equals(mode, "fit", StringComparison.OrdinalIgnoreCase)
                    || string.Equals(mode, "contain", StringComparison.OrdinalIgnoreCase)
                    ? Math.Min(boxWidth / imageWidth, boxHeight / imageHeight)
                    : Math.Max(boxWidth / imageWidth, boxHeight / imageHeight);
                imported.SizeWidth = imageWidth * fitScale;
                imported.SizeHeight = imageHeight * fitScale;
            }

            imported.CenterX = SafeDynamicDouble(() => placeholder.CenterX);
            imported.CenterY = SafeDynamicDouble(() => placeholder.CenterY);
        }

        private bool TryPutImageIntoPowerClip(object importedObject, object placeholderObject)
        {
            if (TryAddToPowerClip(importedObject, placeholderObject))
            {
                return true;
            }

            if (TryCallPowerClipMethod(importedObject, "PlaceInside", placeholderObject))
            {
                return true;
            }

            if (TryCallPowerClipMethod(importedObject, "AddToPowerClip", placeholderObject))
            {
                return true;
            }

            var powerClip = SafeObject(() => ((dynamic)placeholderObject).PowerClip);
            if (powerClip == null)
            {
                return false;
            }

            try
            {
                if (TryCallPowerClipMethod(powerClip, "Add", importedObject)
                    || TryCallPowerClipMethod(powerClip, "Insert", importedObject))
                {
                    return true;
                }
            }
            finally
            {
                ReleaseComObject(powerClip);
            }

            return false;
        }

        private bool TryAddToPowerClip(object importedObject, object placeholderObject)
        {
            try
            {
                ((dynamic)importedObject).AddToPowerClip(placeholderObject);
                return true;
            }
            catch (Exception ex)
            {
                _logger.Warn("Batch layout image AddToPowerClip skipped: " + ex.Message);
                return false;
            }
        }

        private bool TryCallPowerClipMethod(object targetObject, string methodName, object argument)
        {
            try
            {
                targetObject.GetType().InvokeMember(
                    methodName,
                    BindingFlags.InvokeMethod,
                    null,
                    targetObject,
                    new[] { argument },
                    CultureInfo.InvariantCulture);
                return true;
            }
            catch
            {
                return false;
            }
        }

        private void TryDeleteShape(object shapeObject)
        {
            try
            {
                ((dynamic)shapeObject).Delete();
            }
            catch (Exception ex)
            {
                _logger.Warn("Batch layout image placeholder could not be removed: " + ex.Message);
            }
        }

        private void ExportDocument(Document document, string filePath, string format, ToolRange range, BatchExportOptions options)
        {
            if (IsPdfFormat(format))
            {
                PublishPdfDocument(document, filePath, range);
                return;
            }

            StructExportOptions? exportOptions = null;
            StructPaletteOptions? paletteOptions = null;

            try
            {
                exportOptions = _application.CreateStructExportOptions();
                paletteOptions = _application.CreateStructPaletteOptions();
                ApplyExportOptions(exportOptions, paletteOptions, options);
                document.Export(filePath, MapExportFilter(format), MapExportRange(range), exportOptions, paletteOptions);
            }
            finally
            {
                ReleaseComObject(paletteOptions);
                ReleaseComObject(exportOptions);
            }
        }

        private static void ApplyExportOptions(object exportOptions, object paletteOptions, BatchExportOptions options)
        {
            var dpi = ResolveExportDpi(options);
            TrySetObjectProperty(exportOptions, "ResolutionX", dpi);
            TrySetObjectProperty(exportOptions, "ResolutionY", dpi);
            TrySetObjectProperty(exportOptions, "Transparent", options.TransparentBackground);
            TrySetObjectProperty(exportOptions, "UseColorProfile", options.IccProfile);
            TrySetObjectProperty(exportOptions, "ApplyICCProfile", options.IccProfile);
            TrySetObjectProperty(exportOptions, "OverprintBlack", options.OverprintBlack);
            TrySetObjectProperty(exportOptions, "Compression", options.LzwCompression ? 1 : 0);
            TrySetObjectProperty(exportOptions, "UseLZWCompression", options.LzwCompression);
            TrySetObjectProperty(exportOptions, "AntiAliasingType", options.SmoothEdges ? 1 : 0);
            TrySetObjectProperty(exportOptions, "ImageType", ResolveExportColorMode(options.ColorMode));
            TrySetObjectProperty(paletteOptions, "PaletteType", ResolveExportColorMode(options.ColorMode));
        }

        private static int ResolveExportDpi(BatchExportOptions options)
        {
            var baseDpi = ResolveBaseExportDpi(options);
            return Math.Max(1, (int)Math.Round(baseDpi * ResolveScaleFactor(options)));
        }

        private static int ResolveBaseExportDpi(BatchExportOptions options)
        {
            return options.Dpi.HasValue && options.Dpi.Value > 0 ? options.Dpi.Value : 300;
        }

        private static double ResolveScaleFactor(BatchExportOptions options)
        {
            if (options.ScaleFactor > 0)
            {
                return options.ScaleFactor;
            }

            return ParseScaleFactor(options.Scale, options.ScaleUnit);
        }

        private static double ParseScaleFactor(string? scale, string? scaleUnit)
        {
            var unit = (scaleUnit ?? "x").Trim() == "%" ? "%" : "x";
            var value = (scale ?? (unit == "%" ? "100" : "1")).Trim().TrimEnd('x', 'X').TrimEnd('%').Trim();
            if (!double.TryParse(value, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var parsed)
                || parsed <= 0
                || parsed > 99999)
            {
                parsed = unit == "%" ? 100 : 1;
            }

            return unit == "%" ? parsed / 100d : parsed;
        }

        private static int ResolveExportColorMode(string? colorMode)
        {
            switch ((colorMode ?? string.Empty).Trim().ToUpperInvariant())
            {
                case "CMYK":
                    return 5;
                case "GRAY":
                case "GREY":
                case "GRAYSCALE":
                    return 2;
                case "RGB":
                default:
                    return 4;
            }
        }

        private static void TrySetObjectProperty(object target, string propertyName, object value)
        {
            try
            {
                var property = target.GetType().GetProperty(propertyName);
                if (property != null && property.CanWrite)
                {
                    property.SetValue(target, value, null);
                }
            }
            catch
            {
            }
        }

        private static void PublishPdfDocument(Document document, string filePath, ToolRange range)
        {
            PDFVBASettings? pdfSettings = null;
            pdfExportRange? previousPublishRange = null;
            bool? previousUsePageBoundingBox = null;

            try
            {
                pdfSettings = document.PDFSettings;
                previousPublishRange = pdfSettings.PublishRange;
                previousUsePageBoundingBox = SafeBool(() => pdfSettings.UsePageBoundingBox);
                pdfSettings.PublishRange = MapPdfExportRange(range);
                pdfSettings.UsePageBoundingBox = true;
                document.PublishToPDF(filePath);
            }
            finally
            {
                RestorePdfSettings(pdfSettings, previousPublishRange, previousUsePageBoundingBox);
                ReleaseComObject(pdfSettings);
            }
        }

        private static void RestorePdfSettings(
            PDFVBASettings? pdfSettings,
            pdfExportRange? previousPublishRange,
            bool? previousUsePageBoundingBox)
        {
            if (pdfSettings == null)
            {
                return;
            }

            try
            {
                if (previousPublishRange.HasValue)
                {
                    pdfSettings.PublishRange = previousPublishRange.Value;
                }

                if (previousUsePageBoundingBox.HasValue)
                {
                    pdfSettings.UsePageBoundingBox = previousUsePageBoundingBox.Value;
                }
            }
            catch
            {
            }
        }

        private static bool IsPdfFormat(string format)
        {
            return string.Equals((format ?? string.Empty).Trim(), "PDF", StringComparison.OrdinalIgnoreCase);
        }

        private static cdrFilter MapExportFilter(string format)
        {
            switch ((format ?? string.Empty).Trim().ToUpperInvariant())
            {
                case "PNG":
                    return cdrFilter.cdrPNG;
                case "JPG":
                case "JPEG":
                    return cdrFilter.cdrJPEG;
                case "TIF":
                case "TIFF":
                    return cdrFilter.cdrTIFF;
                case "PSD":
                    return cdrFilter.cdrPSD;
                case "WEBP":
                    return cdrFilter.cdrWEBP;
                case "SVG":
                    return cdrFilter.cdrSVG;
                default:
                    return cdrFilter.cdrPNG;
            }
        }

        private static cdrExportRange MapExportRange(ToolRange range)
        {
            switch (range)
            {
                case ToolRange.Document:
                    return cdrExportRange.cdrAllPages;
                case ToolRange.CurrentPage:
                    return cdrExportRange.cdrCurrentPage;
                case ToolRange.Selection:
                default:
                    return cdrExportRange.cdrSelection;
            }
        }

        private static pdfExportRange MapPdfExportRange(ToolRange range)
        {
            switch (range)
            {
                case ToolRange.Document:
                    return pdfExportRange.pdfWholeDocument;
                case ToolRange.CurrentPage:
                    return pdfExportRange.pdfCurrentPage;
                case ToolRange.Selection:
                default:
                    return pdfExportRange.pdfSelection;
            }
        }

        private static string GetExportExtension(string format)
        {
            switch ((format ?? string.Empty).Trim().ToUpperInvariant())
            {
                case "JPG":
                case "JPEG":
                    return "jpg";
                case "TIF":
                case "TIFF":
                    return "tif";
                case "PNG":
                    return "png";
                case "WEBP":
                    return "webp";
                case "PSD":
                    return "psd";
                case "SVG":
                    return "svg";
                case "PDF":
                default:
                    return "pdf";
            }
        }

        private static string CreateSafeFileBaseName(string documentName, BatchExportOptions options, string targetSpec = "", int targetIndex = 1)
        {
            var parts = new List<string>();
            var hasExplicitSequence = HasSequenceNamingPart(options);
            AddNamingParts(parts, options, targetSpec, targetIndex);
            if (!hasExplicitSequence)
            {
                parts.Add(FormatBatchExportSequence(targetIndex));
            }

            var joiner = string.IsNullOrEmpty(options.Joiner) ? "_" : options.Joiner;
            return SanitizeFileName(string.Join(joiner, parts));
        }

        private static bool HasSequenceNamingPart(BatchExportOptions options)
        {
            return (options.NamingParts ?? Array.Empty<string>())
                .Any(part => string.Equals(part, "sequence", StringComparison.OrdinalIgnoreCase));
        }

        private static string FormatBatchExportSequence(int index)
        {
            return Math.Max(1, index).ToString("000", CultureInfo.InvariantCulture);
        }

        private static void AddNamingParts(ICollection<string> parts, BatchExportOptions options, string targetSpec, int targetIndex)
        {
            var namingParts = options.NamingParts ?? Array.Empty<string>();
            foreach (var part in namingParts)
            {
                var value = ResolveNamingPart(part, options, targetSpec, targetIndex);
                if (!string.IsNullOrWhiteSpace(value))
                {
                    parts.Add(value.Trim());
                }
            }
        }

        private static string ResolveNamingPart(string? part, BatchExportOptions options, string targetSpec, int targetIndex)
        {
            switch ((part ?? string.Empty).Trim().ToLowerInvariant())
            {
                case "customer":
                case "client":
                    return options.Customer;
                case "craft":
                    return options.Craft;
                case "spec":
                    return targetSpec;
                case "quantity":
                    return (options.Quantity + options.QuantityUnit).Trim();
                case "date":
                    return DateTime.Now.ToString("yyyyMMdd", CultureInfo.InvariantCulture);
                case "sequence":
                    return FormatBatchExportSequence(targetIndex);
                default:
                    return string.Empty;
            }
        }

        private static string ResolveCurrentExportSpec(Document document, ToolRange range, BatchExportOptions options)
        {
            if (range == ToolRange.Selection)
            {
                dynamic? selection = null;
                try
                {
                    selection = document.Application?.ActiveSelectionRange;
                    if (selection != null && SafeInt(() => ((dynamic)selection).Count) > 0)
                    {
                        return FormatSpecSizeForOptions(
                            SafeDynamicDouble(() => ((dynamic)selection).SizeWidth),
                            SafeDynamicDouble(() => ((dynamic)selection).SizeHeight),
                            options);
                    }
                }
                finally
                {
                    ReleaseComObject(selection);
                }
            }

            Page? page = null;
            try
            {
                page = document.ActivePage;
                return page == null
                    ? string.Empty
                    : FormatSpecSizeForOptions(SafeDouble(() => page.SizeWidth), SafeDouble(() => page.SizeHeight), options);
            }
            finally
            {
                ReleaseComObject(page);
            }
        }

        private static string FormatSpecSizeForOptions(double width, double height, BatchExportOptions options)
        {
            return FormatSpecSizeCore(width, height, options.Unit, ResolveScaleFactor(options), ResolveBaseExportDpi(options));
        }

        private static string FormatSpecSize(double width, double height, string? unit = "mm", double scaleFactor = 1)
        {
            return FormatSpecSizeCore(width, height, unit, scaleFactor, 300);
        }

        private static string FormatSpecSizeCore(double width, double height, string? unit, double scaleFactor, int baseDpi)
        {
            if (width <= 0 || height <= 0)
            {
                return string.Empty;
            }

            var factorScale = scaleFactor > 0 ? scaleFactor : 1;
            var normalizedUnit = NormalizeSpecUnit(unit);
            if (normalizedUnit == "px")
            {
                var dpi = baseDpi > 0 ? baseDpi : 300;
                return FormatSpecPixelNumber(width, factorScale, dpi)
                    + "x"
                    + FormatSpecPixelNumber(height, factorScale, dpi)
                    + normalizedUnit;
            }

            var factor = normalizedUnit == "m" ? 0.001 : normalizedUnit == "cm" ? 0.1 : 1;
            return (width * factor * factorScale).ToString("0.##", CultureInfo.InvariantCulture)
                + "x"
                + (height * factor * factorScale).ToString("0.##", CultureInfo.InvariantCulture)
                + normalizedUnit;
        }

        private static string FormatSpecPixelNumber(double millimeters, double scaleFactor, int dpi)
        {
            return Math.Max(1, (int)Math.Round(millimeters * scaleFactor * dpi / 25.4d))
                .ToString(CultureInfo.InvariantCulture);
        }

        private static string NormalizeSpecUnit(string? unit)
        {
            var normalized = (unit ?? "mm").Trim().ToLowerInvariant();
            return normalized == "cm" || normalized == "m" || normalized == "px" ? normalized : "mm";
        }

        private static string SanitizeFileName(string value)
        {
            var invalid = Path.GetInvalidFileNameChars();
            var chars = value.ToCharArray();
            for (var index = 0; index < chars.Length; index++)
            {
                if (Array.IndexOf(invalid, chars[index]) >= 0)
                {
                    chars[index] = '_';
                }
            }

            var result = new string(chars).Trim();
            return string.IsNullOrWhiteSpace(result) ? "Moyu.Cdr-Export" : result;
        }

        private int DeleteActivePageGuides(CancellationToken token)
        {
            Page? page = null;
            dynamic? guidelines = null;
            dynamic? guides = null;

            try
            {
                page = _application.ActivePage;
                if (page == null)
                {
                    return 0;
                }

                dynamic pageObject = page;
                var removed = 0;
                guidelines = SafeObject(() => pageObject.Guidelines);
                removed += DeleteCollectionItems(guidelines, token);

                guides = SafeObject(() => pageObject.Guides);
                removed += DeleteCollectionItems(guides, token);
                return removed;
            }
            finally
            {
                ReleaseComObject(guides);
                ReleaseComObject(guidelines);
                ReleaseComObject(page);
            }
        }

        private int DeleteHiddenEmptyLayers(CancellationToken token)
        {
            Document? document = null;
            dynamic? pages = null;
            var removed = 0;

            try
            {
                document = _application.ActiveDocument;
                if (document == null)
                {
                    return 0;
                }

                dynamic documentObject = document;
                pages = documentObject.Pages;
                foreach (object pageObject in pages)
                {
                    token.ThrowIfCancellationRequested();
                    dynamic? layers = null;

                    try
                    {
                        dynamic page = pageObject;
                        layers = page.Layers;
                        foreach (object layerObject in layers)
                        {
                            token.ThrowIfCancellationRequested();

                            try
                            {
                                dynamic layer = layerObject;
                                if (SafeDynamicBool(() => !layer.Visible) && IsLayerEmpty(layer))
                                {
                                    layer.Delete();
                                    removed++;
                                }
                            }
                            catch (Exception ex)
                            {
                                _logger.Warn("Hidden empty layer cleanup skipped: " + ex.Message);
                            }
                            finally
                            {
                                ReleaseComObject(layerObject);
                            }
                        }
                    }
                    finally
                    {
                        ReleaseComObject(layers);
                        ReleaseComObject(pageObject);
                    }
                }

                return removed;
            }
            finally
            {
                ReleaseComObject(pages);
                ReleaseComObject(document);
            }
        }

        private int DeleteEmptyTextShapes(CancellationToken token)
        {
            ShapeRange? range = null;
            var removed = 0;

            try
            {
                range = ResolveShapeRange(ToolRange.Document, null);
                if (range == null)
                {
                    return 0;
                }

                ForEachShape(range, token, shape =>
                {
                    if (!IsEmptyTextShape(shape))
                    {
                        return;
                    }

                    try
                    {
                        shape.Delete();
                        removed++;
                    }
                    catch (Exception ex)
                    {
                        _logger.Warn("Empty text cleanup skipped: " + ex.Message);
                    }
                });

                return removed;
            }
            finally
            {
                ReleaseComObject(range);
            }
        }

        private int DeleteCollectionItems(object? collectionObject, CancellationToken token)
        {
            if (collectionObject == null)
            {
                return 0;
            }

            dynamic collection = collectionObject;
            var removed = 0;
            foreach (object itemObject in collection)
            {
                token.ThrowIfCancellationRequested();

                try
                {
                    dynamic item = itemObject;
                    item.Delete();
                    removed++;
                }
                catch (Exception ex)
                {
                    _logger.Warn("Redundant collection item cleanup skipped: " + ex.Message);
                }
                finally
                {
                    ReleaseComObject(itemObject);
                }
            }

            return removed;
        }

        private static int CenterResolvedRange(ShapeRange range, Page page, string mode, CancellationToken token)
        {
            var centerX = SafeDouble(() => page.SizeWidth) / 2;
            var centerY = SafeDouble(() => page.SizeHeight) / 2;

            if (mode == "individual")
            {
                var count = 0;
                ForEachShape(range, token, shape =>
                {
                    shape.CenterX = centerX;
                    shape.CenterY = centerY;
                    count++;
                });

                return count;
            }

            range.CenterX = centerX;
            range.CenterY = centerY;
            return SafeInt(() => range.Count);
        }

        private static void ApplyNormalizeSize(Shape shape, NormalizeSizeOptions options)
        {
            if (options.LockRatio)
            {
                if (options.Width != null)
                {
                    shape.SizeWidth = options.Width.Value;
                }
                else if (options.Height != null)
                {
                    shape.SizeHeight = options.Height.Value;
                }
            }
            else
            {
                if (options.Width != null)
                {
                    shape.SizeWidth = options.Width.Value;
                }

                if (options.Height != null)
                {
                    shape.SizeHeight = options.Height.Value;
                }
            }

            if (options.OutlineWidth != null)
            {
                Outline? outline = null;
                try
                {
                    outline = shape.Outline;
                    if (outline != null)
                    {
                        outline.Width = options.OutlineWidth.Value;
                    }
                }
                finally
                {
                    ReleaseComObject(outline);
                }
            }
        }

        private static ConvertTargetClassification ClassifyConvertTarget(Shape shape)
        {
            return ClassifyConvertTarget(shape, new ConvertTextOptions(true, true, true, true));
        }

        private static int GetConvertTextProgressBatchSize(int configuredBatchSize)
        {
            return Math.Max(configuredBatchSize, 500);
        }

        private static int ReadConvertTargetType(Shape shape, ConvertTextOptions options)
        {
            return options.IncludeText || options.IncludeOutline || options.IncludeShape
                ? SafeInt(() => (int)shape.Type)
                : 0;
        }

        private static ConvertTargetClassification ClassifyConvertTarget(Shape shape, ConvertTextOptions options)
        {
            var type = ReadConvertTargetType(shape, options);
            var isText = type == 6;
            var hasOutline = !isText && HasVisibleOutline(shape);
            var isPresetShape = !hasOutline && IsPresetShapeType(type);
            return new ConvertTargetClassification(
                options.IncludeText && isText,
                options.IncludeOutline && hasOutline,
                options.IncludeShape && isPresetShape);
        }

        private static bool ShouldConvert(ConvertTargetClassification classification, ConvertTextOptions options)
        {
            return (options.IncludeText && classification.IsText)
                || (options.IncludeOutline && classification.HasOutline)
                || (options.IncludeShape && classification.IsPresetShape);
        }

        private bool ConvertShapeByOptions(Shape shape)
        {
            var wasLocked = IsShapeLocked(shape);
            if (wasLocked)
            {
                TrySetShapeLocked(shape, false);
            }

            try
            {
                shape.ConvertToCurves();
                if (wasLocked)
                {
                    TrySetShapeLocked(shape, true);
                }

                return true;
            }
            catch (Exception ex)
            {
                if (!wasLocked && TryUnlockShapeAfterConvertFailure(shape))
                {
                    try
                    {
                        shape.ConvertToCurves();
                        TrySetShapeLocked(shape, true);
                        return true;
                    }
                    catch (Exception retryEx)
                    {
                        _logger.Warn("Shape convert-to-curves skipped after unlock retry: " + retryEx.Message);
                        return false;
                    }
                }

                if (wasLocked)
                {
                    TrySetShapeLocked(shape, true);
                }

                _logger.Warn("Shape convert-to-curves skipped: " + ex.Message);
                return false;
            }
        }

        private static bool IsShapeLocked(Shape shape)
        {
            return SafeBool(() => shape.Locked);
        }

        private static bool IsPresetShapeType(int type)
        {
            switch (type)
            {
                case 1:
                case 2:
                case 4:
                case 19:
                case 21:
                case 26:
                    return true;
                default:
                    return false;
            }
        }

        private bool TryUnlockShapeAfterConvertFailure(Shape shape)
        {
            if (!SafeBool(() => shape.Locked))
            {
                return false;
            }

            _logger.Info("Typed convert text unlocking locked shape after convert failure and keeping it unlocked: id=" + SafeInt(() => shape.StaticID));
            TrySetShapeLocked(shape, false);
            return true;
        }

        private static bool HasVisibleOutline(Shape shape)
        {
            Outline? outline = null;
            try
            {
                outline = shape.Outline;
                return outline != null && SafeDouble(() => outline.Width) > 0.001;
            }
            finally
            {
                ReleaseComObject(outline);
            }
        }

        private ShapeRange? ResolveShapeRange(ToolRange range, SelectionSnapshot? selectionSnapshot)
        {
            switch (range)
            {
                case ToolRange.Selection:
                    return selectionSnapshot != null && selectionSnapshot.ShapeIds.Count > 0
                        ? ResolveSelectionSnapshotRange(selectionSnapshot)
                        : _application.ActiveSelectionRange;
                case ToolRange.CurrentPage:
                    return ResolveCurrentPageShapeRange();
                case ToolRange.Document:
                    return ResolveDocumentShapeRange();
                default:
                    return null;
            }
        }

        private ShapeRange? ResolveFontManagerShapeRange(ToolRange range, SelectionSnapshot? selectionSnapshot)
        {
            return range == ToolRange.Selection
                ? ResolveFontManagerSelectionRange(selectionSnapshot)
                : ResolveShapeRange(range, selectionSnapshot);
        }

        private ShapeRange? ResolveFontManagerSelectionRange(SelectionSnapshot? selectionSnapshot)
        {
            if (selectionSnapshot != null && selectionSnapshot.ShapeIds.Count > 0)
            {
                var range = ResolveSelectionSnapshotRange(selectionSnapshot);
                if (range != null)
                {
                    return range;
                }

                _logger.Warn("Font manager selection snapshot could not be resolved; falling back to current ActiveSelectionRange.");
            }

            return _application.ActiveSelectionRange;
        }

        private ShapeRange? ResolveCurrentPageShapeRange()
        {
            Page? page = null;
            Shapes? shapes = null;

            try
            {
                page = _application.ActivePage;
                shapes = page?.Shapes;
                return shapes?.All();
            }
            finally
            {
                ReleaseComObject(shapes);
                ReleaseComObject(page);
            }
        }

        private ShapeRange? ResolveDocumentShapeRange()
        {
            Document? document = null;
            Pages? pages = null;
            ShapeRange? range = null;

            try
            {
                document = _application.ActiveDocument;
                if (document == null)
                {
                    return null;
                }

                pages = document.Pages;
                range = _application.CreateShapeRange();

                foreach (object pageObject in pages)
                {
                    Page? page = null;
                    Shapes? shapes = null;

                    try
                    {
                        page = (Page)pageObject;
                        shapes = page.Shapes;
                        if (shapes == null)
                        {
                            continue;
                        }

                        foreach (object shapeObject in shapes)
                        {
                            Shape? shape = null;
                            try
                            {
                                shape = (Shape)shapeObject;
                                range.Add(shape);
                            }
                            finally
                            {
                                ReleaseComObject(shape);
                            }
                        }
                    }
                    finally
                    {
                        ReleaseComObject(shapes);
                        ReleaseComObject(pageObject);
                    }
                }

                if (SafeInt(() => range.Count) == 0)
                {
                    ReleaseComObject(range);
                    return null;
                }

                return range;
            }
            catch
            {
                ReleaseComObject(range);
                throw;
            }
            finally
            {
                ReleaseComObject(pages);
                ReleaseComObject(document);
            }
        }

        private ShapeRange? ResolveSelectionSnapshotRange(SelectionSnapshot selectionSnapshot)
        {
            if (selectionSnapshot.ShapeIds.Count == 0)
            {
                return null;
            }

            ShapeRange? range = null;

            try
            {
                range = _application.CreateShapeRange();
                foreach (var shapeId in selectionSnapshot.ShapeIds)
                {
                    Shape? shape = null;
                    try
                    {
                        shape = FindShapeByStaticId(shapeId);
                        if (shape != null)
                        {
                            range.Add(shape);
                        }
                    }
                    finally
                    {
                        ReleaseComObject(shape);
                    }
                }

                if (SafeInt(() => range.Count) == 0)
                {
                    ReleaseComObject(range);
                    return null;
                }

                return range;
            }
            catch
            {
                ReleaseComObject(range);
                throw;
            }
        }

        private static string CreateSmartTranslateCapturePath()
        {
            var directory = Path.Combine(Path.GetTempPath(), "Moyu.Cdr", "SmartTranslate");
            Directory.CreateDirectory(directory);
            return Path.Combine(directory, "capture-" + Guid.NewGuid().ToString("N") + ".png");
        }

        private static void DeleteTemporaryFileQuietly(string? filePath)
        {
            if (string.IsNullOrWhiteSpace(filePath))
            {
                return;
            }

            try
            {
                if (File.Exists(filePath))
                {
                    File.Delete(filePath);
                }
            }
            catch
            {
                // Temporary screenshot cleanup must not affect CorelDRAW command completion.
            }
        }

        private Shape? FindShapeByStaticId(int staticId)
        {
            try
            {
                var shape = FindShapeOnActivePage(staticId);
                if (shape != null)
                {
                    return shape;
                }
            }
            catch (Exception ex)
            {
                _logger.Warn("Find shape on active page failed: id=" + staticId + ", " + ex.Message);
            }

            try
            {
                return FindShapeInAllDocumentPages(staticId);
            }
            catch (Exception ex)
            {
                _logger.Warn("Find shape in all document pages failed: id=" + staticId + ", " + ex.Message);
                return null;
            }
        }

        private T ExecuteDocumentCommandGroup<T>(string name, Func<T> action)
        {
            Document? document = null;
            var started = false;

            try
            {
                document = _application.ActiveDocument;
                if (document != null)
                {
                    try
                    {
                        document.BeginCommandGroup(name);
                        started = true;
                    }
                    catch (Exception ex)
                    {
                        _logger.Warn("Begin CorelDRAW command group failed: " + ex.Message);
                    }
                }

                return action();
            }
            finally
            {
                if (started && document != null)
                {
                    try
                    {
                        document.EndCommandGroup();
                    }
                    catch (Exception ex)
                    {
                        _logger.Warn("End CorelDRAW command group failed: " + ex.Message);
                    }
                }

                ReleaseComObject(document);
            }
        }

        private Shape? FindShapeOnActivePage(int staticId)
        {
            Page? page = null;

            try
            {
                page = _application.ActivePage;
                return FindShapeByStaticIdInTarget(page, staticId, CancellationToken.None);
            }
            finally
            {
                ReleaseComObject(page);
            }
        }

        private Shape? FindShapeInActiveDocument(int staticId)
        {
            Document? document = null;
            Shapes? shapes = null;

            try
            {
                document = _application.ActiveDocument;
                shapes = (SafeObject(() => document?.SelectableShapes) ?? SafeObject(() => document?.Shapes)) as Shapes;
                return FindShapeByStaticIdInTarget(shapes, staticId, CancellationToken.None);
            }
            finally
            {
                ReleaseComObject(shapes);
                ReleaseComObject(document);
            }
        }

        private Shape? FindShapeInAllDocumentPages(int staticId)
        {
            Document? document = null;
            Pages? pages = null;

            try
            {
                document = _application.ActiveDocument;
                if (document == null)
                {
                    return null;
                }

                pages = document.Pages;
                if (pages == null)
                {
                    return null;
                }

                foreach (object pageObject in pages)
                {
                    Page? page = null;
                    Shapes? shapes = null;

                    try
                    {
                        page = (Page)pageObject;
                        shapes = SafeObject(() => page.Shapes) as Shapes;
                        var shape = FindShapeByStaticIdInTarget(shapes, staticId, CancellationToken.None);
                        if (shape != null)
                        {
                            return shape;
                        }
                    }
                    finally
                    {
                        ReleaseComObject(shapes);
                        ReleaseComObject(pageObject);
                    }
                }

                return null;
            }
            finally
            {
                ReleaseComObject(pages);
                ReleaseComObject(document);
            }
        }

        private static Shape? FindShapeByStaticIdInTarget(object? targetObject, int staticId, CancellationToken token)
        {
            if (targetObject == null || staticId <= 0)
            {
                return null;
            }

            token.ThrowIfCancellationRequested();

            var candidateId = SafeDynamicInt(() => ((dynamic)targetObject).StaticID);
            if (candidateId == staticId)
            {
                return (Shape)targetObject;
            }

            var childShapes = SafeObject(() => ((dynamic)targetObject).Shapes);
            if (childShapes != null)
            {
                try
                {
                    var child = FindShapeByStaticIdInCollection(childShapes, staticId, token);
                    if (child != null)
                    {
                        return child;
                    }
                }
                finally
                {
                    ReleaseComObject(childShapes);
                }
            }

            var powerClip = SafeObject(() => ((dynamic)targetObject).PowerClip);
            if (powerClip != null)
            {
                try
                {
                    var powerClipShapes = SafeObject(() => ((dynamic)powerClip).Shapes);
                    if (powerClipShapes != null)
                    {
                        try
                        {
                            var child = FindShapeByStaticIdInCollection(powerClipShapes, staticId, token);
                            if (child != null)
                            {
                                return child;
                            }
                        }
                        finally
                        {
                            ReleaseComObject(powerClipShapes);
                        }
                    }
                }
                finally
                {
                    ReleaseComObject(powerClip);
                }
            }

            var pages = SafeObject(() => ((dynamic)targetObject).Pages);
            if (pages != null)
            {
                try
                {
                    return FindShapeByStaticIdInCollection(pages, staticId, token);
                }
                finally
                {
                    ReleaseComObject(pages);
                }
            }

            return null;
        }

        private static Shape? FindShapeByStaticIdInCollection(object collectionObject, int staticId, CancellationToken token)
        {
            if (collectionObject is not System.Collections.IEnumerable enumerable)
            {
                return null;
            }

            foreach (object item in enumerable)
            {
                token.ThrowIfCancellationRequested();
                var found = FindShapeByStaticIdInTarget(item, staticId, token);
                if (found != null)
                {
                    if (!ReferenceEquals(found, item))
                    {
                        ReleaseComObject(item);
                    }

                    return found;
                }

                ReleaseComObject(item);
            }

            return null;
        }

        private static void ForEachShape(ShapeRange range, CancellationToken token, Action<Shape> action)
        {
            Shapes? shapes = null;

            try
            {
                shapes = range.Shapes;
                if (shapes == null)
                {
                    return;
                }

                foreach (object shapeObject in shapes)
                {
                    token.ThrowIfCancellationRequested();
                    try
                    {
                        action((Shape)shapeObject);
                    }
                    finally
                    {
                        ReleaseComObject(shapeObject);
                    }
                }
            }
            finally
            {
                ReleaseComObject(shapes);
            }
        }

        private static void ForEachBatchLayoutShape(ShapeRange range, CancellationToken token, Action<Shape> action)
        {
            Shapes? shapes = null;

            try
            {
                shapes = range.Shapes;
                if (shapes == null)
                {
                    return;
                }

                foreach (object shapeObject in shapes)
                {
                    token.ThrowIfCancellationRequested();
                    try
                    {
                        ForEachBatchLayoutShapeTarget(shapeObject, token, action);
                    }
                    finally
                    {
                        ReleaseComObject(shapeObject);
                    }
                }
            }
            finally
            {
                ReleaseComObject(shapes);
            }
        }

        private static void ForEachBatchLayoutShapeTarget(object? targetObject, CancellationToken token, Action<Shape> action)
        {
            if (targetObject == null)
            {
                return;
            }

            token.ThrowIfCancellationRequested();
            if (targetObject is Shape shape)
            {
                var childShapes = SafeObject(() => ((dynamic)shape).Shapes);
                if (childShapes != null)
                {
                    try
                    {
                        foreach (object child in childShapes)
                        {
                            try
                            {
                                ForEachBatchLayoutShapeTarget(child, token, action);
                            }
                            finally
                            {
                                ReleaseComObject(child);
                            }
                        }
                    }
                    finally
                    {
                        ReleaseComObject(childShapes);
                    }
                }

                var powerClip = SafeObject(() => ((dynamic)shape).PowerClip);
                if (powerClip != null)
                {
                    try
                    {
                        var powerClipShapes = SafeObject(() => ((dynamic)powerClip).Shapes);
                        if (powerClipShapes != null)
                        {
                            try
                            {
                                foreach (object item in powerClipShapes)
                                {
                                    try
                                    {
                                        ForEachBatchLayoutShapeTarget(item, token, action);
                                    }
                                    finally
                                    {
                                        ReleaseComObject(item);
                                    }
                                }
                            }
                            finally
                            {
                                ReleaseComObject(powerClipShapes);
                            }
                        }
                    }
                    finally
                    {
                        ReleaseComObject(powerClip);
                    }
                }

                action(shape);
            }
        }

        private static void ReleaseComObject(object? value)
        {
            if (value != null && Marshal.IsComObject(value))
            {
                Marshal.ReleaseComObject(value);
            }
        }

        private static int SafeInt(Func<int> read)
        {
            try
            {
                return read();
            }
            catch
            {
                return 0;
            }
        }

        private static double SafeDouble(Func<double> read)
        {
            try
            {
                return read();
            }
            catch
            {
                return 0;
            }
        }

        private static bool SafeBool(Func<bool> read)
        {
            try
            {
                return read();
            }
            catch
            {
                return false;
            }
        }

        private void TrySetShapeLocked(Shape shape, bool locked)
        {
            try
            {
                shape.Locked = locked;
            }
            catch (Exception ex)
            {
                _logger.Warn("Set locked shape state failed: locked=" + locked + ", " + ex.Message);
            }
        }

        private IDisposable BeginCorelOptimizationScope(string operation)
        {
            try
            {
                dynamic corelApp = _application;
                bool previous = SafeDynamicBool(() => corelApp.Optimization);
                corelApp.Optimization = true;
                return new CorelOptimizationScope(corelApp, previous, _logger, operation);
            }
            catch (Exception ex)
            {
                _logger.Warn(operation + " could not enable CorelDRAW optimization mode: " + ex.Message);
                return NoopDisposable.Instance;
            }
        }

        private static int SafeDynamicInt(Func<dynamic> read)
        {
            try
            {
                return (int)read();
            }
            catch
            {
                return 0;
            }
        }

        private static double SafeDynamicDouble(Func<dynamic> read)
        {
            try
            {
                return (double)read();
            }
            catch
            {
                return 0;
            }
        }

        private static bool SafeDynamicBool(Func<dynamic> read)
        {
            try
            {
                return (bool)read();
            }
            catch
            {
                return false;
            }
        }

        private static object? SafeObject(Func<dynamic> read)
        {
            try
            {
                return read();
            }
            catch
            {
                return null;
            }
        }

        private static Size ReadImageSize(string filePath)
        {
            try
            {
                using (var image = System.Drawing.Image.FromFile(filePath))
                {
                    return new Size(image.Width, image.Height);
                }
            }
            catch
            {
                return Size.Empty;
            }
        }

        private static void TrySetRecognizedTextFontSize(dynamic shape, double height)
        {
            var fontSize = ConvertRecognizedTextHeightToPoints(height);
            if (fontSize <= 0)
            {
                return;
            }

            TrySetRecognizedTextFontSizePoints(shape, fontSize);
        }

        private static void TryFitRecognizedTextFontSize(dynamic shape, double targetHeight)
        {
            var fontSize = ConvertRecognizedTextHeightToPoints(targetHeight);
            if (fontSize <= 0 || targetHeight <= 0)
            {
                return;
            }

            for (var attempt = 0; attempt < 5; attempt++)
            {
                TrySetRecognizedTextFontSizePoints(shape, fontSize);
                var actualHeight = SafeDynamicDouble(() => shape.SizeHeight);
                if (actualHeight <= 0.001)
                {
                    return;
                }

                var factor = ResolveRecognizedTextFontCalibrationFactor(targetHeight, actualHeight);
                if (Math.Abs(1 - factor) < 0.03)
                {
                    return;
                }

                fontSize = Math.Min(160, Math.Max(4, fontSize * factor));
            }
        }

        private static double ResolveRecognizedTextFontCalibrationFactor(double targetHeight, double actualHeight)
        {
            if (targetHeight <= 0 || actualHeight <= 0)
            {
                return 1;
            }

            return Math.Min(4, Math.Max(0.25, targetHeight / actualHeight));
        }

        private static void TrySetRecognizedTextFontSizePoints(dynamic shape, double fontSize)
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
                text = SafeObject(() => shape.Text);
                if (text == null)
                {
                    return;
                }

                TrySetDynamicNumberProperty(text, "Size", fontSize);
                fontProperties = SafeObject(() => ((dynamic)text).FontProperties);
                TrySetDynamicNumberProperty(fontProperties, "Size", fontSize);
                story = SafeObject(() => ((dynamic)text).Story);
                TrySetDynamicNumberProperty(story, "Size", fontSize);
                TrySetDynamicNumberProperty(story, "FontSize", fontSize);
            }
            catch
            {
            }
            finally
            {
                ReleaseComObject(fontProperties);
                ReleaseComObject(story);
                ReleaseComObject(text);
            }
        }

        private static void TrySetRecognizedTextFontName(dynamic shape, string fontName)
        {
            if (string.IsNullOrWhiteSpace(fontName))
            {
                return;
            }

            object? text = null;
            object? story = null;
            try
            {
                text = SafeObject(() => shape.Text);
                if (text == null)
                {
                    return;
                }

                story = SafeObject(() => ((dynamic)text).Story);
                TryApplyFontToTextScope(story, fontName.Trim(), false);
                TryApplyFontToTextScope(text, fontName.Trim(), false);
            }
            catch
            {
            }
            finally
            {
                ReleaseComObject(story);
                ReleaseComObject(text);
            }
        }

        private static double ConvertRecognizedTextHeightToPoints(double height)
        {
            return height <= 0
                ? 0
                : Math.Min(160, Math.Max(4, height * 72.0 / 25.4));
        }

        private static void TrySetRecognizedTextColor(dynamic shape, string color)
        {
            if (!TryParseHexColor(color, out var r, out var g, out var b))
            {
                return;
            }

            object? fill = null;
            object? uniformColor = null;
            try
            {
                fill = SafeObject(() => shape.Fill);
                if (fill == null)
                {
                    return;
                }

                uniformColor = SafeObject(() => ((dynamic)fill).UniformColor);
                if (uniformColor == null)
                {
                    return;
                }

                try
                {
                    ((dynamic)uniformColor).RGBAssign(r, g, b);
                }
                catch
                {
                    ((dynamic)uniformColor).RGBAssign(r, g, b, 255);
                }
            }
            catch
            {
            }
            finally
            {
                ReleaseComObject(uniformColor);
                ReleaseComObject(fill);
            }
        }

        private static bool TryParseHexColor(string value, out int r, out int g, out int b)
        {
            r = 0;
            g = 0;
            b = 0;
            var text = (value ?? string.Empty).Trim();
            if (text.StartsWith("#", StringComparison.Ordinal))
            {
                text = text.Substring(1);
            }

            if (text.Length != 6)
            {
                return false;
            }

            return int.TryParse(text.Substring(0, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out r)
                && int.TryParse(text.Substring(2, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out g)
                && int.TryParse(text.Substring(4, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out b);
        }

        private static bool HasPowerClipContainer(object shapeObject)
        {
            var powerClip = SafeObject(() => ((dynamic)shapeObject).PowerClip);
            if (powerClip == null)
            {
                return false;
            }

            ReleaseComObject(powerClip);
            return true;
        }

        private sealed class ConvertTargetClassification
        {
            public ConvertTargetClassification(bool isText, bool hasOutline, bool isPresetShape)
            {
                IsText = isText;
                HasOutline = hasOutline;
                IsPresetShape = isPresetShape;
            }

            public bool IsText { get; }

            public bool HasOutline { get; }

            public bool IsPresetShape { get; }
        }

        private sealed class BatchLayoutImagePlaceholder
        {
            public BatchLayoutImagePlaceholder(string field, int shapeType, double relativeLeft, double relativeTop, double width, double height)
            {
                Field = field;
                ShapeType = shapeType;
                RelativeLeft = relativeLeft;
                RelativeTop = relativeTop;
                Width = width;
                Height = height;
            }

            public string Field { get; }

            public int ShapeType { get; }

            public double RelativeLeft { get; }

            public double RelativeTop { get; }

            public double Width { get; }

            public double Height { get; }
        }

        private sealed class BatchLayoutTextPlaceholder
        {
            public BatchLayoutTextPlaceholder(string field, double relativeLeft, double relativeTop, double width, double height)
            {
                Field = field;
                RelativeLeft = relativeLeft;
                RelativeTop = relativeTop;
                Width = width;
                Height = height;
            }

            public string Field { get; }

            public double RelativeLeft { get; }

            public double RelativeTop { get; }

            public double Width { get; }

            public double Height { get; }
        }

        private sealed class BatchLayoutImageImportResult
        {
            private BatchLayoutImageImportResult(bool success, bool usedPowerClip, object? shapeToAdd)
            {
                Success = success;
                UsedPowerClip = usedPowerClip;
                ShapeToAdd = shapeToAdd;
            }

            public bool Success { get; }

            public bool UsedPowerClip { get; }

            public object? ShapeToAdd { get; }

            public static BatchLayoutImageImportResult PowerClip()
            {
                return new BatchLayoutImageImportResult(true, true, null);
            }

            public static BatchLayoutImageImportResult Replacement(object shapeToAdd)
            {
                return new BatchLayoutImageImportResult(true, false, shapeToAdd);
            }
        }

        private sealed class CorelOptimizationScope : IDisposable
        {
            private readonly dynamic _application;
            private readonly bool _previousOptimization;
            private readonly ILogger _logger;
            private readonly string _operation;
            private bool _disposed;

            public CorelOptimizationScope(dynamic application, bool previousOptimization, ILogger logger, string operation)
            {
                _application = application;
                _previousOptimization = previousOptimization;
                _logger = logger;
                _operation = operation;
            }

            public void Dispose()
            {
                if (_disposed)
                {
                    return;
                }

                _disposed = true;
                try
                {
                    _application.Optimization = _previousOptimization;
                    TryRefreshCorelApplication(_application);
                }
                catch (Exception ex)
                {
                    _logger.Warn(_operation + " could not restore CorelDRAW optimization mode: " + ex.Message);
                }
            }

            private static void TryRefreshCorelApplication(dynamic application)
            {
                try
                {
                    application.Refresh();
                    return;
                }
                catch
                {
                }

                try
                {
                    dynamic window = application.ActiveWindow;
                    window.Refresh();
                }
                catch
                {
                }
            }
        }

        private sealed class NoopDisposable : IDisposable
        {
            public static readonly NoopDisposable Instance = new NoopDisposable();

            private NoopDisposable()
            {
            }

            public void Dispose()
            {
            }
        }

        private static string SafeString(Func<dynamic> read)
        {
            try
            {
                return (string)read();
            }
            catch
            {
                return string.Empty;
            }
        }

        private static bool IsLayerEmpty(object layerObject)
        {
            dynamic layer = layerObject;
            dynamic? shapes = null;

            try
            {
                shapes = layer.Shapes;
                if (shapes == null)
                {
                    return true;
                }

                dynamic shapeCollection = shapes;
                return SafeDynamicInt(() => shapeCollection.Count) == 0;
            }
            finally
            {
                ReleaseComObject(shapes);
            }
        }

        private static string ReadShapeFontFamily(object shapeObject)
        {
            dynamic shape = shapeObject;
            object? text = null;
            object? story = null;

            try
            {
                text = SafeObject(() => shape.Text);
                if (text == null)
                {
                    return string.Empty;
                }

                dynamic dynamicText = text;
                story = SafeObject(() => dynamicText.Story);
                var family = ReadFontValue(() => story != null ? ((dynamic)story).Font : null);
                if (!string.IsNullOrWhiteSpace(family))
                {
                    return family;
                }

                family = ReadFontValue(() => dynamicText.Font);
                if (!string.IsNullOrWhiteSpace(family))
                {
                    return family;
                }

                return ReadFontValue(() => dynamicText.FontProperties);
            }
            finally
            {
                ReleaseComObject(story);
                ReleaseComObject(text);
            }
        }

        private static string ReadShapeTextContent(object shapeObject)
        {
            dynamic shape = shapeObject;
            object? text = null;
            object? story = null;

            try
            {
                text = SafeObject(() => shape.Text);
                if (text == null)
                {
                    return string.Empty;
                }

                dynamic dynamicText = text;
                story = SafeObject(() => dynamicText.Story);
                var value = story != null ? SafeString(() => ((dynamic)story).Text) : string.Empty;
                if (!string.IsNullOrWhiteSpace(value))
                {
                    return value;
                }

                return SafeString(() => dynamicText.Contents);
            }
            finally
            {
                ReleaseComObject(story);
                ReleaseComObject(text);
            }
        }

        private static bool WriteShapeTextContent(object shapeObject, string value)
        {
            dynamic shape = shapeObject;
            object? text = null;
            object? story = null;

            try
            {
                text = SafeObject(() => shape.Text);
                if (text == null)
                {
                    return false;
                }

                dynamic dynamicText = text;
                story = SafeObject(() => dynamicText.Story);
                if (story != null && TrySetDynamicProperty(story, "Text", value))
                {
                    return true;
                }

                return TrySetDynamicProperty(text, "Contents", value);
            }
            finally
            {
                ReleaseComObject(story);
                ReleaseComObject(text);
            }
        }

        private static bool ApplyShapeFontFamily(object shapeObject, string targetFont, bool forceTextRangeOverride = false)
        {
            dynamic shape = shapeObject;
            object? text = null;
            object? story = null;
            var updated = false;

            try
            {
                text = SafeObject(() => shape.Text);
                if (text == null)
                {
                    return false;
                }

                dynamic dynamicText = text;
                story = SafeObject(() => dynamicText.Story);
                updated |= TryApplyFontToTextScope(story, targetFont, forceTextRangeOverride);
                updated |= TryApplyFontToTextScope(text, targetFont, forceTextRangeOverride);

                var fontProperties = SafeObject(() => dynamicText.FontProperties);
                try
                {
                    updated |= TrySetDynamicProperty(fontProperties, "Name", targetFont);
                    updated |= TrySetDynamicProperty(fontProperties, "Font", targetFont);
                }
                finally
                {
                    ReleaseComObject(fontProperties);
                }

                return updated;
            }
            finally
            {
                ReleaseComObject(story);
                ReleaseComObject(text);
            }
        }

        private static bool TryApplyFontToTextScope(object? target, string targetFont, bool forceTextRangeOverride)
        {
            if (target == null)
            {
                return false;
            }

            var updated = false;
            updated |= TrySetDynamicProperty(target, "Font", targetFont);
            updated |= TryApplyFontProperties(target, targetFont);
            if (forceTextRangeOverride)
            {
                updated |= TryApplyOwnedTextRange(target, "Story", targetFont);
                updated |= TryApplyOwnedTextRange(target, "TextRange", targetFont);
                updated |= TryApplyOwnedTextRange(target, "Range", targetFont);
                updated |= TryApplyOwnedTextRange(target, "All", targetFont);
                updated |= TryApplyTextRangeMethod(target, "Range", targetFont);
                updated |= TryApplyTextRangeMethod(target, "GetRange", targetFont);
                updated |= TryApplyCharacterCollection(target, targetFont);
            }

            return updated;
        }

        private static bool TryApplyFontProperties(object? target, string targetFont)
        {
            if (target == null)
            {
                return false;
            }

            object? fontProperties = null;
            try
            {
                fontProperties = SafeObject(() => ((dynamic)target).FontProperties);
                return TrySetDynamicProperty(fontProperties, "Name", targetFont)
                    || TrySetDynamicProperty(fontProperties, "Font", targetFont);
            }
            finally
            {
                ReleaseComObject(fontProperties);
            }
        }

        private static bool TryApplyOwnedTextRange(object? owner, string propertyName, string targetFont)
        {
            if (owner == null)
            {
                return false;
            }

            object? range = null;
            try
            {
                try
                {
                    range = ReadDynamicProperty(owner, propertyName);
                }
                catch
                {
                    range = null;
                }

                return TryApplyFontToRangeObject(range, targetFont);
            }
            finally
            {
                ReleaseComObject(range);
            }
        }

        private static bool TryApplyTextRangeMethod(object? owner, string methodName, string targetFont)
        {
            if (owner == null)
            {
                return false;
            }

            var length = ResolveTextLength(owner);
            if (length <= 0)
            {
                return false;
            }

            var updated = false;
            foreach (var start in new[] { 0, 1 })
            {
                object? range = null;
                try
                {
                    dynamic dynamicOwner = owner;
                    range = methodName == "Range"
                        ? SafeObject(() => dynamicOwner.Range(start, length))
                        : SafeObject(() => dynamicOwner.GetRange(start, length));
                    updated |= TryApplyFontToRangeObject(range, targetFont);
                }
                finally
                {
                    ReleaseComObject(range);
                }
            }

            return updated;
        }

        private static bool TryApplyCharacterCollection(object? owner, string targetFont)
        {
            if (owner == null)
            {
                return false;
            }

            object? characters = null;
            try
            {
                characters = SafeObject(() => ((dynamic)owner).Characters);
                if (characters == null)
                {
                    characters = SafeObject(() => ((dynamic)owner).Characters());
                }

                if (characters == null)
                {
                    return false;
                }

                var updated = TryApplyFontToRangeObject(characters, targetFont);
                var count = SafeDynamicInt(() => ((dynamic)characters).Count);
                for (var index = 1; index <= count; index++)
                {
                    object? character = null;
                    try
                    {
                        character = SafeObject(() => ((dynamic)characters)[index])
                            ?? SafeObject(() => ((dynamic)characters).Item(index));
                        updated |= TryApplyFontToRangeObject(character, targetFont);
                    }
                    finally
                    {
                        ReleaseComObject(character);
                    }
                }

                return updated;
            }
            finally
            {
                ReleaseComObject(characters);
            }
        }

        private static bool TryApplyFontToRangeObject(object? range, string targetFont)
        {
            if (range == null)
            {
                return false;
            }

            var updated = false;
            updated |= TrySetDynamicProperty(range, "Font", targetFont);
            updated |= TryApplyFontProperties(range, targetFont);
            return updated;
        }

        private static int ResolveTextLength(object? owner)
        {
            if (owner == null)
            {
                return 0;
            }

            var length = SafeDynamicInt(() => ((dynamic)owner).Length);
            if (length > 0)
            {
                return length;
            }

            var text = SafeString(() => ((dynamic)owner).Text);
            if (!string.IsNullOrEmpty(text))
            {
                return text.Length;
            }

            text = SafeString(() => ((dynamic)owner).Contents);
            if (!string.IsNullOrEmpty(text))
            {
                return text.Length;
            }

            object? characters = null;
            try
            {
                characters = SafeObject(() => ((dynamic)owner).Characters);
                return characters == null ? 0 : SafeDynamicInt(() => ((dynamic)characters).Count);
            }
            finally
            {
                ReleaseComObject(characters);
            }
        }

        private static object? ReadDynamicProperty(object target, string propertyName)
        {
            dynamic dynamicTarget = target;
            switch (propertyName)
            {
                case "Story":
                    return dynamicTarget.Story;
                case "TextRange":
                    return dynamicTarget.TextRange;
                case "Range":
                    return dynamicTarget.Range;
                case "All":
                    return dynamicTarget.All;
                default:
                    return null;
            }
        }

        private static string ReadFontValue(Func<dynamic> read)
        {
            object? value = null;
            try
            {
                value = SafeObject(read);
                if (value == null)
                {
                    return string.Empty;
                }

                if (value is string textValue)
                {
                    return textValue.Trim();
                }

                var name = SafeString(() => ((dynamic)value).Name);
                if (!string.IsNullOrWhiteSpace(name))
                {
                    return name.Trim();
                }

                return Convert.ToString(value, CultureInfo.CurrentCulture)?.Trim() ?? string.Empty;
            }
            finally
            {
                ReleaseComObject(value);
            }
        }

        private static IReadOnlyList<FontManagerAvailableFont> ReadAvailableFontList(FontList? fontList, CancellationToken token)
        {
            if (fontList == null)
            {
                return Array.Empty<FontManagerAvailableFont>();
            }

            var fonts = new List<FontManagerAvailableFont>();
            var seen = new HashSet<string>(StringComparer.CurrentCultureIgnoreCase);
            if (!TryReadAvailableFontsFromEnumerable(fontList, token, fonts, seen))
            {
                var count = SafeInt(() => fontList.Count);
                for (var index = 1; index <= count; index++)
                {
                    token.ThrowIfCancellationRequested();
                    var name = ReadFontListItem(fontList, index);
                    if (string.IsNullOrWhiteSpace(name) || !seen.Add(name))
                    {
                        continue;
                    }

                    fonts.Add(new FontManagerAvailableFont(ExtractFontFamilyName(name), name, ExtractFontStyleName(name)));
                }
            }

            return fonts
                .OrderBy(item => item.DisplayName, StringComparer.CurrentCultureIgnoreCase)
                .ToArray();
        }

        private static bool TryReadAvailableFontsFromEnumerable(
            object fontList,
            CancellationToken token,
            ICollection<FontManagerAvailableFont> fonts,
            ISet<string> seen)
        {
            var enumerable = fontList as System.Collections.IEnumerable;
            if (enumerable == null)
            {
                return false;
            }

            var readAny = false;
            try
            {
                foreach (var entry in enumerable)
                {
                    token.ThrowIfCancellationRequested();
                    var name = NormalizeFontListEntryName(entry);
                    if (string.IsNullOrWhiteSpace(name) || !seen.Add(name))
                    {
                        continue;
                    }

                    fonts.Add(new FontManagerAvailableFont(ExtractFontFamilyName(name), name, ExtractFontStyleName(name)));
                    readAny = true;
                }
            }
            catch
            {
                return false;
            }

            return readAny;
        }

        private static string ReadFontListItem(dynamic fontList, int index)
        {
            var value = SafeString(() => fontList[index]);
            if (!string.IsNullOrWhiteSpace(value))
            {
                return value.Trim();
            }

            value = SafeString(() => fontList.Item[index]);
            if (!string.IsNullOrWhiteSpace(value))
            {
                return value.Trim();
            }

            value = SafeString(() => fontList.Item(index));
            return value.Trim();
        }

        private static string NormalizeFontListEntryName(object? entry)
        {
            if (entry == null)
            {
                return string.Empty;
            }

            if (entry is string text)
            {
                return text.Trim();
            }

            var dynamicEntry = entry as dynamic;
            if (dynamicEntry != null)
            {
                var name = SafeString(() => dynamicEntry.Name);
                if (!string.IsNullOrWhiteSpace(name))
                {
                    return name.Trim();
                }
            }

            return entry.ToString()?.Trim() ?? string.Empty;
        }

        private static string ExtractFontFamilyName(string fontName)
        {
            var style = ExtractFontStyleName(fontName);
            if (string.IsNullOrWhiteSpace(style))
            {
                return fontName.Trim();
            }

            var suffix = " " + style;
            return fontName.EndsWith(suffix, StringComparison.CurrentCultureIgnoreCase)
                ? fontName.Substring(0, fontName.Length - suffix.Length).Trim()
                : fontName.Trim();
        }

        private static string ExtractFontStyleName(string fontName)
        {
            foreach (var style in KnownFontStyleNames)
            {
                if (fontName.EndsWith(" " + style, StringComparison.CurrentCultureIgnoreCase))
                {
                    return style;
                }
            }

            return string.Empty;
        }

        private static readonly string[] KnownFontStyleNames =
        {
            "Bold Italic",
            "Light Italic",
            "Medium Italic",
            "SemiBold Italic",
            "DemiBold Italic",
            "ExtraBold Italic",
            "Black Italic",
            "Heavy Italic",
            "Thin Italic",
            "ExtraLight Italic",
            "Condensed Bold",
            "Narrow Bold",
            "Regular",
            "Normal",
            "Bold",
            "Italic",
            "Light",
            "Medium",
            "SemiBold",
            "DemiBold",
            "ExtraBold",
            "Black",
            "Heavy",
            "Condensed",
            "Narrow",
            "Thin",
            "ExtraLight"
        };

        private static bool TrySetDynamicProperty(object? target, string propertyName, string value)
        {
            if (target == null)
            {
                return false;
            }

            try
            {
                var property = target.GetType().GetProperty(propertyName);
                if (property != null && property.CanWrite)
                {
                    property.SetValue(target, value, null);
                    return true;
                }

                dynamic dynamicTarget = target;
                if (propertyName == "Font")
                {
                    dynamicTarget.Font = value;
                }
                else
                {
                    dynamicTarget.Name = value;
                }

                return true;
            }
            catch
            {
                return false;
            }
        }

        private static bool TrySetDynamicNumberProperty(object? target, string propertyName, double value)
        {
            if (target == null)
            {
                return false;
            }

            try
            {
                var property = target.GetType().GetProperty(propertyName);
                if (property != null && property.CanWrite)
                {
                    property.SetValue(target, value, null);
                    return true;
                }

                dynamic dynamicTarget = target;
                if (propertyName == "FontSize")
                {
                    dynamicTarget.FontSize = value;
                }
                else
                {
                    dynamicTarget.Size = value;
                }

                return true;
            }
            catch
            {
                return false;
            }
        }

        private static int ReadShapePageNumber(object shapeObject)
        {
            dynamic shape = shapeObject;
            object? layer = null;
            object? page = null;

            try
            {
                layer = SafeObject(() => shape.Layer);
                page = layer == null ? null : SafeObject(() => ((dynamic)layer).Page);
                return page == null ? 0 : SafeDynamicInt(() => ((dynamic)page).Index);
            }
            finally
            {
                ReleaseComObject(page);
                ReleaseComObject(layer);
            }
        }

        private static bool IsEmptyTextShape(object shapeObject)
        {
            dynamic shape = shapeObject;
            dynamic? text = null;
            dynamic? story = null;

            try
            {
                text = SafeObject(() => shape.Text);
                if (text == null)
                {
                    return false;
                }

                story = SafeObject(() => text.Story);
                var value = story != null
                    ? SafeString(() => story.Text)
                    : SafeString(() => text.Contents);
                return string.IsNullOrWhiteSpace(value);
            }
            finally
            {
                ReleaseComObject(story);
                ReleaseComObject(text);
            }
        }

        private static string BuildDocumentFontListText(IReadOnlyList<FontManagerDocumentFont> fonts)
        {
            var lines = new List<string>
            {
                "当前文档已使用字体",
                string.Empty
            };

            var index = 1;
            foreach (var font in fonts.OrderBy(item => item.Family, StringComparer.CurrentCultureIgnoreCase))
            {
                var pages = font.PageNumbers.Count == 0
                    ? "P-"
                    : "P" + string.Join(", P", font.PageNumbers);
                lines.Add(index.ToString(CultureInfo.InvariantCulture) + ". " + ToDisplayFontName(font.Family) + "  " + font.Count.ToString(CultureInfo.InvariantCulture) + "处  " + pages);
                index++;
            }

            return string.Join(System.Environment.NewLine, lines);
        }

        private static string ToDisplayFontName(string family)
        {
            var value = (family ?? string.Empty).Trim();
            return value.StartsWith("@", StringComparison.Ordinal) && value.Length > 1
                ? value.Substring(1)
                : value;
        }

        private sealed class FontUsage
        {
            public FontUsage(string family)
            {
                Family = family;
            }

            public string Family { get; }
            public int Count { get; set; }
            public HashSet<int> PageNumbers { get; } = new HashSet<int>();
        }
    }
}
