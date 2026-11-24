using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using Corel.Interop.VGCore;
using DesignStudio.Cdr2024.Bridge;
using DesignStudio.Cdr2024.Logging;

namespace DesignStudio.Cdr2024.Host
{
    internal sealed class CdrHostAdapter : IDisposable
    {
        private const int HostTimeoutMs = 30000;
        private const int TextHostTimeoutMs = 60000;
        private readonly HostDispatcher _dispatcher;
        private readonly object _fontCacheLock = new object();
        private FontListResult _fontCache;
        private DateTime _fontCacheAt = DateTime.MinValue;
        private object _application;
        private Document _subscribedDocument;
        private string _subscriptionId;
        private bool _disposed;

        internal CdrHostAdapter(object application)
        {
            _application = application;
            var uiDispatcher = application != null && Marshal.IsComObject(application)
                ? System.Windows.Threading.Dispatcher.CurrentDispatcher
                : null;
            PocLog.Info(
                "host.dispatch",
                "Host dispatcher mode=" + (uiDispatcher == null ? "dedicated-STA" : "host-UI-STA") +
                "; application=" + (application == null ? "null" : "available"));
            _dispatcher = new HostDispatcher(ResolveApplicationOnDispatcher, uiDispatcher);
        }

        internal event Action<string, HostSnapshot> HostEvent;

        internal string SubscriptionId
        {
            get { return _subscriptionId; }
        }

        internal HostSnapshot GetSnapshot()
        {
            ThrowIfDisposed();
            return _dispatcher.Invoke(GetSnapshotCore, HostTimeoutMs);
        }

        internal ShapeSnapshot CreateRectangle(double x, double y, double width, double height)
        {
            ThrowIfDisposed();
            ValidateFinite(x, "x");
            ValidateFinite(y, "y");
            ValidateSize(width, "width");
            ValidateSize(height, "height");
            return _dispatcher.Invoke(
                () => CreateRectangleCore(x, y, width, height),
                HostTimeoutMs);
        }

        internal ShapeSnapshot ModifyFirstSelectedShape(double? width, double? height, double? deltaX, double? deltaY)
        {
            ThrowIfDisposed();
            if (!width.HasValue && !height.HasValue && !deltaX.HasValue && !deltaY.HasValue)
            {
                throw new HostException("INVALID_ARGUMENT", "至少提供一个尺寸或位移参数。");
            }
            if (width.HasValue) ValidateSize(width.Value, "width");
            if (height.HasValue) ValidateSize(height.Value, "height");
            if (deltaX.HasValue) ValidateFinite(deltaX.Value, "deltaX");
            if (deltaY.HasValue) ValidateFinite(deltaY.Value, "deltaY");

            return _dispatcher.Invoke(
                () => ModifyFirstSelectedShapeCore(width, height, deltaX, deltaY),
                HostTimeoutMs);
        }

        internal string Subscribe()
        {
            ThrowIfDisposed();
            return _dispatcher.Invoke(SubscribeCore, HostTimeoutMs);
        }

        internal TextListResult ListTexts(
            bool pageScope,
            bool includeGeometry,
            bool includeTextPreview,
            int maxItems)
        {
            ThrowIfDisposed();
            ValidateMaxItems(maxItems, 500, "maxItems");
            return _dispatcher.Invoke(
                () => TextOperations.ListTexts(
                    RequireDocument(),
                    pageScope,
                    includeGeometry,
                    includeTextPreview,
                    maxItems),
                HostTimeoutMs);
        }

        internal FontListResult ListFonts(string query, int limit, bool includeStyles)
        {
            ThrowIfDisposed();
            ValidateMaxItems(limit, 500, "limit");

            if (string.IsNullOrEmpty(query) && limit >= 500)
            {
                lock (_fontCacheLock)
                {
                    if (_fontCache != null &&
                        DateTime.UtcNow - _fontCacheAt < TimeSpan.FromMinutes(5))
                    {
                        return _fontCache;
                    }
                }
            }

            var result = _dispatcher.Invoke(
                () => TextOperations.ListFonts(RequireApplication(), query, limit, includeStyles),
                TextHostTimeoutMs);

            if (string.IsNullOrEmpty(query) && limit >= 500)
            {
                lock (_fontCacheLock)
                {
                    _fontCache = result;
                    _fontCacheAt = DateTime.UtcNow;
                }
            }
            return result;
        }

