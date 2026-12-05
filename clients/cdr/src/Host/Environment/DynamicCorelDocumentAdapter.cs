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

namespace Moyu.Cdr.Host.Environment
{
    public sealed class DynamicCorelDocumentAdapter : ICorelDocumentAdapter
    {
        private readonly CorelHostContext _hostContext;
        private readonly IComDispatcher _comDispatcher;
        private readonly ILogger _logger;

        public DynamicCorelDocumentAdapter(CorelHostContext hostContext, IComDispatcher comDispatcher, ILogger logger)
        {
            _hostContext = hostContext;
            _comDispatcher = comDispatcher;
            _logger = logger;
        }

        public bool HasOpenDocument => _hostContext.HasOpenDocument;

        public Task<SelectionSnapshot> CaptureSelectionSnapshotAsync(CancellationToken token)
        {
            return _comDispatcher.InvokeAsync<SelectionSnapshot>(() =>
            {
                dynamic? document = null;
                dynamic? selection = null;
                var shapes = new List<SelectionShapeSnapshot>();
                var documentName = string.Empty;

                try
                {
                    document = _hostContext.Application?.ActiveDocument;
                    if (document == null)
                    {
                        return new SelectionSnapshot(string.Empty, shapes);
                    }

                    documentName = SafeString(() => document.Name);
                    selection = _hostContext.Application?.ActiveSelectionRange;
                    if (selection == null)
                    {
                        return new SelectionSnapshot(documentName, shapes);
                    }

                    ForEachShape((object)selection, token, shapeObject =>
                    {
                        dynamic shape = shapeObject;
                        shapes.Add(new SelectionShapeSnapshot(
                            SafeInt(() => shape.StaticID),
                            SafeInt(() => shape.Type)));
                    });

                    return new SelectionSnapshot(documentName, shapes);
                }
                finally
                {
                    ReleaseComObject(selection);
                    ReleaseComObject(document);
                }
            }, token);
        }

        public Task<IReadOnlyList<CorelShapeSnapshot>> GetShapeSnapshotsAsync(ToolRange range, SelectionSnapshot? selectionSnapshot, bool includeHidden, CancellationToken token)
        {
            return _comDispatcher.InvokeAsync<IReadOnlyList<CorelShapeSnapshot>>(() =>
            {
                dynamic? target = null;
                var shapes = new List<CorelShapeSnapshot>();

                try
                {
                    target = ResolveConvertTextTarget(range, selectionSnapshot);
                    if (target == null)
                    {
                        return shapes;
                    }

                    ForEachTargetShape((object)target, token, (shapeObject, typeHint) =>
                    {
                        dynamic shape = shapeObject;
                        var isHidden = SafeBool(() => !shape.Visible);
                        if (!includeHidden && isHidden)
                        {
                            return;
                        }

                        var classification = ClassifyConvertTarget(shapeObject, typeHint, new ConvertTextOptions(true, true, true, true));
                        var shapeType = typeHint ?? SafeInt(() => shape.Type);
                        shapes.Add(new CorelShapeSnapshot(
                            SafeInt(() => shape.StaticID),
                            SafeBool(() => shape.Locked),
                            isHidden,
                            classification.IsText,
                            classification.HasOutline,
                            classification.IsPresetShape,
                            shapeType,
                            HasPowerClipContainer(shapeObject)));
                    }, _logger.Warn);

                    return shapes;
                }
                finally
                {
                    ReleaseComObject(target);
                }
            }, token);
        }

        public Task<IReadOnlyList<CorelShapeSnapshot>> GetBatchLayoutShapeSnapshotsAsync(SelectionSnapshot selectionSnapshot, bool includeHidden, CancellationToken token)
        {
            return _comDispatcher.InvokeAsync<IReadOnlyList<CorelShapeSnapshot>>(() =>
            {
                dynamic? target = null;
                var shapes = new List<CorelShapeSnapshot>();

                try
                {
                    target = ResolveShapeRange(ToolRange.Selection, selectionSnapshot);
                    if (target == null)
                    {
                        return shapes;
                    }

                    ForEachBatchLayoutTargetShape((object)target, token, (shapeObject, typeHint) =>
                    {
                        dynamic shape = shapeObject;
                        var isHidden = SafeBool(() => !shape.Visible);
                        if (!includeHidden && isHidden)
                        {
                            return;
                        }

                        var classification = ClassifyConvertTarget(shapeObject, typeHint, new ConvertTextOptions(true, true, true, true));
                        var shapeType = typeHint ?? SafeInt(() => shape.Type);
                        shapes.Add(new CorelShapeSnapshot(
                            SafeInt(() => shape.StaticID),
                            SafeBool(() => shape.Locked),
                            isHidden,
                            classification.IsText,
                            classification.HasOutline,
                            classification.IsPresetShape,
                            shapeType,
                            HasPowerClipContainer(shapeObject)));
                    }, _logger.Warn);

                    return shapes;
                }
                finally
                {
                    ReleaseComObject(target);
                }
            }, token);
        }

        public Task<bool> CanResolveSelectionSnapshotAsync(SelectionSnapshot selectionSnapshot, CancellationToken token)
        {
            return _comDispatcher.InvokeAsync<bool>(() =>
            {
                dynamic? shapeRange = null;

                try
                {
                    shapeRange = ResolveSelectionSnapshotRange(selectionSnapshot);
                    if (shapeRange == null)
                    {
                        return false;
                    }

                    object shapeRangeObject = shapeRange;
                    dynamic resolvedRange = shapeRangeObject;
                    return SafeInt(() => resolvedRange.Count) == selectionSnapshot.ShapeIds.Count;
                }
                finally
                {
                    ReleaseComObject(shapeRange);
                }
            }, token);
        }

        public Task<ConvertTextResult> ConvertTextAsync(ToolRange range, SelectionSnapshot? selectionSnapshot, ConvertTextOptions options, int batchSize, Action<ConvertTextResult> progress, CancellationToken token)
        {
            return _comDispatcher.InvokeAsync<ConvertTextResult>(() =>
            {
                _logger.Info(
                    "Dynamic convert text started: range=" + range
                    + ", selectionSnapshotCount=" + (selectionSnapshot?.ShapeIds.Count ?? 0)
                    + ", includeHidden=" + options.IncludeHidden
                    + ", includeText=" + options.IncludeText
                    + ", includeOutline=" + options.IncludeOutline
                    + ", includeShape=" + options.IncludeShape);
                return ExecuteDocumentCommandGroup("Moyu.Cdr Convert Text", () =>
                {
                    var stopwatch = Stopwatch.StartNew();
                    dynamic? convertTarget = null;
                    dynamic? batchRange = null;
                    var converted = 0;
                    var skipped = 0;
                    var processed = 0;
                    var textCount = 0;
                    var outlineCount = 0;
                    var shapeCount = 0;
                    var batchQueued = 0;
                    var batchFallbackConverted = 0;
                    var powerClipConverted = 0;

                    long resolveTargetMs = 0;
                    long traverseConvertMs = 0;
                    long batchConvertMs = 0;

                    try
                    {
                        using (BeginCorelOptimizationScope("Dynamic convert text"))
                        {
                            var resolveStopwatch = Stopwatch.StartNew();
                            convertTarget = ResolveConvertTextTarget(range, selectionSnapshot);
                            resolveStopwatch.Stop();
                            resolveTargetMs = resolveStopwatch.ElapsedMilliseconds;
                            if (convertTarget == null)
                            {
                                _logger.Warn("Dynamic convert text resolved target is null.");
                                return new ConvertTextResult(0, 0, 0);
                            }

                            batchRange = CreateEmptyShapeRange(_hostContext.Application!);
                            var progressTracker = new ConvertTextProgressTracker(GetConvertTextProgressBatchSize(batchSize), -1, progress);
                            var traverseStopwatch = Stopwatch.StartNew();
                            ForEachTargetShape((object)convertTarget, token, (shapeObject, typeHint, isPowerClipContent) =>
                            {
                                dynamic shape = shapeObject;

                                if (!options.IncludeHidden && SafeBool(() => !shape.Visible))
                                {
                                    skipped++;
                                    processed++;
                                    progressTracker.ReportProcessed(converted, skipped, processed, textCount, outlineCount, shapeCount);
                                    return;
                                }

                                var classification = ClassifyConvertTarget(shapeObject, typeHint, options);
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

                                if (isPowerClipContent || batchRange == null || IsShapeLocked(shapeObject))
                                {
                                    if (ConvertShapeByOptions(shapeObject))
                                    {
                                        converted++;
                                        if (isPowerClipContent)
                                        {
                                            powerClipConverted++;
                                        }
                                    }
                                    else
                                    {
                                        skipped++;
                                    }
                                }
                                else if (TryAddShapeToRange(batchRange, shapeObject))
                                {
                                    batchQueued++;
                                }
                                else
                                {
                                    if (ConvertShapeByOptions(shapeObject))
                                    {
                                        converted++;
                                        batchFallbackConverted++;
                                    }
                                    else
                                    {
                                        skipped++;
                                    }
                                }

                                processed++;
                                progressTracker.ReportProcessed(converted, skipped, processed, textCount, outlineCount, shapeCount);
                            }, _logger.Warn);
                            traverseStopwatch.Stop();
                            traverseConvertMs = traverseStopwatch.ElapsedMilliseconds;

                            if (batchQueued > 0 && batchRange != null)
                            {
                                var batchStopwatch = Stopwatch.StartNew();
                                int fallbackConverted;
                                converted += ConvertShapeRangeByOptions(batchRange, batchQueued, token, out fallbackConverted);
                                batchFallbackConverted += fallbackConverted;
                                batchStopwatch.Stop();
                                batchConvertMs = batchStopwatch.ElapsedMilliseconds;
                                progressTracker.ReportProcessed(converted, skipped, processed, textCount, outlineCount, shapeCount);
                            }

                            var result = new ConvertTextResult(converted, skipped, processed, textCount, outlineCount, shapeCount);
                            stopwatch.Stop();
                            _logger.Info(
                                "Dynamic convert text finished: converted=" + converted
                                + ", skipped=" + skipped
                                + ", processed=" + processed
                                + ", textCount=" + textCount
                                + ", outlineCount=" + outlineCount
                                + ", shapeCount=" + shapeCount
                                + ", progressEventCount=" + progressTracker.PublishedCount
                                + ", batchQueued=" + batchQueued
                                + ", batchFallbackConverted=" + batchFallbackConverted
                                + ", powerClipConverted=" + powerClipConverted
                                + ", resolveTargetMs=" + resolveTargetMs
                                + ", traverseConvertMs=" + traverseConvertMs
                                + ", batchConvertMs=" + batchConvertMs
                                + ", elapsedMs=" + stopwatch.ElapsedMilliseconds);
                            return result;
                        }
                    }
                    finally
                    {
                        ReleaseComObject(batchRange);
                        ReleaseComObject(convertTarget);
                    }
                });
            }, token);
        }