        internal TextMutationResult ReplaceFont(
            bool pageScope,
            string sourceFont,
            string targetFont,
            string targetStyle,
            bool includeArtistic,
            bool includeParagraph,
            bool expandGroups,
            int maxItems)
        {
            ThrowIfDisposed();
            ValidateMaxItems(maxItems, 200, "maxItems");
            ValidateFontName(targetFont, "targetFont");
            if (!string.IsNullOrEmpty(sourceFont))
            {
                ValidateFontName(sourceFont, "sourceFont");
            }
            return _dispatcher.Invoke(
                () =>
                {
                    var document = RequireDocument();
                    var application = RequireApplication();
                    return ExecuteTextWrite(
                        document,
                        application,
                        "DESIGN STUDIO · 批量替换字体",
                        () => TextOperations.ReplaceFont(
                            application,
                            document,
                            pageScope,
                            sourceFont,
                            targetFont,
                            targetStyle,
                            includeArtistic,
                            includeParagraph,
                            expandGroups,
                            maxItems));
                },
                TextHostTimeoutMs);
        }

        internal TextMutationResult FitTextSize(
            bool pageScope,
            int? containerShapeId,
            double? width,
            double? height,
            TextPadding padding,
            string unit,
            double minFontSize,
            double maxFontSize,
            bool includeArtistic,
            bool includeParagraph,
            bool expandGroups,
            int maxItems)
        {
            ThrowIfDisposed();
            ValidateMaxItems(maxItems, 100, "maxItems");
            if (containerShapeId.HasValue) ValidateFinite(containerShapeId.Value, "containerShapeId");
            if (width.HasValue) ValidateSize(width.Value, "width");
            if (height.HasValue) ValidateSize(height.Value, "height");
            if (!IsMillimeterUnit(unit))
            {
                throw new HostException("INVALID_ARGUMENT", "text.fitSize 只接受 unit=mm（毫米）。");
            }
            if (padding == null)
            {
                throw new HostException("INVALID_ARGUMENT", "padding 不能为空。");
            }
            ValidateFinite(padding.Left, "padding.left");
            ValidateFinite(padding.Right, "padding.right");
            ValidateFinite(padding.Top, "padding.top");
            ValidateFinite(padding.Bottom, "padding.bottom");
            if (padding.Left < 0 || padding.Right < 0 ||
                padding.Top < 0 || padding.Bottom < 0)
            {
                throw new HostException("INVALID_ARGUMENT", "padding 不能为负数。");
            }
            ValidateFinite(minFontSize, "minFontSize");
            ValidateFinite(maxFontSize, "maxFontSize");
            if (minFontSize <= 0 || maxFontSize <= minFontSize)
            {
                throw new HostException("INVALID_ARGUMENT", "要求 0 < minFontSize < maxFontSize。");
            }

            return _dispatcher.Invoke(
                () =>
                {
                    var document = RequireDocument();
                    var application = RequireApplication();
                    var unitScale = MillimetersToDocumentUnit(document.Unit.ToString());
                    var fitWidth = width.HasValue ? width.Value * unitScale : (double?)null;
                    var fitHeight = height.HasValue ? height.Value * unitScale : (double?)null;
                    var fitPadding = ScalePadding(padding, unitScale);
                    return ExecuteTextWrite(
                        document,
                        application,
                        "DESIGN STUDIO · 文本字号拟合",
                        () => TextOperations.FitTextSize(
                            application,
                            document,
                            pageScope,
                            containerShapeId,
                            fitWidth,
                            fitHeight,
                            fitPadding,
                            minFontSize,
                            maxFontSize,
                            includeArtistic,
                            includeParagraph,
                            expandGroups,
                            maxItems));
                },
                TextHostTimeoutMs);
        }