        public Task<int> CenterObjectsAsync(SelectionSnapshot selectionSnapshot, string mode, CancellationToken token)
        {
            return _comDispatcher.InvokeAsync<int>(() =>
            {
                return ExecuteDocumentCommandGroup("Moyu.Cdr Center Objects", () =>
                {
                    dynamic? range = null;
                    dynamic? page = null;

                    try
                    {
                        range = ResolveShapeRange(ToolRange.Selection, selectionSnapshot);
                        page = _hostContext.Application?.ActivePage;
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
            return _comDispatcher.InvokeAsync<int>(() =>
            {
                return ExecuteDocumentCommandGroup("Moyu.Cdr Normalize Size", () =>
                {
                    dynamic? range = null;
                    var count = 0;

                    try
                    {
                        range = ResolveShapeRange(ToolRange.Selection, selectionSnapshot);
                        if (range == null)
                        {
                            return 0;
                        }

                        ForEachShape((object)range, token, shapeObject =>
                        {
                            dynamic shape = shapeObject;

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

        private static int CenterResolvedRange(object rangeObject, object pageObject, string mode, CancellationToken token)
        {
            dynamic activeRange = rangeObject;
            dynamic activePage = pageObject;
            var centerX = SafeDouble(() => activePage.SizeWidth) / 2;
            var centerY = SafeDouble(() => activePage.SizeHeight) / 2;

            if (mode == "individual")
            {
                var count = 0;
                ForEachShape((object)activeRange, token, shapeObject =>
                {
                    dynamic shape = shapeObject;
                    shape.CenterX = centerX;
                    shape.CenterY = centerY;
                    count++;
                });

                return count;
            }

            activeRange.CenterX = centerX;
            activeRange.CenterY = centerY;
            return SafeInt(() => activeRange.Count);
        }

        private static void ApplyNormalizeSize(object shapeObject, NormalizeSizeOptions options)
        {
            dynamic shape = shapeObject;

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
                dynamic? outline = null;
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

        private ConvertTargetClassification ClassifyConvertTarget(object shapeObject)
        {
            return ClassifyConvertTarget(shapeObject, null, new ConvertTextOptions(true, true, true, true));
        }

        private static int GetConvertTextProgressBatchSize(int configuredBatchSize)
        {
            return Math.Max(configuredBatchSize, 500);
        }

        private static int ReadConvertTargetType(object shapeObject, ConvertTextOptions options)
        {
            if (!options.IncludeText && !options.IncludeOutline && !options.IncludeShape)
            {
                return 0;
            }

            dynamic shape = shapeObject;
            return SafeInt(() => shape.Type);
        }

        private ConvertTargetClassification ClassifyConvertTarget(object shapeObject, ConvertTextOptions options)
        {
            return ClassifyConvertTarget(shapeObject, null, options);
        }

        private ConvertTargetClassification ClassifyConvertTarget(object shapeObject, int? typeHint, ConvertTextOptions options)
        {
            var type = typeHint ?? ReadConvertTargetType(shapeObject, options);
            var isText = type == 6;
            var hasOutline = !isText && HasVisibleOutline(shapeObject);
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

        private bool ConvertShapeByOptions(object shapeObject)
        {
            dynamic shape = shapeObject;
            var wasLocked = IsShapeLocked(shapeObject);
            if (wasLocked)
            {
                TrySetShapeLocked(shapeObject, false);
            }

            try
            {
                shape.ConvertToCurves();
                if (wasLocked)
                {
                    TrySetShapeLocked(shapeObject, true);
                }

                return true;
            }
            catch (Exception ex)
            {
                if (!wasLocked && TryUnlockShapeAfterConvertFailure(shapeObject))
                {
                    try
                    {
                        shape.ConvertToCurves();
                        TrySetShapeLocked(shapeObject, true);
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
                    TrySetShapeLocked(shapeObject, true);
                }

                _logger.Warn("Shape convert-to-curves skipped: " + ex.Message);
                return false;
            }
        }

        private static bool IsShapeLocked(object shapeObject)
        {
            return SafeBool(() => ((dynamic)shapeObject).Locked);
        }

        private int ConvertShapeRangeByOptions(object shapeRangeObject, int queuedCount, CancellationToken token, out int fallbackConverted)
        {
            fallbackConverted = 0;

            try
            {
                dynamic shapeRange = shapeRangeObject;
                shapeRange.ConvertToCurves();
                return queuedCount;
            }
            catch (Exception ex)
            {
                _logger.Warn("ShapeRange convert-to-curves fast path failed; falling back to per-shape conversion: " + ex.Message);
            }

            var converted = 0;
            ForEachShape(shapeRangeObject, token, shapeObject =>
            {
                if (ConvertShapeByOptions(shapeObject))
                {
                    converted++;
                }
            });

            fallbackConverted = converted;
            return converted;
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

        private bool TryUnlockShapeAfterConvertFailure(object shapeObject)
        {
            dynamic shape = shapeObject;
            if (!SafeBool(() => shape.Locked))
            {
                return false;
            }

            _logger.Info("Dynamic convert text unlocking locked shape after convert failure and keeping it unlocked: id=" + SafeInt(() => shape.StaticID));
            TrySetShapeLocked(shapeObject, false);
            return true;
        }

        private static bool HasVisibleOutline(object shapeObject)
        {
            var outline = SafeObject(() => ((dynamic)shapeObject).Outline);
            if (outline == null)
            {
                return false;
            }

            try
            {
                return SafeDouble(() => ((dynamic)outline).Width) > 0.001;
            }
            finally
            {
                ReleaseComObject(outline);
            }
        }

        public Task<int> CleanupRedundantAsync(CancellationToken token)
        {
            return _comDispatcher.InvokeAsync<int>(() =>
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
            return _comDispatcher.InvokeAsync<BatchExportDocumentInfo>(() =>
            {
                dynamic? document = null;
                try
                {
                    var app = _hostContext.Application;
                    if (app == null)
                    {
                        return new BatchExportDocumentInfo(string.Empty, string.Empty, string.Empty);
                    }

                    document = app.ActiveDocument;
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
            return _comDispatcher.InvokeAsync<BatchExportResult>(() =>
            {
                var stopwatch = Stopwatch.StartNew();
                dynamic? document = null;
                object? originalUnit = null;
                var documentUnitChanged = false;
                var exportedFiles = new List<string>();

                try
                {
                    var app = _hostContext.Application;
                    if (app == null)
                    {
                        return new BatchExportResult(0, options.OutputFolder, exportedFiles);
                    }

                    document = app.ActiveDocument;
                    if (document == null)
                    {
                        return new BatchExportResult(0, options.OutputFolder, exportedFiles);
                    }

                    documentUnitChanged = TrySetDocumentUnitToMillimeters(document, out originalUnit);
                    using (BeginCorelOptimizationScope("Dynamic batch export"))
                    {
                        var targets = EnumerateBatchExportTargets(document, options, token);
                        try
                        {
                            if (targets.Count == 0)
                            {
                                throw new InvalidOperationException("当前模式没有可导出的对象。");
                            }

                            AssignBatchExportTargetIndexes(targets);
                            for (var index = 0; index < targets.Count; index++)
                            {
                                token.ThrowIfCancellationRequested();
                                var target = targets[index];
                                var fileBaseName = CreateSafeFileBaseName(document, options, target);
                                var filePath = Path.Combine(options.OutputFolder, CreateExportFileName(fileBaseName, options, target));
                                ExportBatchExportTarget(app, document, target, filePath, options);
                                exportedFiles.Add(filePath);
                                progress(index + 1, targets.Count, filePath);
                            }
                        }
                        finally
                        {
                            ReleaseBatchExportTargets(targets);
                        }
                    }

                    stopwatch.Stop();
                    _logger.Info(
                        "Dynamic batch export finished: exported=" + exportedFiles.Count
                        + ", format=" + options.Format
                        + ", mode=" + options.Mode
                        + ", subMode=" + options.SubMode
                        + ", elapsedMs=" + stopwatch.ElapsedMilliseconds);

                    return new BatchExportResult(exportedFiles.Count, options.OutputFolder, exportedFiles);
                }
                finally
                {
                    RestoreDocumentUnit(document, originalUnit, documentUnitChanged);
                    ReleaseComObject(document);
                }
            }, token);
        }

        public Task<IReadOnlyList<FontManagerDocumentFont>> GetDocumentFontsAsync(ToolRange range, SelectionSnapshot? selectionSnapshot, CancellationToken token)
        {
            return _comDispatcher.InvokeAsync<IReadOnlyList<FontManagerDocumentFont>>(() =>
            {
                dynamic? target = null;
                try
                {
                    var app = _hostContext.Application;
                    if (app == null)
                    {
                        return Array.Empty<FontManagerDocumentFont>();
                    }

                    target = ResolveFontManagerTarget(range, selectionSnapshot);
                    if (target == null)
                    {
                        return Array.Empty<FontManagerDocumentFont>();
                    }

                    var map = new Dictionary<string, FontUsage>(StringComparer.CurrentCultureIgnoreCase);
                    ForEachTargetShape((object)target, token, (shapeObject, typeHint, _) =>
                    {
                        token.ThrowIfCancellationRequested();
                        if ((typeHint ?? SafeInt(() => ((dynamic)shapeObject).Type)) != 6)
                        {
                            return;
                        }

                        var font = ReadShapeFontFamily(shapeObject);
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
                        var pageNumber = ReadShapePageNumber(shapeObject);
                        if (pageNumber > 0)
                        {
                            usage.PageNumbers.Add(pageNumber);
                        }
                    }, _logger.Warn);

                    return map.Values
                        .OrderBy(item => item.Family, StringComparer.CurrentCultureIgnoreCase)
                        .Select(item => new FontManagerDocumentFont(item.Family, item.Count, item.PageNumbers.ToArray()))
                        .ToArray();
                }
                finally
                {
                    ReleaseComObject(target);
                }
            }, token);
        }

        public Task<string> GetSelectionTextAsync(SelectionSnapshot selectionSnapshot, CancellationToken token)
        {
            return _comDispatcher.InvokeAsync<string>(() =>
            {
                dynamic? target = null;
                try
                {
                    target = ResolveFontManagerTarget(ToolRange.Selection, selectionSnapshot);
                    if (target == null)
                    {
                        return string.Empty;
                    }

                    var values = new List<string>();
                    ForEachTargetShape((object)target, token, (shapeObject, typeHint, _) =>
                    {
                        token.ThrowIfCancellationRequested();
                        if ((typeHint ?? SafeInt(() => ((dynamic)shapeObject).Type)) != 6)
                        {
                            return;
                        }

                        var text = ReadShapeTextContent(shapeObject);
                        if (!string.IsNullOrWhiteSpace(text))
                        {
                            values.Add(text.Trim());
                        }
                    }, _logger.Warn);

                    return string.Join(System.Environment.NewLine, values).Trim();
                }
                finally
                {
                    ReleaseComObject(target);
                }
            }, token);
        }

        public Task<FontManagerApplyResult> ApplyFontAsync(FontManagerApplyOptions options, SelectionSnapshot? selectionSnapshot, CancellationToken token)
        {
            return _comDispatcher.InvokeAsync<FontManagerApplyResult>(() =>
            {
                return ExecuteDocumentCommandGroup("Moyu.Cdr Font Manager Apply", () =>
                {
                    dynamic? target = null;
                    var scanned = 0;
                    var updated = 0;

                    try
                    {
                        target = ResolveFontManagerTarget(options.Range, selectionSnapshot);
                        if (target == null)
                        {
                            return new FontManagerApplyResult(0, 0);
                        }

                        ForEachTargetShape((object)target, token, (shapeObject, typeHint, _) =>
                        {
                            token.ThrowIfCancellationRequested();
                            if ((typeHint ?? SafeInt(() => ((dynamic)shapeObject).Type)) != 6)
                            {
                                return;
                            }

                            scanned++;
                            if (!string.IsNullOrWhiteSpace(options.SourceFont))
                            {
                                var currentFont = ReadShapeFontFamily(shapeObject);
                                if (!string.Equals(currentFont, options.SourceFont, StringComparison.CurrentCultureIgnoreCase))
                                {
                                    return;
                                }
                            }

                            if (ApplyShapeFontFamily(
                                    shapeObject,
                                    options.TargetFont,
                                    options.Range == ToolRange.Selection && string.IsNullOrWhiteSpace(options.SourceFont)))
                            {
                                updated++;
                            }
                        }, _logger.Warn);

                        _logger.Info("Dynamic font manager applied font: range=" + options.Range + ", updated=" + updated + ", scanned=" + scanned);
                        return new FontManagerApplyResult(updated, scanned);
                    }
                    finally
                    {
                        ReleaseComObject(target);
                    }
                });
            }, token);
        }

        public Task<IReadOnlyList<FontManagerAvailableFont>> GetAvailableFontsAsync(CancellationToken token)
        {
            return _comDispatcher.InvokeAsync<IReadOnlyList<FontManagerAvailableFont>>(() =>
            {
                dynamic? fontList = null;
                try
                {
                    var app = _hostContext.Application;
                    if (app == null)
                    {
                        return Array.Empty<FontManagerAvailableFont>();
                    }

                    fontList = SafeObject(() => app.FontList);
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
            return _comDispatcher.InvokeAsync<FontManagerCreateDocumentFontListResult>(() =>
            {
                return ExecuteDocumentCommandGroup("Moyu.Cdr Batch Replace Font List", () =>
                {
                    object? document = null;
                    object? page = null;
                    object? layer = null;
                    object? textShape = null;

                    try
                    {
                        object? app = _hostContext.Application;
                        if (app == null || fonts.Count == 0)
                        {
                            return new FontManagerCreateDocumentFontListResult(0, fonts.Count);
                        }

                        dynamic corelApp = app;
                        document = SafeObject(() => corelApp.ActiveDocument);
                        if (document != null)
                        {
                            dynamic currentDocument = document;
                            page = SafeObject(() => currentDocument.ActivePage);
                        }

                        if (page == null)
                        {
                            page = SafeObject(() => corelApp.ActivePage);
                        }

                        if (page == null)
                        {
                            return new FontManagerCreateDocumentFontListResult(0, fonts.Count);
                        }

                        dynamic currentPage = page;
                        layer = SafeObject(() => currentPage.ActiveLayer);
                        if (layer == null && document != null)
                        {
                            dynamic currentDocument = document;
                            layer = SafeObject(() => currentDocument.ActiveLayer);
                        }

                        if (layer == null)
                        {
                            return new FontManagerCreateDocumentFontListResult(0, fonts.Count);
                        }

                        token.ThrowIfCancellationRequested();
                        TryActivateLayer(layer);
                        var pageHeight = SafeDouble(() => currentPage.SizeHeight);
                        var y = pageHeight > 0 ? pageHeight - 10 : 0;
                        dynamic currentLayer = layer;
                        textShape = SafeObject(() => currentLayer.CreateArtisticText(10, y, BuildDocumentFontListText(fonts)));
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
            return _comDispatcher.InvokeAsync<SmartTranslateApplyResult>(() =>
            {
                return ExecuteDocumentCommandGroup("Moyu.Cdr Smart Translate Apply", () =>
                {
                    dynamic? target = null;
                    var scanned = 0;
                    var updated = 0;

                    try
                    {
                        target = ResolveFontManagerTarget(ToolRange.Selection, selectionSnapshot);
                        if (target == null)
                        {
                            return new SmartTranslateApplyResult(0, 0);
                        }

                        ForEachTargetShape((object)target, token, (shapeObject, typeHint, _) =>
                        {
                            token.ThrowIfCancellationRequested();
                            if ((typeHint ?? SafeInt(() => ((dynamic)shapeObject).Type)) != 6)
                            {
                                return;
                            }

                            scanned++;
                            if (WriteShapeTextContent(shapeObject, replacementText))
                            {
                                updated++;
                            }
                        }, _logger.Warn);

                        return new SmartTranslateApplyResult(updated, scanned);
                    }
                    finally
                    {
                        ReleaseComObject(target);
                    }
                });
            }, token);
        }

        public Task<SmartTranslateInsertResult> InsertTranslatedTextAsync(string text, SelectionSnapshot? selectionSnapshot, int offsetX, int offsetY, bool deleteOriginal, string fontName, string textColor, CancellationToken token)
        {
            return _comDispatcher.InvokeAsync<SmartTranslateInsertResult>(() =>
            {
                return ExecuteDocumentCommandGroup("Moyu.Cdr Smart Translate Insert", () =>
                {
                    object? document = null;
                    object? page = null;
                    object? layer = null;
                    object? range = null;
                    object? createdRange = null;
                    object? textShape = null;

                    try
                    {
                        object? app = _hostContext.Application;
                        if (app == null || string.IsNullOrWhiteSpace(text))
                        {
                            return new SmartTranslateInsertResult(0);
                        }

                        dynamic corelApp = app;
                        document = SafeObject(() => corelApp.ActiveDocument);
                        if (document != null)
                        {
                            dynamic currentDocument = document;
                            page = SafeObject(() => currentDocument.ActivePage);
                        }

                        if (page == null)
                        {
                            page = SafeObject(() => corelApp.ActivePage);
                        }

                        if (page == null)
                        {
                            return new SmartTranslateInsertResult(0);
                        }

                        dynamic currentPage = page;
                        layer = SafeObject(() => currentPage.ActiveLayer);
                        if (layer == null && document != null)
                        {
                            dynamic currentDocument = document;
                            layer = SafeObject(() => currentDocument.ActiveLayer);
                        }

                        if (layer == null)
                        {
                            return new SmartTranslateInsertResult(0);
                        }

                        token.ThrowIfCancellationRequested();
                        TryActivateLayer(layer);
                        double x = 10;
                        var pageHeight = SafeDouble(() => currentPage.SizeHeight);
                        double y = pageHeight > 0 ? pageHeight - 24 : 0;
                        if (selectionSnapshot != null && selectionSnapshot.ShapeIds.Count > 0)
                        {
                            range = ResolveSelectionSnapshotRange(selectionSnapshot);
                            if (range == null)
                            {
                                range = SafeObject(() => corelApp.ActiveSelectionRange);
                            }

                            if (range == null || SafeInt(() => ((dynamic)range).Count) == 0)
                            {
                                return new SmartTranslateInsertResult(0);
                            }
                            else
                            {
                                x = SafeDouble(() => ((dynamic)range).LeftX) + offsetX;
                                y = SafeDouble(() => ((dynamic)range).TopY) + offsetY;
                            }
                        }

                        dynamic currentLayer = layer;
                        textShape = SafeObject(() => currentLayer.CreateArtisticText(10, y, text));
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
                                    ((dynamic)range).Delete();
                                }
                            }

                            createdRange = CreateEmptyShapeRange(app);
                            TryAddShapeToRange(createdRange, textShape);
                            CreateTemporarySelection(createdRange);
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
            return _comDispatcher.InvokeAsync<SmartTranslateInsertResult>(() =>
            {
                return ExecuteDocumentCommandGroup("Moyu.Cdr Smart OCR Layout Insert", () =>
                {
                    object? document = null;
                    object? page = null;
                    object? layer = null;
                    object? range = null;
                    object? createdRange = null;
                    object? originalUnit = null;
                    var documentUnitChanged = false;
                    var created = 0;

                    try
                    {
                        object? app = _hostContext.Application;
                        if (app == null || lines.Count == 0 || imageWidth <= 0 || imageHeight <= 0 || selectionWidth <= 0 || selectionHeight <= 0)
                        {
                            return new SmartTranslateInsertResult(0);
                        }

                        dynamic corelApp = app;
                        document = SafeObject(() => corelApp.ActiveDocument);
                        documentUnitChanged = TrySetDocumentUnitToMillimeters(document, out originalUnit);
                        if (document != null)
                        {
                            dynamic currentDocument = document;
                            page = SafeObject(() => currentDocument.ActivePage);
                        }

                        if (page == null)
                        {
                            page = SafeObject(() => corelApp.ActivePage);
                        }

                        if (page == null)
                        {
                            return new SmartTranslateInsertResult(0);
                        }

                        dynamic currentPage = page;
                        layer = SafeObject(() => currentPage.ActiveLayer);
                        if (layer == null && document != null)
                        {
                            dynamic currentDocument = document;
                            layer = SafeObject(() => currentDocument.ActiveLayer);
                        }

                        if (layer == null)
                        {
                            return new SmartTranslateInsertResult(0);
                        }

                        range = ResolveSelectionSnapshotRange(selectionSnapshot);
                        if (range == null)
                        {
                            range = SafeObject(() => corelApp.ActiveSelectionRange);
                        }

                        token.ThrowIfCancellationRequested();
                        TryActivateLayer(layer);
                        dynamic currentLayer = layer;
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
                                textShape = SafeObject(() => currentLayer.CreateArtisticText(placement.Left, placement.Top, line.Text));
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
                                createdRange ??= CreateEmptyShapeRange(app);
                                TryAddShapeToRange(createdRange, textShape);
                                created++;
                            }
                            finally
                            {
                                ReleaseComObject(textShape);
                            }
                        }

                        if (created > 0 && deleteOriginal && range != null)
                        {
                            ((dynamic)range).Delete();
                        }

                        if (created > 0 && createdRange != null)
                        {
                            CreateTemporarySelection(createdRange);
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
                dynamic? range = null;
                object? document = null;
                object? originalUnit = null;
                var documentUnitChanged = false;
                string? filePath = null;

                try
                {
                    object? app = _hostContext.Application;
                    if (app == null)
                    {
                        return new SmartTranslateCaptureResult(string.Empty, string.Empty);
                    }

                    dynamic corelApp = app;
                    document = SafeObject(() => corelApp.ActiveDocument);
                    if (document == null)
                    {
                        return new SmartTranslateCaptureResult(string.Empty, string.Empty);
                    }

                    documentUnitChanged = TrySetDocumentUnitToMillimeters(document, out originalUnit);
                    range = ResolveSelectionSnapshotRange(selectionSnapshot);
                    if (range == null)
                    {
                        range = SafeObject(() => corelApp.ActiveSelectionRange);
                    }

                    object? rangeObject = range;
                    if (rangeObject == null || SafeInt(() => ((dynamic)rangeObject).Count) == 0)
                    {
                        return new SmartTranslateCaptureResult(string.Empty, string.Empty);
                    }

                    var selectionLeft = SafeDouble(() => ((dynamic)rangeObject).LeftX);
                    var selectionTop = SafeDouble(() => ((dynamic)rangeObject).TopY);
                    var selectionWidth = SafeDouble(() => ((dynamic)rangeObject).SizeWidth);
                    var selectionHeight = SafeDouble(() => ((dynamic)rangeObject).SizeHeight);

                    token.ThrowIfCancellationRequested();
                    CreateTemporarySelection(rangeObject);
                    filePath = CreateSmartTranslateCapturePath();
                    ExportDocument(app, document, filePath, "PNG", ToolRange.Selection, new BatchExportOptions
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
                    dynamic? range = null;
                    try
                    {
                        range = ResolveSelectionSnapshotRange(selectionSnapshot);
                        if (range == null)
                        {
                            throw new InvalidOperationException("Batch layout bind selection could not resolve the current CorelDRAW selection.");
                        }

                        ForEachBatchLayoutTargetShape((object)range, token, shapeObject =>
                        {
                            token.ThrowIfCancellationRequested();
                        }, _logger.Warn);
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
            return _comDispatcher.InvokeAsync<BatchLayoutResult>(() =>
            {
                return ExecuteDocumentCommandGroup("Moyu.Cdr Batch Layout", () =>
                {
                    dynamic? document = null;
                    dynamic? templateRange = null;
                    dynamic? duplicateRange = null;
                    dynamic? page = null;
                    object? originalUnit = null;
                    var documentUnitChanged = false;

                    try
                    {
                        using (BeginCorelOptimizationScope("Dynamic batch layout"))
                        {
                            document = _hostContext.Application?.ActiveDocument;
                            documentUnitChanged = TrySetDocumentUnitToMillimeters(document, out originalUnit);

                            templateRange = ResolveShapeRange(ToolRange.Selection, selectionSnapshot);
                            if (templateRange == null)
                            {
                                return new BatchLayoutResult(0, options.Rows.Count, 0);
                            }

                            var templateWidth = Math.Max(0.001, SafeDouble(() => templateRange.SizeWidth));
                            var templateHeight = Math.Max(0.001, SafeDouble(() => templateRange.SizeHeight));
                            var originLeft = SafeDouble(() => templateRange.LeftX);
                            var originTop = SafeDouble(() => templateRange.TopY);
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
                                var layoutRangeObject = (object)templateRange;
                                if (index > 0)
                                {
                                    duplicateRange = templateRange.Duplicate();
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
                                ApplyBatchLayoutBindings(layoutRangeObject, options.Rows[index], options.Bindings, textPlaceholders, imagePlaceholders, options.ImageFit, token);
                                if (options.GroupLayouts)
                                {
                                    TryGroupBatchLayoutRange(layoutRangeObject);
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
            return _comDispatcher.InvokeAsync<BannerBatchMakeResult>(() =>
            {
                return ExecuteDocumentCommandGroup("Moyu.Cdr Banner Batch Make", () =>
                {
                    dynamic? document = null;
                    dynamic? page = null;
                    object? originalUnit = null;
                    var documentUnitChanged = false;
                    var generated = 0;
                    var total = Math.Max(0, options.TotalQuantity);
                    var startPageCount = 0;

                    try
                    {
                        using (BeginCorelOptimizationScope("Dynamic banner batch make"))
                        {
                            document = _hostContext.Application?.ActiveDocument;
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
                                    DrawBannerPage(page, row, copy + 1, options);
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

        private void DrawBannerPage(object? pageObject, BannerBatchMakeRow row, int copyIndex, BannerBatchMakeOptions options)
        {
            if (pageObject == null)
            {
                return;
            }

            var isVertical = string.Equals(row.Direction, "vertical", StringComparison.OrdinalIgnoreCase);
            var pageWidth = Math.Max(1, isVertical ? row.WidthMm : row.LengthMm);
            var pageHeight = Math.Max(1, isVertical ? row.LengthMm : row.WidthMm);
            dynamic page = pageObject;
            if (!CorelPageSizer.TryApplySize(pageObject, pageWidth, pageHeight))
            {
                throw new InvalidOperationException(
                    "CorelDRAW 无法设置横幅页面尺寸："
                    + pageWidth.ToString("0.##", CultureInfo.InvariantCulture)
                    + "x"
                    + pageHeight.ToString("0.##", CultureInfo.InvariantCulture)
                    + "mm。");
            }

            ActivateBatchLayoutPage(pageObject);

            object? layer = null;
            object? background = null;
            object? ribbon = null;
            object? border = null;
            object? text = null;
            object? signature = null;
            object? note = null;
            try
            {
                layer = ResolveBatchLayoutPageLayer(pageObject);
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
                if (isVertical)
                {
                    // 真竖排：逐字竖列，字头朝上，不做整体旋转。
                    DrawBannerVerticalText(activeLayer, row, pageWidth, pageHeight, lines, options.ConvertToCurves);
                }
                else
                {
                    var textContent = lines.Count == 0 ? row.Content : string.Join(System.Environment.NewLine, lines);
                    text = SafeObject(() => activeLayer.CreateArtisticText(pageWidth / 2, pageHeight / 2, textContent));
                    if (text == null)
                    {
                        throw new InvalidOperationException("CorelDRAW 无法创建横幅主文字。");
                    }

                    dynamic textShape = text;
                    TrySetRecognizedTextColor(textShape, row.TextColor);
                    TryCenterBannerTextInBox(textShape, pageWidth, pageHeight, lines.Count, row);
                    if (options.ConvertToCurves)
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
                        if (row.SignatureSizePt > 0)
                        {
                            TrySetRecognizedTextFontSizePoints(signatureShape, Math.Min(1600, row.SignatureSizePt));
                        }
                        else
                        {
                            TryFitRecognizedTextFontSize(signatureShape, Math.Max(5, pageHeight * 0.16));
                        }
                        TryCenterShape(signatureShape, x, Math.Max(8, pageHeight * 0.18));
                        if (options.ConvertToCurves)
                        {
                            TryConvertShapeToCurves(signatureShape);
                        }
                    }
                }

                if (options.ShowNote)
                {
                    DrawBannerNote(activeLayer, row, copyIndex, pageWidth, pageHeight, options);
                }

                if (row.InnerBorderMm > 0)
                {
                    DrawBannerInnerBorder(activeLayer, pageWidth, pageHeight, row.InnerBorderMm);
                }

                DrawBannerCutMarks(activeLayer, pageWidth, pageHeight, options.CutMarkMm);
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
        /// 真竖排：逐字生成竖列，字头朝上，cols 列整体居中于文字区。
        /// 不做整体 RotationAngle 旋转，避免变成"横排旋转 90 度"。
        /// </summary>
        private void DrawBannerVerticalText(
            dynamic activeLayer,
            BannerBatchMakeRow row,
            double pageWidth,
            double pageHeight,
            IReadOnlyList<string> lines,
            bool convertToCurves)
        {
            var columns = BannerLayoutRules.BuildVerticalColumns(lines);
            if (columns.Count == 0)
            {
                throw new InvalidOperationException("CorelDRAW 横幅主文字内容为空，无法竖排。");
            }

            var area = BannerLayoutRules.ResolveTextArea(
                pageWidth,
                pageHeight,
                row.MarginHorizontalMm,
                row.MarginVerticalMm);

            var columnCount = columns.Count;
            var maxChars = columns.Max(column => column.Length);
            var cellSize = Math.Min(area.Width / Math.Max(1, columnCount), area.Height / Math.Max(1, maxChars));
            cellSize = Math.Max(1, cellSize);

            var fontSize = row.TextSizePt > 0
                ? Math.Min(1600, Math.Max(1, row.TextSizePt))
                : BannerTextLayout.ConvertMmToPoints(cellSize * 0.92);

            var totalWidth = cellSize * columnCount;
            var startX = area.X + (area.Width - totalWidth) / 2d;

            for (var columnIndex = 0; columnIndex < columnCount; columnIndex++)
            {
                var column = columns[columnIndex];
                var columnHeight = cellSize * column.Length;
                var startY = area.Y + (area.Height + columnHeight) / 2d;
                var x = startX + cellSize * (columnIndex + 0.5);

                for (var charIndex = 0; charIndex < column.Length; charIndex++)
                {
                    var character = column[charIndex];
                    if (char.IsWhiteSpace(character))
                    {
                        continue;
                    }

                    object? shape = null;
                    try
                    {
                        shape = SafeObject(() => activeLayer.CreateArtisticText(x, startY - cellSize * charIndex, character.ToString()));
                        if (shape == null)
                        {
                            continue;
                        }

                        dynamic shapeDynamic = shape;
                        TrySetRecognizedTextColor(shapeDynamic, row.TextColor);
                        TrySetRecognizedTextFontSizePoints(shapeDynamic, fontSize);
                        TryCenterShape(shapeDynamic, x, startY - cellSize * charIndex);
                        if (convertToCurves)
                        {
                            TryConvertShapeToCurves(shapeDynamic);
                        }
                    }
                    finally
                    {
                        ReleaseComObject(shape);
                    }
                }
            }
        }

        private void DrawBannerNote(
            dynamic activeLayer,
            BannerBatchMakeRow row,
            int copyIndex,
            double pageWidth,
            double pageHeight,
            BannerBatchMakeOptions options)
        {
            var text = BannerLayoutRules.RenderNoteTemplate(
                options.NoteTemplate,
                row.LengthMm,
                row.WidthMm,
                row.Quantity,
                row.Content,
                row.Direction,
                copyIndex,
                row.Signature);

            var anchor = BannerLayoutRules.ResolveNoteAnchor(options.NotePosition);
            object? note = null;
            try
            {
                note = SafeObject(() => activeLayer.CreateArtisticText(pageWidth * anchor.X, pageHeight * anchor.Y, text));
                if (note == null)
                {
                    throw new InvalidOperationException("CorelDRAW 无法创建横幅备注。");
                }

                dynamic noteShape = note;
                TrySetRecognizedTextColor(noteShape, "#333333");
                var notePoints = options.NoteSizePt > 0 ? options.NoteSizePt : 5;
                TrySetRecognizedTextFontSizePoints(noteShape, notePoints);

                var x = pageWidth * anchor.X;
                var y = pageHeight * anchor.Y;
                if (anchor.AlignRight)
                {
                    x = pageWidth - SafeDouble(() => noteShape.SizeWidth) - 4;
                }
                else if (Math.Abs(anchor.X - 0.02) < 0.001)
                {
                    x = 4;
                }

                if (anchor.AlignBottom)
                {
                    y = 4;
                }
                else if (Math.Abs(anchor.Y - 0.98) < 0.001)
                {
                    y = pageHeight - SafeDouble(() => noteShape.SizeHeight) - 4;
                }

                TryCenterShape(noteShape, x + SafeDouble(() => noteShape.SizeWidth) / 2d, y + SafeDouble(() => noteShape.SizeHeight) / 2d);
            }
            finally
            {
                ReleaseComObject(note);
            }
        }

        private static void DrawBannerInnerBorder(dynamic layer, double pageWidth, double pageHeight, double insetMm)
        {
            var inset = Math.Max(0, insetMm);
            if (inset <= 0 || inset * 2 >= Math.Min(pageWidth, pageHeight))
            {
                return;
            }

            object? border = null;
            try
            {
                border = CreateBannerRectangle(layer, inset, inset, pageWidth - inset * 2, pageHeight - inset * 2);
                if (border == null)
                {
                    return;
                }

                TrySetBannerOutline(border, "#000000", 0.2);
                TryRemoveBannerFill(border);
            }
            finally
            {
                ReleaseComObject(border);
            }
        }

        /// <summary>
        /// CorelDRAW 的 CreateRectangle2 第 2 个参数是矩形「底边」的 Y（Y 轴向上），
        /// 并从该底边向上延伸 height。早期实现把它当成顶边并传入 pageHeight，
        /// 结果底色矩形落在页面 0~H 之外（实测 B=700/T=1400），与文字彻底分离。
        /// </summary>
        private static object? CreateBannerRectangle(dynamic layer, double left, double bottom, double width, double height)
        {
            var rectangle = SafeObject(() => layer.CreateRectangle2(left, bottom, width, height));
            return rectangle ?? SafeObject(() => layer.CreateRectangle(left, bottom + height, left + width, bottom));
        }

        /// <summary>
        /// 主文字同时受页面可用宽度和单行目标高度约束，长内容不再横向溢出。
        /// </summary>
        private static void TryCenterBannerTextInBox(dynamic shape, double pageWidth, double pageHeight, int lineCount, BannerBatchMakeRow row)
        {
            var area = BannerLayoutRules.ResolveTextArea(pageWidth, pageHeight, row.MarginHorizontalMm, row.MarginVerticalMm);
            var maxHeight = area.Height;
            if (lineCount > 1)
            {
                maxHeight = Math.Max(8, maxHeight / (lineCount * Math.Max(0.6, row.LineSpacing)));
            }

            if (row.TextSizePt > 0)
            {
                TrySetRecognizedTextFontSizePoints(shape, Math.Min(1600, row.TextSizePt));
            }
            else
            {
                BannerTextLayout.FitFontSizeToBox(shape, area.Width, maxHeight);
            }

            TryCenterShape(shape, area.X + area.Width / 2d, area.Y + area.Height / 2d);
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

        private bool TrySetDocumentUnitToMillimeters(object? document, out object? originalUnit)
        {
            originalUnit = null;
            if (document == null)
            {
                return false;
            }

            try
            {
                dynamic dynamicDocument = document;
                originalUnit = dynamicDocument.Unit;
                dynamicDocument.Unit = 3;
                return true;
            }
            catch (Exception ex)
            {
                _logger.Warn("Batch layout could not switch document unit to millimeters: " + ex.Message);
                return false;
            }
        }

        private void RestoreDocumentUnit(object? document, object? originalUnit, bool changed)
        {
            if (!changed || document == null || originalUnit == null)
            {
                return;
            }

            try
            {
                ((dynamic)document).Unit = originalUnit;
            }
            catch (Exception ex)
            {
                _logger.Warn("Batch layout could not restore document unit: " + ex.Message);
            }
        }

        private static void MoveRangeTo(object rangeObject, double targetLeft, double targetTop, double fallbackLeft, double fallbackTop)
        {
            dynamic range = rangeObject;
            var currentLeft = SafeDouble(() => range.LeftX);
            var currentTop = SafeDouble(() => range.TopY);
            if (Math.Abs(currentLeft) < 0.0001 && Math.Abs(currentTop) < 0.0001)
            {
                currentLeft = fallbackLeft;
                currentTop = fallbackTop;
            }

            range.Move(targetLeft - currentLeft, targetTop - currentTop);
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

        private dynamic? ResolveBatchLayoutPage(int pageNumber)
        {
            var app = _hostContext.Application;
            if (app == null)
            {
                return null;
            }

            dynamic? document = null;
            dynamic? pages = null;

            try
            {
                document = app.ActiveDocument;
                if (document == null || pageNumber < 1)
                {
                    return app.ActivePage;
                }

                dynamic activeDocument = document!;
                pages = SafeObject(() => activeDocument.Pages);
                if (pages == null)
                {
                    return app.ActivePage;
                }

                dynamic? page = TryGetBatchLayoutPage(pages, pageNumber);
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
                return app.ActivePage;
            }
            finally
            {
                ReleaseComObject(pages);
                ReleaseComObject(document);
            }
        }

        private dynamic? EnsureBatchLayoutPage(object documentObject, int pageNumber, ref dynamic? pages)
        {
            var currentPages = pages;
            var pageCount = currentPages == null ? 0 : SafeInt(() => ((dynamic)currentPages).Count);
            var addCount = pageCount > 0 ? Math.Max(0, pageNumber - pageCount) : Math.Max(0, pageNumber - 1);
            if (addCount == 0)
            {
                addCount = 1;
            }

            for (var attempt = 0; attempt < addCount + 2; attempt++)
            {
                TryAddBatchLayoutPage(documentObject);
                ReleaseComObject(pages);
                pages = SafeObject(() => ((dynamic)documentObject).Pages);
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

        private void TryAddBatchLayoutPage(object documentObject)
        {
            object? result = null;
            try
            {
                result = SafeObject(() => ((dynamic)documentObject).AddPages(1));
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
                result = SafeObject(() => ((dynamic)documentObject).InsertPages(1));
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

        private static dynamic? TryGetBatchLayoutPage(object pagesObject, int pageNumber)
        {
            if (pageNumber < 1)
            {
                return null;
            }

            var page = SafeObject(() => ((dynamic)pagesObject).Item(pageNumber));
            if (page != null)
            {
                return page;
            }

            return SafeObject(() => ((dynamic)pagesObject)[pageNumber]);
        }

        private static void ActivateBatchLayoutPage(object? pageObject)
        {
            if (pageObject == null)
            {
                return;
            }

            try
            {
                ((dynamic)pageObject).Activate();
            }
            catch
            {
            }
        }

        private void MoveRangeToPageLayer(object rangeObject, object? pageObject)
        {
            if (pageObject == null)
            {
                return;
            }

            dynamic? layer = null;
            try
            {
                dynamic page = pageObject;
                if (page == null)
                {
                    return;
                }

                ActivateBatchLayoutPage(pageObject);
                layer = ResolveBatchLayoutPageLayer(pageObject);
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

        private object? ResolveBatchLayoutPageLayer(object pageObject)
        {
            dynamic page = pageObject;
            var activeLayer = SafeObject(() => page.ActiveLayer);
            if (activeLayer != null)
            {
                return activeLayer;
            }

            dynamic? layers = null;
            try
            {
                layers = SafeObject(() => page.Layers);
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
            object rangeObject,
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

            var rangeLeft = SafeDouble(() => ((dynamic)rangeObject).LeftX);
            var rangeTop = SafeDouble(() => ((dynamic)rangeObject).TopY);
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

            ForEachBatchLayoutTargetShape(rangeObject, token, (shapeObject, typeHint) =>
            {
                var type = typeHint ?? SafeInt(() => ((dynamic)shapeObject).Type);
                if (type != 6)
                {
                    ApplyBatchLayoutImageBindings(rangeObject, shapeObject, row, bindings, imagePlaceholders, rangeLeft, rangeTop, imageFit, appliedImageFields);
                    return;
                }

                ReplaceTextPlaceholders(shapeObject, row, bindings, textPlaceholders, rangeLeft, rangeTop);
                ApplyBatchLayoutImageBindings(rangeObject, shapeObject, row, bindings, imagePlaceholders, rangeLeft, rangeTop, imageFit, appliedImageFields);
            }, _logger.Warn);

            foreach (var field in imageBindingFields)
            {
                if (!appliedImageFields.Contains(field))
                {
                    _logger.Warn("Batch layout image placeholder was not matched in duplicated template: field='" + field + "'.");
                }
            }
        }

        private void TryGroupBatchLayoutRange(object rangeObject)
        {
            if (SafeInt(() => ((dynamic)rangeObject).Count) <= 1)
            {
                return;
            }

            dynamic? group = null;
            try
            {
                group = SafeObject(() => ((dynamic)rangeObject).Group());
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

        private void MarkBatchLayoutTextPlaceholder(object shapeObject, string marker)
        {
            dynamic shape = shapeObject;
            dynamic? text = null;
            dynamic? story = null;

            try
            {
                text = SafeObject(() => shape.Text);
                if (text == null)
                {
                    return;
                }

                story = SafeObject(() => text.Story);
                if (story != null)
                {
                    story.Text = marker;
                }
                else
                {
                    text.Contents = marker;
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
            object shapeObject,
            IDictionary<string, string> row,
            IReadOnlyList<BatchLayoutBinding> bindings,
            IReadOnlyList<BatchLayoutTextPlaceholder> textPlaceholders,
            double rangeLeft,
            double rangeTop)
        {
            dynamic shape = shapeObject;
            dynamic? text = null;
            dynamic? story = null;

            try
            {
                text = SafeObject(() => shape.Text);
                if (text == null)
                {
                    return;
                }

                story = SafeObject(() => text.Story);
                var current = story != null
                    ? SafeString(() => story.Text)
                    : SafeString(() => text.Contents);

                var next = ResolveBoundTextValue(shapeObject, current, row, bindings, textPlaceholders, rangeLeft, rangeTop);
                if (next == null || next == current)
                {
                    return;
                }

                if (story != null)
                {
                    story.Text = next;
                }
                else
                {
                    text.Contents = next;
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
            object layoutRangeObject,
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
                            TryAddImportedObjectToLayoutRange(layoutRangeObject, importResult.ShapeToAdd);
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
            object templateRange,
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
                    dynamic? shapeObject = null;

                    try
                    {
                        shapeObject = FindShapeByStaticId(shapeId);
                        if (shapeObject == null)
                        {
                            _logger.Warn("Batch layout text placeholder shape not found: field='" + binding.Field + "', shapeId=" + shapeId);
                            continue;
                        }

                        placeholders.Add(CreateBatchLayoutTextPlaceholder(binding.Field, shapeObject, templateLeft, templateTop));
                    }
                    finally
                    {
                        ReleaseComObject(shapeObject);
                    }
                }
            }

            return placeholders;
        }

        private static BatchLayoutTextPlaceholder CreateBatchLayoutTextPlaceholder(
            string field,
            object shapeObject,
            double templateLeft,
            double templateTop)
        {
            dynamic shape = shapeObject;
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
            object templateRange,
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
                    dynamic? shapeObject = null;

                    try
                    {
                        shapeObject = FindShapeByStaticId(shapeId);
                        if (shapeObject == null)
                        {
                            _logger.Warn("Batch layout image placeholder shape not found: field='" + binding.Field + "', shapeId=" + shapeId);
                            continue;
                        }

                        placeholders.Add(CreateBatchLayoutImagePlaceholder(
                            binding.Field,
                            shapeObject,
                            SafeInt(() => ((dynamic)shapeObject).Type),
                            templateLeft,
                            templateTop));
                        resolvedShapeIds.Add(shapeId);
                    }
                    finally
                    {
                        ReleaseComObject(shapeObject);
                    }
                }
            }

            ForEachBatchLayoutTargetShape(templateRange, token, (shapeObject, typeHint) =>
            {
                var shapeId = SafeInt(() => ((dynamic)shapeObject).StaticID);
                if (shapeId == 0 || resolvedShapeIds.Contains(shapeId))
                {
                    return;
                }

                foreach (var binding in imageBindings)
                {
                    if (!ContainsShapeId(binding.ShapeIds, shapeId)
                        && !IsImagePlaceholder(shapeObject, binding.Field))
                    {
                        continue;
                    }

                    var placeholder = CreateBatchLayoutImagePlaceholder(
                        binding.Field,
                        shapeObject,
                        typeHint ?? SafeInt(() => ((dynamic)shapeObject).Type),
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
            object shapeObject,
            int shapeType,
            double templateLeft,
            double templateTop)
        {
            dynamic shape = shapeObject;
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

            var relativeLeft = SafeDouble(() => ((dynamic)shapeObject).LeftX) - rangeLeft;
            var relativeTop = SafeDouble(() => ((dynamic)shapeObject).TopY) - rangeTop;
            var width = SafeDouble(() => ((dynamic)shapeObject).SizeWidth);
            var height = SafeDouble(() => ((dynamic)shapeObject).SizeHeight);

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

            var relativeLeft = SafeDouble(() => ((dynamic)shapeObject).LeftX) - rangeLeft;
            var relativeTop = SafeDouble(() => ((dynamic)shapeObject).TopY) - rangeTop;
            var width = SafeDouble(() => ((dynamic)shapeObject).SizeWidth);
            var height = SafeDouble(() => ((dynamic)shapeObject).SizeHeight);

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
            dynamic? page = null;
            dynamic? layer = null;
            dynamic? imported = null;
            string? optimizedImagePath = null;

            try
            {
                dynamic placeholder = placeholderObject;
                layer = SafeObject(() => placeholder.Layer);
                page = SafeObject(() => placeholder.Layer.Page) ?? _hostContext.Application?.ActivePage;
                if (page == null)
                {
                    return null;
                }

                if (layer == null)
                {
                    layer = ResolveBatchLayoutPageLayer(page);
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

        private void TryAddImportedObjectToLayoutRange(object layoutRangeObject, object importedObject)
        {
            try
            {
                if (TryReadShapeType(importedObject, out _))
                {
                    AddShapeToRange(layoutRangeObject, importedObject);
                    return;
                }

                ForEachShape(importedObject, CancellationToken.None, shapeObject => AddShapeToRange(layoutRangeObject, shapeObject));
            }
            catch (Exception ex)
            {
                _logger.Warn("Batch layout imported image could not be added to layout group: " + ex.Message);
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
                var boxWidthMm = Math.Max(1, SafeDouble(() => ((dynamic)placeholderObject).SizeWidth));
                var boxHeightMm = Math.Max(1, SafeDouble(() => ((dynamic)placeholderObject).SizeHeight));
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

            using (var source = Image.FromFile(imagePath))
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
                var preserveAlpha = Image.IsAlphaPixelFormat(source.PixelFormat);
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

        private static void SaveJpeg(Image image, string path, long quality)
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
            var app = _hostContext.Application;
            if (app == null)
            {
                return null;
            }

            var options = SafeObject(() => app.CreateStructImportOptions());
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

        private static int MapImportFilter(string imagePath)
        {
            switch ((Path.GetExtension(imagePath) ?? string.Empty).TrimStart('.').ToUpperInvariant())
            {
                case "PNG":
                    return 802;
                case "JPG":
                case "JPEG":
                    return 774;
                case "TIF":
                case "TIFF":
                    return 772;
                case "WEBP":
                    return 825;
                case "BMP":
                    return 769;
                default:
                    return 0;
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

                var app = _hostContext.Application;
                var activeSelection = app == null ? null : SafeObject(() => app.ActiveSelectionRange);
                if (activeSelection != null && SafeInt(() => ((dynamic)activeSelection).Count) > 0)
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
                ForEachComItem(shapes, CancellationToken.None, item =>
                {
                    var shapeId = SafeInt(() => ((dynamic)item).StaticID);
                    if (shapeId > 0)
                    {
                        result.Add(shapeId);
                    }
                });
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
                        var shapeId = SafeInt(() => ((dynamic)item).StaticID);
                        if (shapeId > 0 && !beforeShapeIds.Contains(shapeId))
                        {
                            return item;
                        }

                        ReleaseComObject(item);
                    }

                    return null;
                }

                dynamic collection = shapes;
                var count = SafeInt(() => collection.Count);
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

                        var shapeId = SafeInt(() => ((dynamic)item).StaticID);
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
            var boxWidth = Math.Max(0.001, SafeDouble(() => placeholder.SizeWidth));
            var boxHeight = Math.Max(0.001, SafeDouble(() => placeholder.SizeHeight));
            var imageWidth = Math.Max(0.001, SafeDouble(() => imported.SizeWidth));
            var imageHeight = Math.Max(0.001, SafeDouble(() => imported.SizeHeight));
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

            imported.CenterX = SafeDouble(() => placeholder.CenterX);
            imported.CenterY = SafeDouble(() => placeholder.CenterY);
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

        private int DeleteActivePageGuides(CancellationToken token)
        {
            dynamic? page = null;
            dynamic? guidelines = null;
            dynamic? guides = null;

            try
            {
                page = _hostContext.Application?.ActivePage;
                if (page == null)
                {
                    return 0;
                }

                var removed = 0;
                guidelines = SafeObject(() => page.Guidelines);
                removed += DeleteCollectionItems(guidelines, token);

                guides = SafeObject(() => page.Guides);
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
            dynamic? document = null;
            dynamic? pages = null;
            var removed = 0;

            try
            {
                document = _hostContext.Application?.ActiveDocument;
                if (document == null)
                {
                    return 0;
                }

                pages = document.Pages;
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
                                if (SafeBool(() => !layer.Visible) && IsLayerEmpty(layer))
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
            dynamic? range = null;
            var removed = 0;

            try
            {
                range = ResolveShapeRange(ToolRange.Document, null);
                if (range == null)
                {
                    return 0;
                }

                ForEachShape((object)range, token, shapeObject =>
                {
                    dynamic shape = shapeObject;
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

        private dynamic? ResolveShapeRange(ToolRange range, SelectionSnapshot? selectionSnapshot)
        {
            var app = _hostContext.Application;
            if (app == null)
            {
                return null;
            }

            switch (range)
            {
                case ToolRange.Selection:
                    return selectionSnapshot != null && selectionSnapshot.ShapeIds.Count > 0
                        ? ResolveSelectionSnapshotRange(selectionSnapshot)
                        : app.ActiveSelectionRange;
                case ToolRange.CurrentPage:
                    return ResolveCurrentPageShapeRange(app);
                case ToolRange.Document:
                    return ResolveDocumentShapeRange(app);
                default:
                    return null;
            }
        }

        private List<DynamicBatchExportTarget> EnumerateBatchExportTargets(object documentObject, BatchExportOptions options, CancellationToken token)
        {
            var targets = new List<DynamicBatchExportTarget>();
            if (string.Equals(options.Mode, "page", StringComparison.OrdinalIgnoreCase))
            {
                EnumeratePageBatchExportTargets(documentObject, options, targets, token);
            }
            else
            {
                EnumerateSelectionBatchExportTargets(options, targets, token);
            }

            return targets;
        }

        private void EnumerateSelectionBatchExportTargets(BatchExportOptions options, IList<DynamicBatchExportTarget> targets, CancellationToken token)
        {
            var app = _hostContext.Application;
            var shapeIds = options.SelectionShapeIds ?? Array.Empty<int>();
            if (shapeIds.Count == 0)
            {
                return;
            }

            if (string.Equals(options.SubMode, "whole", StringComparison.OrdinalIgnoreCase))
            {
                targets.Add(DynamicBatchExportTarget.Selection(shapeIds));
                return;
            }

            dynamic? activeSelection = null;
            try
            {
                activeSelection = app == null ? null : SafeObject(() => app.ActiveSelectionRange);
                if (activeSelection != null)
                {
                    EnumerateRangeTopLevelBatchExportTargets(app, activeSelection, options.SubMode, null, targets, token);
                    if (targets.Count > 0)
                    {
                        return;
                    }
                }
            }
            finally
            {
                ReleaseComObject(activeSelection);
            }

            foreach (var shapeId in shapeIds)
            {
                token.ThrowIfCancellationRequested();
                dynamic? shape = null;
                try
                {
                    shape = FindShapeByStaticId(shapeId);
                    if (shape == null)
                    {
                        continue;
                    }

                    AddBatchExportShapeTarget(app, shape, options.SubMode, null, targets);
                }
                finally
                {
                    ReleaseComObject(shape);
                }
            }
        }

        private void EnumeratePageBatchExportTargets(object documentObject, BatchExportOptions options, IList<DynamicBatchExportTarget> targets, CancellationToken token)
        {
            dynamic document = documentObject;
            dynamic? pages = null;

            try
            {
                pages = document.Pages;
                var pageCount = SafeInt(() => pages.Count);
                var pageFrom = Math.Max(1, options.PageFrom ?? 1);
                var pageTo = Math.Min(pageCount, options.PageTo ?? pageCount);
                if (pageFrom > pageTo)
                {
                    return;
                }

                for (var pageIndex = pageFrom; pageIndex <= pageTo; pageIndex++)
                {
                    token.ThrowIfCancellationRequested();
                    if (string.Equals(options.SubMode, "whole", StringComparison.OrdinalIgnoreCase))
                    {
                        targets.Add(DynamicBatchExportTarget.Page(pageIndex));
                        continue;
                    }

                    dynamic? page = null;
                    dynamic? shapes = null;
                    try
                    {
                        page = pages.Item(pageIndex);
                        shapes = SafeObject(() => page.Shapes);
                        object? shapesObject = shapes;
                        EnumerateShapeCollectionBatchExportTargets(_hostContext.Application, shapesObject, options.SubMode, pageIndex, targets, token);
                    }
                    finally
                    {
                        ReleaseComObject(shapes);
                        ReleaseComObject(page);
                    }
                }
            }
            finally
            {
                ReleaseComObject(pages);
            }
        }

        private void ExportBatchExportTarget(object applicationObject, object documentObject, DynamicBatchExportTarget target, string filePath, BatchExportOptions options)
        {
            if (target.IsWholePage)
            {
                ActivatePage(documentObject, target.PageIndex.GetValueOrDefault());
                ExportDocument(applicationObject, documentObject, filePath, options.Format, ToolRange.CurrentPage, options);
                return;
            }

            dynamic? range = null;
            var ownsRange = true;
            try
            {
                if (target.PageIndex.HasValue)
                {
                    ActivatePage(documentObject, target.PageIndex.Value);
                }

                if (target.RangeObject != null)
                {
                    range = target.RangeObject;
                    ownsRange = false;
                }
                else
                {
                    range = ResolveBatchExportTargetRange(applicationObject, target);
                }

                object? rangeObject = range;
                if (rangeObject == null || SafeInt(() => ((dynamic)rangeObject).Count) == 0)
                {
                    throw new InvalidOperationException("导出对象已失效。");
                }

                CreateTemporarySelection(rangeObject);
                ExportDocument(applicationObject, documentObject, filePath, options.Format, ToolRange.Selection, options);
            }
            finally
            {
                if (ownsRange)
                {
                    ReleaseComObject(range);
                }
            }
        }

        private dynamic? ResolveBatchExportTargetRange(object applicationObject, DynamicBatchExportTarget target)
        {
            if (target.PreferActiveSelection)
            {
                var activeSelection = SafeObject(() => ((dynamic)applicationObject).ActiveSelectionRange);
                if (activeSelection != null)
                {
                    if (SafeInt(() => ((dynamic)activeSelection).Count) > 0)
                    {
                        return activeSelection;
                    }

                    ReleaseComObject(activeSelection);
                }
            }

            return ResolveSelectionSnapshotRange(new SelectionSnapshot(target.ShapeIds));
        }

        private void ActivatePage(object documentObject, int pageIndex)
        {
            dynamic document = documentObject;
            dynamic? pages = null;
            dynamic? page = null;
            try
            {
                pages = document.Pages;
                page = pages.Item(pageIndex);
                page.Activate();
            }
            finally
            {
                ReleaseComObject(page);
                ReleaseComObject(pages);
            }
        }

        private void CreateTemporarySelection(object rangeObject)
        {
            try
            {
                ((dynamic)rangeObject).CreateSelection();
            }
            catch (Exception ex)
            {
                _logger.Warn("Batch export could not create temporary selection: " + ex.Message);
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

        private void EnumerateRangeTopLevelBatchExportTargets(
            object? applicationObject,
            object rangeObject,
            string subMode,
            int? pageIndex,
            IList<DynamicBatchExportTarget> targets,
            CancellationToken token)
        {
            dynamic? shapes = null;
            try
            {
                shapes = SafeObject(() => ((dynamic)rangeObject).Shapes);
                EnumerateShapeCollectionBatchExportTargets(applicationObject, shapes, subMode, pageIndex, targets, token);
            }
            finally
            {
                ReleaseComObject(shapes);
            }
        }

        private void EnumerateShapeCollectionBatchExportTargets(
            object? applicationObject,
            object? shapesObject,
            string subMode,
            int? pageIndex,
            IList<DynamicBatchExportTarget> targets,
            CancellationToken token)
        {
            ForEachTopLevelShape(shapesObject, token, shapeObject =>
            {
                AddBatchExportShapeTarget(applicationObject, shapeObject, subMode, pageIndex, targets);
            });
        }

        private void AddBatchExportShapeTarget(object? applicationObject, object shapeObject, string subMode, int? pageIndex, IList<DynamicBatchExportTarget> targets)
        {
            if (string.Equals(subMode, "group", StringComparison.OrdinalIgnoreCase) && !IsGroupShape(shapeObject))
            {
                return;
            }

            if (applicationObject == null)
            {
                return;
            }

            dynamic? range = null;
            try
            {
                range = CreateEmptyShapeRange(applicationObject);
                AddShapeToRange(range, shapeObject);
                if (SafeInt(() => range.Count) <= 0)
                {
                    ReleaseComObject(range);
                    return;
                }

                object rangeObject = range;
                targets.Add(DynamicBatchExportTarget.Range(rangeObject, pageIndex));
                range = null;
            }
            catch (Exception ex)
            {
                _logger.Warn("Batch export skipped one split target: " + ex.Message);
                ReleaseComObject(range);
            }
        }

        private static void ForEachTopLevelShape(object? shapesObject, CancellationToken token, Action<object> action)
        {
            if (shapesObject == null)
            {
                return;
            }

            if (shapesObject is System.Collections.IEnumerable enumerable)
            {
                foreach (object shape in enumerable)
                {
                    token.ThrowIfCancellationRequested();
                    try
                    {
                        action(shape);
                    }
                    finally
                    {
                        ReleaseComObject(shape);
                    }
                }

                return;
            }

            dynamic shapes = shapesObject;
            var count = SafeInt(() => shapes.Count);
            for (var index = 1; index <= count; index++)
            {
                token.ThrowIfCancellationRequested();
                object? shape = null;
                try
                {
                    shape = shapes.Item(index);
                    if (shape != null)
                    {
                        action(shape);
                    }
                }
                finally
                {
                    ReleaseComObject(shape);
                }
            }
        }

        private static bool IsGroupShape(object shapeObject)
        {
            if (SafeInt(() => ((dynamic)shapeObject).Type) == 7)
            {
                return true;
            }

            var shapes = SafeObject(() => ((dynamic)shapeObject).Shapes);
            if (shapes == null)
            {
                return false;
            }

            try
            {
                return SafeInt(() => ((dynamic)shapes).Count) > 0;
            }
            finally
            {
                ReleaseComObject(shapes);
            }
        }

        private static void AssignBatchExportTargetIndexes(IList<DynamicBatchExportTarget> targets)
        {
            for (var index = 0; index < targets.Count; index++)
            {
                targets[index].Index = index + 1;
            }
        }

        private static void ReleaseBatchExportTargets(IEnumerable<DynamicBatchExportTarget> targets)
        {
            foreach (var target in targets)
            {
                target.Release();
            }
        }

        private static string CreateExportFileName(string baseName, BatchExportOptions options, DynamicBatchExportTarget target)
        {
            return baseName + "." + GetExportExtension(options.Format);
        }

        private sealed class DynamicBatchExportTarget
        {
            private DynamicBatchExportTarget(IReadOnlyList<int> shapeIds, int? pageIndex, bool preferActiveSelection, object? rangeObject, bool isWholePage)
            {
                ShapeIds = shapeIds;
                PageIndex = pageIndex;
                PreferActiveSelection = preferActiveSelection;
                RangeObject = rangeObject;
                IsWholePage = isWholePage;
            }

            public int Index { get; set; }
            public IReadOnlyList<int> ShapeIds { get; }
            public int? PageIndex { get; }
            public bool PreferActiveSelection { get; }
            public object? RangeObject { get; private set; }
            public bool IsWholePage { get; }

            public static DynamicBatchExportTarget Selection(IReadOnlyList<int> shapeIds)
            {
                return new DynamicBatchExportTarget(new List<int>(shapeIds), null, true, null, false);
            }

            public static DynamicBatchExportTarget Shape(int shapeId, int? pageIndex = null)
            {
                return new DynamicBatchExportTarget(new[] { shapeId }, pageIndex, false, null, false);
            }

            public static DynamicBatchExportTarget Range(object rangeObject, int? pageIndex = null)
            {
                return new DynamicBatchExportTarget(Array.Empty<int>(), pageIndex, false, rangeObject, false);
            }

            public static DynamicBatchExportTarget Page(int pageIndex)
            {
                return new DynamicBatchExportTarget(Array.Empty<int>(), pageIndex, false, null, true);
            }

            public void Release()
            {
                ReleaseComObject(RangeObject);
                RangeObject = null;
            }
        }

        private void ExportDocument(object applicationObject, object documentObject, string filePath, string format, ToolRange range)
        {
            ExportDocument(applicationObject, documentObject, filePath, format, range, new BatchExportOptions { Format = format });
        }

        private void ExportDocument(object applicationObject, object documentObject, string filePath, string format, ToolRange range, BatchExportOptions options)
        {
            if (IsPdfFormat(format))
            {
                PublishPdfDocument(documentObject, filePath, range);
                return;
            }

            ExportImageDocument(applicationObject, documentObject, filePath, MapExportFilter(format), MapExportRange(range), options);
        }

        private void PublishPdfDocument(object documentObject, string filePath, ToolRange range)
        {
            dynamic document = documentObject;
            dynamic? pdfSettings = null;
            int? previousPublishRange = null;
            bool? previousUsePageBoundingBox = null;

            try
            {
                pdfSettings = document.PDFSettings;
                previousPublishRange = SafeInt(() => (int)pdfSettings.PublishRange);
                previousUsePageBoundingBox = SafeBool(() => pdfSettings.UsePageBoundingBox);
                pdfSettings.PublishRange = MapPdfExportRange(range);
                pdfSettings.UsePageBoundingBox = true;
                document.PublishToPDF(filePath);

                _logger.Info(
                    "CorelDRAW PublishToPDF completed: filePath="
                    + filePath
                    + ", range="
                    + range);
            }
            finally
            {
                RestorePdfSettings(pdfSettings, previousPublishRange, previousUsePageBoundingBox);
                ReleaseComObject(pdfSettings);
            }
        }

        private void RestorePdfSettings(
            object? pdfSettingsObject,
            int? previousPublishRange,
            bool? previousUsePageBoundingBox)
        {
            if (pdfSettingsObject == null)
            {
                return;
            }

            dynamic pdfSettings = pdfSettingsObject;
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
            catch (Exception ex)
            {
                _logger.Warn("CorelDRAW PDF settings restore skipped: " + ex.Message);
            }
        }

        private void ExportImageDocument(object applicationObject, object documentObject, string filePath, int filter, int range, BatchExportOptions options)
        {
            dynamic application = applicationObject;
            dynamic document = documentObject;
            dynamic? exportOptions = null;
            dynamic? paletteOptions = null;

            try
            {
                exportOptions = application.CreateStructExportOptions();
                paletteOptions = application.CreateStructPaletteOptions();
                ApplyExportOptions(exportOptions, paletteOptions, options);
                try
                {
                    document.Export(filePath, filter, range, exportOptions, paletteOptions);
                    return;
                }
                catch (Exception ex)
                {
                    _logger.Warn(
                        "CorelDRAW document.Export(file, filter, range, options, palette) failed; trying ExportEx fallback: filePath="
                        + filePath
                        + ", filter="
                        + filter
                        + ", range="
                        + range
                        + ", message="
                        + ex.Message);
                }

                dynamic? exportFilter = null;
                try
                {
                    exportFilter = document.ExportEx(filePath, filter, range, exportOptions, paletteOptions);
                    exportFilter.Finish();
                }
                finally
                {
                    ReleaseComObject(exportFilter);
                }
            }
            finally
            {
                ReleaseComObject(paletteOptions);
                ReleaseComObject(exportOptions);
            }
        }

        private void ApplyExportOptions(object exportOptionsObject, object paletteOptionsObject, BatchExportOptions options)
        {
            var dpi = ResolveExportDpi(options);
            TrySetDynamicProperty(exportOptionsObject, "ResolutionX", dpi);
            TrySetDynamicProperty(exportOptionsObject, "ResolutionY", dpi);
            TrySetDynamicProperty(exportOptionsObject, "AntiAliasingType", options.SmoothEdges ? 1 : 0);
            TrySetDynamicProperty(exportOptionsObject, "Transparent", options.TransparentBackground);
            TrySetDynamicProperty(exportOptionsObject, "UseColorProfile", options.IccProfile);
            TrySetDynamicProperty(exportOptionsObject, "ApplyICCProfile", options.IccProfile);
            TrySetDynamicProperty(exportOptionsObject, "OverprintBlack", options.OverprintBlack);
            TrySetDynamicProperty(exportOptionsObject, "Compression", options.LzwCompression ? 1 : 0);
            TrySetDynamicProperty(exportOptionsObject, "UseLZWCompression", options.LzwCompression);

            var colorMode = ResolveExportColorMode(options.ColorMode);
            TrySetDynamicProperty(exportOptionsObject, "ImageType", colorMode);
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
                case "RGB":
                    return 4;
                case "CMYK":
                    return 5;
                case "GRAY":
                case "GREY":
                case "GRAYSCALE":
                    return 2;
                default:
                    return 4;
            }
        }

        private static void TrySetDynamicProperty(object target, string propertyName, object value)
        {
            try
            {
                var type = target.GetType();
                var property = type.GetProperty(propertyName);
                if (property != null && property.CanWrite)
                {
                    property.SetValue(target, value, null);
                    return;
                }

                dynamic dynamicTarget = target;
                SetDynamicProperty(dynamicTarget, propertyName, value);
            }
            catch
            {
            }
        }

        private static void SetDynamicProperty(dynamic target, string propertyName, object value)
        {
            if (propertyName == "ResolutionX")
            {
                target.ResolutionX = value;
            }
            else if (propertyName == "ResolutionY")
            {
                target.ResolutionY = value;
            }
            else if (propertyName == "AntiAliasingType")
            {
                target.AntiAliasingType = value;
            }
            else if (propertyName == "Transparent")
            {
                target.Transparent = value;
            }
            else if (propertyName == "UseColorProfile")
            {
                target.UseColorProfile = value;
            }
            else if (propertyName == "ApplyICCProfile")
            {
                target.ApplyICCProfile = value;
            }
            else if (propertyName == "OverprintBlack")
            {
                target.OverprintBlack = value;
            }
            else if (propertyName == "Compression")
            {
                target.Compression = value;
            }
            else if (propertyName == "UseLZWCompression")
            {
                target.UseLZWCompression = value;
            }
            else if (propertyName == "ImageType")
            {
                target.ImageType = value;
            }
            else if (propertyName == "PaletteType")
            {
                target.PaletteType = value;
            }
        }

        private static bool IsPdfFormat(string format)
        {
            return string.Equals((format ?? string.Empty).Trim(), "PDF", StringComparison.OrdinalIgnoreCase);
        }

        private static int MapExportFilter(string format)
        {
            switch ((format ?? string.Empty).Trim().ToUpperInvariant())
            {
                case "PNG":
                    return 802;
                case "JPG":
                case "JPEG":
                    return 774;
                case "TIF":
                case "TIFF":
                    return 772;
                case "PSD":
                    return 788;
                case "WEBP":
                    return 825;
                case "SVG":
                    return 1345;
                default:
                    return 802;
            }
        }

        private static int MapExportRange(ToolRange range)
        {
            switch (range)
            {
                case ToolRange.Document:
                    return 0;
                case ToolRange.CurrentPage:
                    return 1;
                case ToolRange.Selection:
                default:
                    return 2;
            }
        }

        private static int MapPdfExportRange(ToolRange range)
        {
            switch (range)
            {
                case ToolRange.Document:
                    return 0;
                case ToolRange.CurrentPage:
                    return 1;
                case ToolRange.Selection:
                default:
                    return 2;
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

        private string CreateSafeFileBaseName(object documentObject, BatchExportOptions options, DynamicBatchExportTarget? target = null)
        {
            var parts = new List<string>();
            var hasExplicitSequence = HasSequenceNamingPart(options);

            AddNamingParts(parts, options, documentObject, target);
            if (!hasExplicitSequence)
            {
                parts.Add(FormatBatchExportSequence(target?.Index ?? 1));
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

        private void AddNamingParts(ICollection<string> parts, BatchExportOptions options, object? documentObject, DynamicBatchExportTarget? target)
        {
            var namingParts = options.NamingParts ?? Array.Empty<string>();
            foreach (var part in namingParts)
            {
                var value = ResolveNamingPart(part, options, documentObject, target);
                if (!string.IsNullOrWhiteSpace(value))
                {
                    parts.Add(value.Trim());
                }
            }
        }

        private string ResolveNamingPart(string? part, BatchExportOptions options, object? documentObject, DynamicBatchExportTarget? target)
        {
            switch ((part ?? string.Empty).Trim().ToLowerInvariant())
            {
                case "customer":
                case "client":
                    return options.Customer;
                case "craft":
                    return options.Craft;
                case "spec":
                    return ResolveTargetSpec(documentObject, target, options);
                case "quantity":
                    return (options.Quantity + options.QuantityUnit).Trim();
                case "date":
                    return DateTime.Now.ToString("yyyyMMdd", CultureInfo.InvariantCulture);
                case "sequence":
                    return FormatBatchExportSequence(target?.Index ?? 1);
                default:
                    return string.Empty;
            }
        }

        private string ResolveTargetSpec(object? documentObject, DynamicBatchExportTarget? target, BatchExportOptions options)
        {
            if (documentObject == null || target == null)
            {
                return string.Empty;
            }

            if (target.RangeObject != null)
            {
                object rangeObject = target.RangeObject;
                if (SafeInt(() => ((dynamic)rangeObject).Count) <= 0)
                {
                    return string.Empty;
                }

                return FormatSpecSizeForOptions(
                    SafeDouble(() => ((dynamic)rangeObject).SizeWidth),
                    SafeDouble(() => ((dynamic)rangeObject).SizeHeight),
                    options);
            }

            if (target.ShapeIds.Count > 0)
            {
                dynamic? range = null;
                try
                {
                    range = ResolveSelectionSnapshotRange(new SelectionSnapshot(target.ShapeIds));
                    object? rangeObject = range;
                    if (rangeObject == null || SafeInt(() => ((dynamic)rangeObject).Count) == 0)
                    {
                        return string.Empty;
                    }

                    return FormatSpecSizeForOptions(
                        SafeDouble(() => ((dynamic)rangeObject).SizeWidth),
                        SafeDouble(() => ((dynamic)rangeObject).SizeHeight),
                        options);
                }
                finally
                {
                    ReleaseComObject(range);
                }
            }

            if (target.PageIndex.HasValue)
            {
                dynamic? pages = null;
                dynamic? page = null;
                try
                {
                    pages = ((dynamic)documentObject).Pages;
                    page = pages.Item(target.PageIndex.Value);
                    return FormatSpecSizeForOptions(
                        SafeDouble(() => ((dynamic)page).SizeWidth),
                        SafeDouble(() => ((dynamic)page).SizeHeight),
                        options);
                }
                finally
                {
                    ReleaseComObject(page);
                    ReleaseComObject(pages);
                }
            }

            return string.Empty;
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
            return FormatSpecNumber(width * factor * factorScale) + "x" + FormatSpecNumber(height * factor * factorScale) + normalizedUnit;
        }

        private static string FormatSpecNumber(double value)
        {
            return value.ToString("0.##", CultureInfo.InvariantCulture);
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

        private dynamic? ResolveConvertTextTarget(ToolRange range, SelectionSnapshot? selectionSnapshot)
        {
            var app = _hostContext.Application;
            if (app == null)
            {
                return null;
            }

            switch (range)
            {
                case ToolRange.Selection:
                    return selectionSnapshot != null && selectionSnapshot.ShapeIds.Count > 0
                        ? ResolveSelectionSnapshotRange(selectionSnapshot)
                        : app.ActiveSelectionRange;
                case ToolRange.CurrentPage:
                    return app.ActivePage;
                case ToolRange.Document:
                    return app.ActiveDocument;
                default:
                    return null;
            }
        }

        private dynamic? ResolveFontManagerTarget(ToolRange range, SelectionSnapshot? selectionSnapshot)
        {
            var app = _hostContext.Application;
            if (app == null)
            {
                return null;
            }

            switch (range)
            {
                case ToolRange.Selection:
                    if (selectionSnapshot != null && selectionSnapshot.ShapeIds.Count > 0)
                    {
                        var target = ResolveSelectionSnapshotRange(selectionSnapshot);
                        if (target != null)
                        {
                            return target;
                        }

                        _logger.Warn("Font manager selection snapshot could not be resolved; falling back to current ActiveSelectionRange.");
                    }

                    return app.ActiveSelectionRange;
                case ToolRange.CurrentPage:
                    return app.ActivePage;
                case ToolRange.Document:
                    return app.ActiveDocument;
                default:
                    return null;
            }
        }

        private dynamic? ResolveSelectionSnapshotRange(SelectionSnapshot selectionSnapshot)
        {
            var app = _hostContext.Application;
            if (app == null || selectionSnapshot.ShapeIds.Count == 0)
            {
                return null;
            }

            dynamic? range = null;

            try
            {
                range = CreateEmptyShapeRange(app);
                foreach (var shapeId in selectionSnapshot.ShapeIds)
                {
                    dynamic? shape = null;
                    try
                    {
                        shape = FindShapeByStaticId(shapeId);
                        if (shape != null)
                        {
                            AddShapeToRange(range, shape);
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

        private dynamic? FindShapeByStaticId(int staticId)
        {
            var app = _hostContext.Application;
            if (app == null)
            {
                return null;
            }

            try
            {
                var shape = FindShapeOnActivePage(app, staticId);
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
                return FindShapeInAllDocumentPages(app, staticId);
            }
            catch (Exception ex)
            {
                _logger.Warn("Find shape in all document pages failed: id=" + staticId + ", " + ex.Message);
                return null;
            }
        }

        private T ExecuteDocumentCommandGroup<T>(string name, Func<T> action)
        {
            var app = _hostContext.Application;
            if (app == null)
            {
                return action();
            }

            dynamic? document = null;
            var started = false;

            try
            {
                document = app.ActiveDocument;
                if (document != null)
                {
                    try
                    {
                        document!.BeginCommandGroup(name);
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
                        document!.EndCommandGroup();
                    }
                    catch (Exception ex)
                    {
                        _logger.Warn("End CorelDRAW command group failed: " + ex.Message);
                    }
                }

                ReleaseComObject(document);
            }
        }

        private static dynamic? ResolveCurrentPageShapeRange(object application)
        {
            dynamic app = application;
            dynamic? page = null;
            dynamic? shapes = null;

            try
            {
                page = app.ActivePage;
                if (page == null)
                {
                    return null;
                }

                shapes = page.Shapes;
                return shapes?.All();
            }
            finally
            {
                ReleaseComObject(shapes);
                ReleaseComObject(page);
            }
        }

        private static dynamic? ResolveDocumentShapeRange(object application)
        {
            dynamic app = application;
            dynamic? document = null;
            dynamic? shapes = null;

            try
            {
                document = app.ActiveDocument;
                if (document == null)
                {
                    return null;
                }

                shapes = document.Shapes;
                return shapes?.All();
            }
            finally
            {
                ReleaseComObject(shapes);
                ReleaseComObject(document);
            }
        }

        private static dynamic? FindShapeOnActivePage(object application, int staticId)
        {
            dynamic app = application;
            dynamic? page = null;

            try
            {
                page = app.ActivePage;
                if (page == null)
                {
                    return null;
                }

                return FindShapeByStaticIdInTarget(page, staticId, CancellationToken.None);
            }
            finally
            {
                ReleaseComObject(page);
            }
        }

        private static dynamic? FindShapeInActiveDocument(object application, int staticId)
        {
            dynamic app = application;
            dynamic? document = null;
            dynamic? shapes = null;

            try
            {
                document = app.ActiveDocument;
                if (document == null)
                {
                    return null;
                }

                shapes = SafeObject(() => document.Shapes) ?? SafeObject(() => document.SelectableShapes);
                return FindShapeByStaticIdInTarget(shapes, staticId, CancellationToken.None);
            }
            finally
            {
                ReleaseComObject(shapes);
                ReleaseComObject(document);
            }
        }

        private static dynamic? FindShapeInAllDocumentPages(object application, int staticId)
        {
            dynamic app = application;
            dynamic? document = null;
            dynamic? pages = null;

            try
            {
                document = app.ActiveDocument;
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
                    dynamic? shapes = null;

                    try
                    {
                        dynamic page = pageObject;
                        shapes = SafeObject(() => page.Shapes);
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

        private static dynamic? FindShapeByStaticIdInTarget(object? targetObject, int staticId, CancellationToken token)
        {
            if (targetObject == null || staticId <= 0)
            {
                return null;
            }

            token.ThrowIfCancellationRequested();

            if (TryReadShapeType(targetObject, out _))
            {
                var candidateId = SafeInt(() => ((dynamic)targetObject).StaticID);
                if (candidateId == staticId)
                {
                    return targetObject;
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

                return null;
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

            var shapes = SafeObject(() => ((dynamic)targetObject).Shapes);
            if (shapes != null)
            {
                try
                {
                    return FindShapeByStaticIdInCollection(shapes, staticId, token);
                }
                finally
                {
                    ReleaseComObject(shapes);
                }
            }

            return FindShapeByStaticIdInCollection(targetObject, staticId, token);
        }

        private static dynamic? FindShapeByStaticIdInCollection(object collectionObject, int staticId, CancellationToken token)
        {
            if (collectionObject is System.Collections.IEnumerable enumerable)
            {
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

            dynamic collection = collectionObject;
            var count = SafeInt(() => collection.Count);
            for (var index = 1; index <= count; index++)
            {
                token.ThrowIfCancellationRequested();
                object? item = null;
                try
                {
                    item = collection.Item(index);
                    if (item == null)
                    {
                        continue;
                    }

                    var found = FindShapeByStaticIdInTarget(item, staticId, token);
                    if (found != null)
                    {
                        if (!ReferenceEquals(found, item))
                        {
                            ReleaseComObject(item);
                        }
                        else
                        {
                            item = null;
                        }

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

        private static dynamic CreateEmptyShapeRange(object application)
        {
            dynamic corelApp = application;
            return corelApp.CreateShapeRange();
        }

        private static void AddShapeToRange(object shapeRange, object shape)
        {
            dynamic range = shapeRange;
            dynamic resolvedShape = shape;
            range.Add(resolvedShape);
        }

        private bool TryAddShapeToRange(object shapeRange, object shape)
        {
            try
            {
                AddShapeToRange(shapeRange, shape);
                return true;
            }
            catch (Exception ex)
            {
                _logger.Warn("ShapeRange fast path queue skipped one shape: " + ex.Message);
                return false;
            }
        }

        private static void ForEachShape(object rangeObject, CancellationToken token, Action<object> action)
        {
            dynamic range = rangeObject;
            dynamic? shapeCollection = null;

            try
            {
                shapeCollection = range.Shapes;
                if (shapeCollection == null)
                {
                    return;
                }

                foreach (object shapeObject in shapeCollection)
                {
                    token.ThrowIfCancellationRequested();
                    try
                    {
                        action(shapeObject);
                    }
                    finally
                    {
                        ReleaseComObject(shapeObject);
                    }
                }
            }
            finally
            {
                ReleaseComObject(shapeCollection);
            }
        }

        private static void ForEachTargetShape(object? targetObject, CancellationToken token, Action<object> action, Action<string>? warn = null)
        {
            ForEachTargetShape(targetObject, token, (shapeObject, _) => action(shapeObject), warn);
        }

        private static void ForEachBatchLayoutTargetShape(object? targetObject, CancellationToken token, Action<object> action, Action<string>? warn = null)
        {
            ForEachTargetShape(targetObject, token, (shapeObject, _, __) => action(shapeObject), warn, false, includePowerClipContainer: true);
        }

        private static void ForEachBatchLayoutTargetShape(object? targetObject, CancellationToken token, Action<object, int?> action, Action<string>? warn = null)
        {
            ForEachTargetShape(targetObject, token, (shapeObject, typeHint, _) => action(shapeObject, typeHint), warn, false, includePowerClipContainer: true);
        }

        private static void ForEachTargetShape(object? targetObject, CancellationToken token, Action<object, int?> action, Action<string>? warn = null)
        {
            ForEachTargetShape(targetObject, token, (shapeObject, typeHint, _) => action(shapeObject, typeHint), warn, false);
        }

        private static void ForEachTargetShape(object? targetObject, CancellationToken token, Action<object, int?, bool> action, Action<string>? warn = null)
        {
            ForEachTargetShape(targetObject, token, action, warn, false);
        }

        private static void ForEachTargetShape(object? targetObject, CancellationToken token, Action<object, int?, bool> action, Action<string>? warn, bool isPowerClipContent)
        {
            ForEachTargetShape(targetObject, token, action, warn, isPowerClipContent, includePowerClipContainer: false);
        }

        private static void ForEachTargetShape(object? targetObject, CancellationToken token, Action<object, int?, bool> action, Action<string>? warn, bool isPowerClipContent, bool includePowerClipContainer)
        {
            if (targetObject == null)
            {
                return;
            }

            token.ThrowIfCancellationRequested();

            if (TryReadShapeType(targetObject, out var shapeType))
            {
                ForEachChildShape(targetObject, token, action, warn, isPowerClipContent, includePowerClipContainer);
                ForEachPowerClipShape(targetObject, token, action, warn);

                action(targetObject, shapeType, isPowerClipContent);
                return;
            }

            var pages = SafeObject(() => ((dynamic)targetObject).Pages);
            if (pages != null)
            {
                try
                {
                    ForEachComItem(pages, token, item => ForEachTargetShape(item, token, action, warn, isPowerClipContent, includePowerClipContainer));
                    return;
                }
                finally
                {
                    ReleaseComObject(pages);
                }
            }

            var shapes = SafeObject(() => ((dynamic)targetObject).Shapes);
            if (shapes != null)
            {
                try
                {
                    ForEachComItem(shapes, token, item => ForEachTargetShape(item, token, action, warn, isPowerClipContent, includePowerClipContainer));
                    return;
                }
                finally
                {
                    ReleaseComObject(shapes);
                }
            }

            ForEachComItem(targetObject, token, item => ForEachTargetShape(item, token, action, warn, isPowerClipContent, includePowerClipContainer));
        }

        private static void ForEachChildShape(object shapeObject, CancellationToken token, Action<object, int?, bool> action, Action<string>? warn, bool isPowerClipContent, bool includePowerClipContainer)
        {
            var childShapes = SafeObject(() => ((dynamic)shapeObject).Shapes);
            if (childShapes != null)
            {
                try
                {
                    ForEachComItem(childShapes, token, item => ForEachTargetShape(item, token, action, warn, isPowerClipContent, includePowerClipContainer));
                }
                finally
                {
                    ReleaseComObject(childShapes);
                }
            }
        }

        private static bool ForEachPowerClipShape(object shapeObject, CancellationToken token, Action<object, int?, bool> action, Action<string>? warn)
        {
            var powerClip = SafeObject(() => ((dynamic)shapeObject).PowerClip);
            if (powerClip == null)
            {
                return false;
            }

            try
            {
                var powerClipShapes = SafeObject(() => ((dynamic)powerClip).Shapes);
                if (powerClipShapes == null)
                {
                    warn?.Invoke("PowerClip content skipped because embedded shapes could not be read without entering edit mode.");
                    return true;
                }

                try
                {
                    ForEachComItem(powerClipShapes, token, item => ForEachTargetShape(item, token, action, warn, true, includePowerClipContainer: false));
                    return true;
                }
                finally
                {
                    ReleaseComObject(powerClipShapes);
                }
            }
            finally
            {
                ReleaseComObject(powerClip);
            }
        }

        private static void ForEachComItem(object collectionObject, CancellationToken token, Action<object> action)
        {
            if (collectionObject is System.Collections.IEnumerable enumerable)
            {
                foreach (object item in enumerable)
                {
                    token.ThrowIfCancellationRequested();
                    try
                    {
                        action(item);
                    }
                    finally
                    {
                        ReleaseComObject(item);
                    }
                }

                return;
            }

            dynamic collection = collectionObject;
            var count = SafeInt(() => collection.Count);
            for (var index = 1; index <= count; index++)
            {
                token.ThrowIfCancellationRequested();
                object? item = null;
                try
                {
                    item = collection.Item(index);
                    if (item != null)
                    {
                        action(item);
                    }
                }
                finally
                {
                    ReleaseComObject(item);
                }
            }
        }

        private static bool TryReadShapeType(object value, out int type)
        {
            try
            {
                dynamic shape = value;
                type = (int)shape.Type;
                return true;
            }
            catch
            {
                type = 0;
                return false;
            }
        }

        private void TrySetShapeLocked(object shapeObject, bool locked)
        {
            try
            {
                dynamic shape = shapeObject;
                shape.Locked = locked;
            }
            catch (Exception ex)
            {
                _logger.Warn("Set locked shape state failed: locked=" + locked + ", " + ex.Message);
            }
        }

        private IDisposable BeginCorelOptimizationScope(string operation)
        {
            var app = _hostContext.Application;
            if (app == null)
            {
                return NoopDisposable.Instance;
            }

            try
            {
                dynamic corelApp = app;
                bool previous = SafeBool(() => corelApp.Optimization);
                corelApp.Optimization = true;
                return new CorelOptimizationScope(corelApp, previous, _logger, operation);
            }
            catch (Exception ex)
            {
                _logger.Warn(operation + " could not enable CorelDRAW optimization mode: " + ex.Message);
                return NoopDisposable.Instance;
            }
        }

        private static void ReleaseComObject(object? value)
        {
            if (value != null && Marshal.IsComObject(value))
            {
                Marshal.ReleaseComObject(value);
            }
        }

        private static int SafeInt(Func<dynamic> read)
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

        private static double SafeDouble(Func<dynamic> read)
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

        private static bool SafeBool(Func<dynamic> read)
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
                using (var image = Image.FromFile(filePath))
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
                var actualHeight = SafeDouble(() => shape.SizeHeight);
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
                return SafeInt(() => shapeCollection.Count) == 0;
            }
            finally
            {
                ReleaseComObject(shapes);
            }
        }

        private static string ReadShapeFontFamily(object shapeObject)
        {
            dynamic shape = shapeObject;
            dynamic? text = null;
            dynamic? story = null;

            try
            {
                text = SafeObject(() => shape.Text);
                if (text == null)
                {
                    return string.Empty;
                }

                story = SafeObject(() => text.Story);
                var family = ReadFontValue(() => story != null ? story.Font : string.Empty);
                if (!string.IsNullOrWhiteSpace(family))
                {
                    return family;
                }

                family = ReadFontValue(() => text.Font);
                if (!string.IsNullOrWhiteSpace(family))
                {
                    return family;
                }

                return ReadFontValue(() => text.FontProperties);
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
            dynamic? text = null;
            dynamic? story = null;

            try
            {
                text = SafeObject(() => shape.Text);
                if (text == null)
                {
                    return string.Empty;
                }

                story = SafeObject(() => text.Story);
                var value = story != null ? SafeString(() => story.Text) : string.Empty;
                if (!string.IsNullOrWhiteSpace(value))
                {
                    return value;
                }

                return SafeString(() => text.Contents);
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
            dynamic? text = null;
            dynamic? story = null;
            var updated = false;

            try
            {
                text = SafeObject(() => shape.Text);
                if (text == null)
                {
                    return false;
                }

                story = SafeObject(() => text.Story);
                updated |= TryApplyFontToTextScope(story, targetFont, forceTextRangeOverride);
                updated |= TryApplyFontToTextScope(text, targetFont, forceTextRangeOverride);

                var fontProperties = SafeObject(() => text.FontProperties);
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
                var count = SafeInt(() => ((dynamic)characters).Count);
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

            var length = SafeInt(() => ((dynamic)owner).Length);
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
                return characters == null ? 0 : SafeInt(() => ((dynamic)characters).Count);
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

        private static IReadOnlyList<FontManagerAvailableFont> ReadAvailableFontList(dynamic? fontList, CancellationToken token)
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
            object? fontList,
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
            return ComNumberPropertySetter.TrySet(target, propertyName, value);
        }

        private static int ReadShapePageNumber(object shapeObject)
        {
            dynamic shape = shapeObject;
            dynamic? layer = null;
            dynamic? page = null;

            try
            {
                layer = SafeObject(() => shape.Layer);
                page = layer == null ? null : SafeObject(() => layer.Page);
                return page == null ? 0 : SafeInt(() => page.Index);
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