        internal TextMutationResult SetTextFill(
            bool pageScope,
            RgbColor color,
            bool includeArtistic,
            bool includeParagraph,
            bool expandGroups,
            int maxItems)
        {
            ThrowIfDisposed();
            ValidateMaxItems(maxItems, 200, "maxItems");
            if (color == null)
            {
                throw new HostException("INVALID_ARGUMENT", "color 不能为空。");
            }
            return _dispatcher.Invoke(
                () =>
                {
                    var document = RequireDocument();
                    var application = RequireApplication();
                    return ExecuteTextWrite(
                        document,
                        application,
                        "DESIGN STUDIO · 批量文本改色",
                        () => TextOperations.SetTextFill(
                            application,
                            document,
                            pageScope,
                            color,
                            includeArtistic,
                            includeParagraph,
                            expandGroups,
                            maxItems));
                },
                TextHostTimeoutMs);
        }

        internal void Unsubscribe()
        {
            if (_disposed)
            {
                return;
            }
            _dispatcher.Invoke(
                () =>
                {
                    UnsubscribeCore();
                    return true;
                },
                HostTimeoutMs);
        }

        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }
            try
            {
                _dispatcher.Invoke(
                    () =>
                    {
                        UnsubscribeCore();
                        return true;
                    },
                    HostTimeoutMs);
            }
            catch (Exception exception)
            {
                PocLog.Error("host.dispose", "Final unsubscribe failed; reference was cleared.", exception);
            }

            _dispatcher.Dispose();
            _application = null;
            _disposed = true;
        }

        private void ResolveApplicationOnDispatcher()
        {
            if (_application != null)
            {
                PocLog.Info("host.dispatch", "Using the application object supplied by the Add-on host.");
                return;
            }

            try
            {
                var active = Marshal.GetActiveObject("CorelDRAW.Application.25");
                if (active != null)
                {
                    _application = active;
                    PocLog.Info("host.dispatch", "Resolved CorelDRAW 2024 application on the host dispatcher.");
                }
            }
            catch (Exception exception)
            {
                PocLog.Error("host.dispatch", "Could not resolve CorelDRAW application on the host dispatcher.", exception);
            }
        }

        private HostSnapshot GetSnapshotCore()
        {
            var app = RequireApplication();
            var snapshot = CreateBaseSnapshot();
            object documents = null;
            Document document = null;
            Pages pages = null;
            Page activePage = null;
            Layer activeLayer = null;
            ShapeRange selection = null;
            Shape selectedShape = null;

            try
            {
                var documentCollection = app.Documents;
                documents = documentCollection;
                PocLog.Info(
                    "host.snapshot",
                    "thread=" + Thread.CurrentThread.ManagedThreadId +
                    "; com=" + Marshal.IsComObject(app) +
                    "; documents=" + (documentCollection == null ? "null" : documentCollection.Count.ToString()));
                if (documentCollection == null || documentCollection.Count == 0)
                {
                    return snapshot;
                }

                // A newly created document can briefly report no ActiveDocument.
                // Retry on the STA dispatcher instead of surfacing a stale "no document" snapshot.
                for (var attempt = 0; attempt < 3; attempt++)
                {
                    document = app.ActiveDocument;
                    if (document != null)
                    {
                        break;
                    }
                    if (attempt < 2)
                    {
                        Thread.Sleep(150);
                    }
                }
                if (document == null)
                {
                    // Some Add-on host builds expose Documents correctly but keep
                    // ActiveDocument null until the first selection change.
                    try
                    {
                        document = documentCollection[1];
                        PocLog.Info("host.snapshot", "ActiveDocument was null; used Documents[1].");
                    }
                    catch (Exception fallbackException)
                    {
                        PocLog.Error("host.snapshot", "Documents[1] fallback failed.", fallbackException);
                    }
                }
                if (document == null)
                {
                    return snapshot;
                }

                snapshot.HasDocument = true;
                snapshot.DocumentName = document.Name;
                snapshot.FileName = document.FileName;
                pages = document.Pages;
                snapshot.PageCount = pages.Count;
                activePage = document.ActivePage;
                snapshot.ActivePage = activePage.Name;
                snapshot.ActivePageIndex = activePage.Index;
                activeLayer = document.ActiveLayer;
                snapshot.ActiveLayer = activeLayer.Name;
                snapshot.DocumentUnit = document.Unit.ToString();

                selection = document.SelectionRange;
                snapshot.SelectionCount = selection == null ? 0 : selection.Count;
                if (snapshot.SelectionCount > 0)
                {
                    selectedShape = selection.FirstShape;
                    snapshot.SelectedShape = ShapeSnapshot.FromShape(selectedShape);
                }
            }
            catch (COMException exception)
            {
                snapshot.ReadError = "CDR 状态暂不可读：" + exception.Message;
                PocLog.Error("host.snapshot", "COM read failed.", exception);
            }
            finally
            {
                ReleaseComObject(selectedShape);
                ReleaseComObject(selection);
                ReleaseComObject(activeLayer);
                ReleaseComObject(activePage);
                ReleaseComObject(pages);
                ReleaseComObject(document);
                ReleaseComObject(documents);
            }

            return snapshot;
        }

        private ShapeSnapshot CreateRectangleCore(double x, double y, double width, double height)
        {
            try
            {
                var document = RequireDocument();
                return ExecuteWrite(document, "DESIGN STUDIO · 创建矩形", () =>
                {
                    Layer layer = null;
                    Shape shape = null;
                    try
                    {
                        layer = document.ActiveLayer;
                        // CDR 的 CreateRectangle2 以左下角 + 宽高定位；契约 x/y 是中心点，
                        // 所以先减半宽半高换算。y 向上两家一致，无需翻转。
                        shape = layer.CreateRectangle2(x - width / 2.0, y - height / 2.0, width, height);
                        shape.Name = "DESIGN_STUDIO_" + DateTime.Now.ToString("HHmmss");
                        shape.CreateSelection();
                        return ShapeSnapshot.FromShape(shape);
                    }
                    finally
                    {
                        ReleaseComObject(shape);
                        ReleaseComObject(layer);
                    }
                });
            }
            catch (HostException)
            {
                throw;
            }
            catch (Exception exception)
            {
                PocLog.Error("host.createRectangle", "CreateRectangle2 failed.", exception);
                throw new HostException("CDR_WRITE_FAILED", "创建矩形失败：" + exception.Message, exception);
            }
        }

        // 冒烟自测专用（只有桥接层 devMode 才放行）：无文档时由脚本直接建空白文档。
        // 为什么这样做：自动化点“新文档卡片”依赖鼠标坐标，每次都要截图识别，慢且易漂移；
        // 走 COM 建文档可以零点击、结果可被日志判定。
        internal object DevCreateDocument()
        {
            ThrowIfDisposed();
            return _dispatcher.Invoke(DevCreateDocumentCore, HostTimeoutMs);
        }

        private object DevCreateDocumentCore()
        {
            Document document = null;
            try
            {
                document = RequireApplication().CreateDocument();
                if (document == null)
                {
                    throw new HostException("CDR_WRITE_FAILED", "CDR 未返回新建文档对象。");
                }
                PocLog.Info("host.devCreateDocument", "Blank document created for self-test: " + document.Name);
                return new { documentName = document.Name };
            }
            catch (HostException)
            {
                throw;
            }
            catch (Exception exception)
            {
                PocLog.Error("host.devCreateDocument", "CreateDocument failed.", exception);
                throw new HostException("CDR_WRITE_FAILED", "新建文档失败：" + exception.Message, exception);
            }
            finally
            {
                ReleaseComObject(document);
            }
        }

        // 冒烟自测专用：直接造一个美术字，省掉 F8 + 点击画布 + 键入 + Esc 的手工流程。
        internal object DevCreateText(string text)
        {
            ThrowIfDisposed();
            var value = (text ?? string.Empty).Trim();
            if (value.Length == 0)
            {
                value = "SELFTEST";
            }
            if (value.Length > 200)
            {
                throw new HostException("INVALID_ARGUMENT", "自测文本长度不能超过 200 字符。");
            }
            return _dispatcher.Invoke(() => DevCreateTextCore(value), HostTimeoutMs);
        }

        private object DevCreateTextCore(string text)
        {
            var document = RequireDocument();
            return ExecuteWrite(document, "DESIGN STUDIO · 自测文本", () =>
            {
                Layer layer = null;
                Shape shape = null;
                try
                {
                    layer = document.ActiveLayer;
                    // 坐标沿用文档单位（默认英寸），(1,3) 大致落在页面左上，避免压到已有对象。
                    shape = layer.CreateArtisticText(1.0, 3.0, text);
                    shape.Name = "DESIGN_STUDIO_TEXT_" + DateTime.Now.ToString("HHmmss");
                    shape.CreateSelection();
                    PocLog.Info("host.devCreateText", "Self-test text created: " + text);
                    return new
                    {
                        staticId = Convert.ToInt32(shape.StaticID),
                        text = text
                    };
                }
                finally
                {
                    ReleaseComObject(shape);
                    ReleaseComObject(layer);
                }
            });
        }

        // 冒烟自测专用：把自测摘要落到 Addons 目录的 selftest-result.json。
        // 为什么这样做：外部脚本直接读文件就能判定 PASS/FAIL，不必再截图 + OCR 界面文字。
        internal object DevWriteSelftestResult(string json)
        {
            ThrowIfDisposed();
            if (string.IsNullOrWhiteSpace(json))
            {
                throw new HostException("INVALID_ARGUMENT", "自测结果内容为空。");
            }
            if (json.Length > 64 * 1024)
            {
                throw new HostException("INVALID_ARGUMENT", "自测结果超过 64 KB。");
            }
            var path = Path.Combine(
                Path.GetDirectoryName(typeof(CdrHostAdapter).Assembly.Location),
                "selftest-result.json");
            File.WriteAllText(path, json, new UTF8Encoding(false));
            PocLog.Info("host.devWriteSelftestResult", "Self-test result written: " + path);
            return new { path = path };
        }

        private ShapeSnapshot ModifyFirstSelectedShapeCore(double? width, double? height, double? deltaX, double? deltaY)
        {
            try
            {
                var document = RequireDocument();
                return ExecuteWrite(document, "DESIGN STUDIO · 修改选中对象", () =>
                {
                    ShapeRange selection = null;
                    Shape shape = null;
                    try
                    {
                        selection = document.SelectionRange;
                        if (selection == null || selection.Count == 0)
                        {
                            throw new HostException("EMPTY_SELECTION", "请先在 CDR 中选中一个对象。");
                        }

                        shape = selection.FirstShape;
                        // C4-14 方案 A：width/height 是中心锚定的绝对尺寸。
                        // CDR 改尺寸锚定左缘/顶缘（探测证实），所以先记中心、赋值后写回，
                        // 只改尺寸时对象中心保持不动。delta 平移用 PositionX/Y 累加，
                        // 尺寸不变时左上角平移与中心平移等价，故不受影响。
                        if (width.HasValue || height.HasValue)
                        {
                            var centerX = shape.CenterX;
                            var centerY = shape.CenterY;
                            if (width.HasValue) shape.SizeWidth = width.Value;
                            if (height.HasValue) shape.SizeHeight = height.Value;
                            shape.CenterX = centerX;
                            shape.CenterY = centerY;
                        }
                        if (deltaX.HasValue) shape.PositionX += deltaX.Value;
                        if (deltaY.HasValue) shape.PositionY += deltaY.Value;
                        return ShapeSnapshot.FromShape(shape);
                    }
                    finally
                    {
                        ReleaseComObject(shape);
                        ReleaseComObject(selection);
                    }
                });
            }
            catch (HostException)
            {
                throw;
            }
            catch (Exception exception)
            {
                PocLog.Error("host.modifySelection", "Selection update failed.", exception);
                throw new HostException("CDR_WRITE_FAILED", "修改选中对象失败：" + exception.Message, exception);
            }
        }

        private T ExecuteTextWrite<T>(
            Document document,
            IVGApplication application,
            string commandName,
            Func<T> action)
        {
            var previousOptimization = application.Optimization;
            var previousUnit = document.Unit;
            var groupStarted = false;
            try
            {
                application.Optimization = true;
                document.BeginCommandGroup(commandName);
                groupStarted = true;
                return action();
            }
            catch (HostException)
            {
                throw;
            }
            catch (Exception exception)
            {
                PocLog.Error("host.textWrite", "Text batch failed after command group started.", exception);
                throw new HostException(
                    "PARTIAL_COMMIT",
                    "文本批量操作中断，可能已部分写入；请立即在 CDR 中撤销。 " + exception.Message,
                    exception);
            }
            finally
            {
                if (groupStarted)
                {
                    try
                    {
                        document.EndCommandGroup();
                    }
                    catch (Exception exception)
                    {
                        PocLog.Error("host.commandGroup", "EndCommandGroup failed.", exception);
                    }
                }
                try
                {
                    document.Unit = previousUnit;
                }
                catch (Exception exception)
                {
                    PocLog.Error("host.unit", "Restore document unit failed.", exception);
                }
                try
                {
                    application.Optimization = previousOptimization;
                }
                catch (Exception exception)
                {
                    PocLog.Error("host.optimization", "Restore optimization failed.", exception);
                }
            }
        }

        private T ExecuteWrite<T>(Document document, string commandName, Func<T> action)
        {
            var application = RequireApplication();
            var previousOptimization = application.Optimization;
            var previousUnit = document.Unit;
            var groupStarted = false;
            try
            {
                application.Optimization = true;
                document.BeginCommandGroup(commandName);
                groupStarted = true;
                return action();
            }
            finally
            {
                if (groupStarted)
                {
                    try
                    {
                        document.EndCommandGroup();
                    }
                    catch (Exception exception)
                    {
                        PocLog.Error("host.commandGroup", "EndCommandGroup failed.", exception);
                    }
                }
                try
                {
                    document.Unit = previousUnit;
                }
                catch (Exception exception)
                {
                    PocLog.Error("host.unit", "Restore document unit failed.", exception);
                }
                try
                {
                    application.Optimization = previousOptimization;
                }
                catch (Exception exception)
                {
                    PocLog.Error("host.optimization", "Restore optimization failed.", exception);
                }
            }
        }

        private static void ReleaseComObject(object value)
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
                PocLog.Error("host.comRelease", "ReleaseComObject failed.", exception);
            }
        }

        private string SubscribeCore()
        {
            UnsubscribeCore();
            var document = RequireDocument();
            try
            {
                var documentEvents = (DIVGDocumentEvents_Event)document;
                documentEvents.SelectionChange += OnSelectionChange;
                documentEvents.Close += OnDocumentClose;
                _subscribedDocument = document;
                _subscriptionId = Guid.NewGuid().ToString("N");
                PocLog.Info("host.events", "Subscribed to SelectionChange and Close.");
                return _subscriptionId;
            }
            catch (Exception exception)
            {
                PocLog.Error("host.events", "Event subscription failed.", exception);
                throw new HostException("EVENT_SUBSCRIBE_FAILED", "订阅 CDR 事件失败：" + exception.Message, exception);
            }
        }

        private void UnsubscribeCore()
        {
            var document = _subscribedDocument;
            _subscribedDocument = null;
            _subscriptionId = null;
            if (document == null)
            {
                return;
            }

            try
            {
                var documentEvents = (DIVGDocumentEvents_Event)document;
                documentEvents.SelectionChange -= OnSelectionChange;
                documentEvents.Close -= OnDocumentClose;
                PocLog.Info("host.events", "Unsubscribed from document events.");
            }
            catch (Exception exception)
            {
                PocLog.Error("host.events", "Event unsubscribe failed; reference was cleared.", exception);
            }
            finally
            {
                ReleaseComObject(document);
            }
        }

        private IVGApplication RequireApplication()
        {
            ThrowIfDisposed();
            var application = _application as IVGApplication;
            if (application == null)
            {
                throw new HostException("HOST_UNAVAILABLE", "未取得 CorelDRAW 2024 IVGApplication 实例。");
            }
            return application;
        }

        private Document RequireDocument()
        {
            var application = RequireApplication();
            try
            {
                var document = application.ActiveDocument;
                if (document == null)
                {
                    throw new HostException("NO_DOCUMENT", "当前没有活动 CDR 文档。");
                }
                return document;
            }
            catch (HostException)
            {
                throw;
            }
            catch (Exception exception)
            {
                throw new HostException("NO_DOCUMENT", "无法读取活动 CDR 文档：" + exception.Message, exception);
            }
        }

        private void OnSelectionChange()
        {
            _dispatcher.TryPost(() => EmitSafeCore("host.selectionChanged"));
        }

        private void OnDocumentClose()
        {
            _dispatcher.TryPost(() =>
            {
                UnsubscribeCore();
                EmitSafeCore("host.documentClosed");
            });
        }

        private void EmitSafeCore(string eventName)
        {
            try
            {
                var handler = HostEvent;
                if (handler != null)
                {
                    handler(eventName, GetSnapshotCore());
                }
            }
            catch (Exception exception)
            {
                PocLog.Error("host.events", "Event delivery failed: " + eventName, exception);
            }
        }

        private static HostSnapshot CreateBaseSnapshot()
        {
            var process = Process.GetCurrentProcess();
            return new HostSnapshot
            {
                Host = "CorelDRAW 2024",
                HostVersion = process.MainModule.FileVersionInfo.FileVersion,
                ProcessId = process.Id
            };
        }

        private static void ValidateFinite(double value, string name)
        {
            if (double.IsNaN(value) || double.IsInfinity(value) || Math.Abs(value) > 1000000)
            {
                throw new HostException("INVALID_ARGUMENT", name + " 必须是有限且合理范围内的数值。");
            }
        }

        private static void ValidateMaxItems(int value, int maximum, string name)
        {
            if (value <= 0 || value > maximum)
            {
                throw new HostException(
                    "INVALID_ARGUMENT",
                    name + " 必须在 1 到 " + maximum + " 之间。");
            }
        }

        private static void ValidateFontName(string value, string name)
        {
            if (string.IsNullOrWhiteSpace(value) || value.Trim().Length > 128)
            {
                throw new HostException("INVALID_ARGUMENT", name + " 为空或超过 128 字符。");
            }
        }

        private static void ValidateSize(double value, string name)
        {
            ValidateFinite(value, name);
            if (value <= 0)
            {
                throw new HostException("INVALID_ARGUMENT", name + " 必须大于 0。");
            }
        }

        private static bool IsMillimeterUnit(string unit)
        {
            if (string.IsNullOrWhiteSpace(unit))
            {
                return true;
            }
            return string.Equals(unit, "mm", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(unit, "millimeter", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(unit, "millimetre", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(unit, "毫米", StringComparison.OrdinalIgnoreCase);
        }

        private static double MillimetersToDocumentUnit(string documentUnit)
        {
            // CDR 的 document.Unit 枚举以 cdrXxx 字符串返回；这里只做长度换算，不改文档单位。
            switch (documentUnit)
            {
                case "cdrMillimeter":
                    return 1.0;
                case "cdrCentimeter":
                    return 0.1;
                case "cdrInch":
                    return 1.0 / 25.4;
                case "cdrPoint":
                    return 72.0 / 25.4;
                case "cdrPica":
                    return 72.0 / 25.4 / 12.0;
                case "cdrDidot":
                    return 1.0 / 0.375972;
                case "cdrCicero":
                    return 1.0 / 4.511664;
                default:
                    throw new HostException(
                        "INVALID_ARGUMENT",
                        "当前文档单位 " + documentUnit + " 暂不支持毫米换算；请把文档单位改为毫米后重试。");
            }
        }

        private static TextPadding ScalePadding(TextPadding padding, double scale)
        {
            if (padding == null)
            {
                return TextPadding.None;
            }
            return new TextPadding
            {
                Left = padding.Left * scale,
                Right = padding.Right * scale,
                Top = padding.Top * scale,
                Bottom = padding.Bottom * scale
            };
        }

        private void ThrowIfDisposed()
        {
            if (_disposed)
            {
                throw new HostException("HOST_DISPOSED", "宿主适配器已释放。");
            }
        }
    }
}
