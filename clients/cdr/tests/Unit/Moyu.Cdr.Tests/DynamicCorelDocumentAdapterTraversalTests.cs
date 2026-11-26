using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Moyu.Cdr.Core.Host;
using Moyu.Cdr.Core.Selection;
using Moyu.Cdr.Host.Environment;
using Moyu.Cdr.Infrastructure.COM;
using Moyu.Cdr.Infrastructure.Logging;

namespace Moyu.Cdr.Tests
{
    [TestClass]
    public sealed class DynamicCorelDocumentAdapterTraversalTests
    {
        [TestMethod]
        public void ForEachTargetShapeVisitsPlainShape()
        {
            var shape = new FakeShape { Type = 1 };
            var visited = VisitTargets(shape);

            Assert.AreEqual(1, visited.Count);
            Assert.AreSame(shape, visited[0]);
        }

        [TestMethod]
        public void ForEachTargetShapeVisitsPowerClipContentAndContainer()
        {
            var embedded = new FakeShape { Type = 6 };
            var container = new FakeShape
            {
                Type = 1,
                PowerClip = new FakePowerClip
                {
                    Shapes = new List<object> { embedded }
                }
            };

            var visited = VisitTargets(container);

            Assert.AreEqual(2, visited.Count);
            Assert.AreSame(embedded, visited[0]);
            Assert.AreSame(container, visited[1]);
        }

        [TestMethod]
        public void RecognizedTextHeightUsesMillimeterPointConversion()
        {
            var method = typeof(DynamicCorelDocumentAdapter).GetMethod(
                "ConvertRecognizedTextHeightToPoints",
                BindingFlags.NonPublic | BindingFlags.Static);

            Assert.IsNotNull(method);
            var points = (double)method!.Invoke(null, new object[] { 10.0 })!;

            Assert.AreEqual(28.35, points, 0.05);
        }

        [TestMethod]
        public void InsertRecognizedTextLayoutSelectsGeneratedShapes()
        {
            var source = new FakeShape { Type = 3, StaticID = 10, SizeWidth = 100, SizeHeight = 50 };
            var layer = new FakeLayer();
            var page = new FakePage
            {
                SizeWidth = 210,
                SizeHeight = 297,
                ActiveLayer = layer,
                Shapes = new FakeShapeCollection(new object[] { source })
            };
            var document = new FakeBatchExportDocument
            {
                ActivePage = page,
                Shapes = page.Shapes,
                Pages = new FakePageCollection(new[] { page })
            };
            var app = new FakeCorelApplication
            {
                ActiveDocument = document,
                ActivePage = page,
                ActiveSelectionRange = new FakeShapeRange(new object[] { source })
            };
            var adapter = new DynamicCorelDocumentAdapter(
                new CorelHostContext(app),
                new InlineComDispatcher(),
                new NoopLogger());

            var result = adapter.InsertRecognizedTextLayoutAsync(
                new[]
                {
                    new SmartTranslateOcrTextLine("第一行", 0, 0, 100, 20, 0.98, string.Empty),
                    new SmartTranslateOcrTextLine("第二行", 0, 30, 120, 20, 0.97, string.Empty)
                },
                new SelectionSnapshot(new[] { source.StaticID }),
                200,
                100,
                0,
                100,
                200,
                100,
                0,
                0,
                false,
                string.Empty,
                string.Empty,
                CancellationToken.None).GetAwaiter().GetResult();

            var generatedRange = app.CreatedShapeRanges.Last();
            Assert.AreEqual(2, result.CreatedShapeCount);
            Assert.AreEqual(2, layer.CreatedShapes.Count);
            Assert.AreEqual(2, generatedRange.Count);
            Assert.IsTrue(generatedRange.SelectionCreated);
        }

        [TestMethod]
        public void ForEachTargetShapeMarksPowerClipContent()
        {
            var plain = new FakeShape { Type = 1 };
            var embedded = new FakeShape { Type = 6 };
            var container = new FakeShape
            {
                Type = 1,
                PowerClip = new FakePowerClip
                {
                    Shapes = new List<object> { embedded }
                }
            };

            var plainVisited = VisitTargetsWithPowerClipFlag(plain);
            var powerClipVisited = VisitTargetsWithPowerClipFlag(container);

            Assert.AreEqual(1, plainVisited.Count);
            Assert.AreSame(plain, plainVisited[0].Shape);
            Assert.IsFalse(plainVisited[0].IsPowerClipContent);

            Assert.AreEqual(2, powerClipVisited.Count);
            Assert.AreSame(embedded, powerClipVisited[0].Shape);
            Assert.IsTrue(powerClipVisited[0].IsPowerClipContent);
            Assert.AreSame(container, powerClipVisited[1].Shape);
            Assert.IsFalse(powerClipVisited[1].IsPowerClipContent);
        }

        [TestMethod]
        public void ForEachTargetShapeVisitsPowerClipContainerWhenContentCannotBeRead()
        {
            var warnings = new List<string>();
            var container = new FakeShape
            {
                Type = 1,
                PowerClip = new UnreadablePowerClip()
            };

            var visited = VisitTargets(container, warnings);

            Assert.AreEqual(1, visited.Count);
            Assert.AreSame(container, visited[0]);
            Assert.AreEqual(1, warnings.Count);
            StringAssert.Contains(warnings[0], "PowerClip content skipped");
        }

        [TestMethod]
        public void ForEachBatchLayoutTargetShapeVisitsPowerClipContainerAndContent()
        {
            var embedded = new FakeShape { Type = 6, StaticID = 101 };
            var container = new FakeShape
            {
                Type = 1,
                StaticID = 102,
                PowerClip = new FakePowerClip
                {
                    Shapes = new List<object> { embedded }
                }
            };

            var visited = VisitBatchLayoutTargets(container);

            Assert.AreEqual(2, visited.Count);
            Assert.AreSame(embedded, visited[0]);
            Assert.AreSame(container, visited[1]);
        }

        [TestMethod]
        public void FindShapeByStaticIdInTargetTraversesNestedShapes()
        {
            var nested = new FakeShape { Type = 6, StaticID = 501 };
            var group = new FakeShape { Type = 1, StaticID = 500 };
            group.Shapes.Add(nested);

            var found = FindShapeByStaticIdInTarget(group, nested.StaticID);

            Assert.AreSame(nested, found);
        }

        [TestMethod]
        public void FindShapeByStaticIdInTargetTraversesCountItemCollections()
        {
            var nested = new FakeShape { Type = 6, StaticID = 601 };
            var collection = new FakeComCollection(new object[]
            {
                new FakeShape { Type = 1, StaticID = 600 },
                nested
            });

            var found = FindShapeByStaticIdInTarget(collection, nested.StaticID);

            Assert.AreSame(nested, found);
        }

        [TestMethod]
        public void CreateOptimizedBatchLayoutImageDownsamplesOversizedPhotos()
        {
            var sourcePath = Path.Combine(Path.GetTempPath(), "Moyu.Cdr-test-source-" + Guid.NewGuid().ToString("N") + ".jpg");
            string? optimizedPath = null;

            try
            {
                using (var bitmap = new Bitmap(2400, 1600))
                {
                    using (var graphics = Graphics.FromImage(bitmap))
                    {
                        graphics.Clear(Color.LightSteelBlue);
                    }

                    bitmap.Save(sourcePath, ImageFormat.Jpeg);
                }

                optimizedPath = CreateOptimizedBatchLayoutImage(sourcePath, 20, 30);

                Assert.AreNotEqual(sourcePath, optimizedPath);
                Assert.IsTrue(File.Exists(optimizedPath));

                using (var optimized = Image.FromFile(optimizedPath))
                {
                    Assert.IsTrue(optimized.Width < 2400);
                    Assert.IsTrue(optimized.Height < 1600);
                }
            }
            finally
            {
                TryDelete(sourcePath);
                TryDelete(optimizedPath);
            }
        }

        [TestMethod]
        public void FitImportedRangeToPlaceholderAppliesBatchLayoutImageFitModes()
        {
            var placeholder = new FakeShape
            {
                SizeWidth = 40,
                SizeHeight = 30,
                CenterX = 100,
                CenterY = 200
            };

            var fill = new FakeShape { SizeWidth = 20, SizeHeight = 10 };
            FitImportedRangeToPlaceholder(fill, placeholder, "fill");
            Assert.AreEqual(60, fill.SizeWidth, 0.001);
            Assert.AreEqual(30, fill.SizeHeight, 0.001);
            Assert.AreEqual(100, fill.CenterX, 0.001);
            Assert.AreEqual(200, fill.CenterY, 0.001);

            var fit = new FakeShape { SizeWidth = 20, SizeHeight = 10 };
            FitImportedRangeToPlaceholder(fit, placeholder, "fit");
            Assert.AreEqual(40, fit.SizeWidth, 0.001);
            Assert.AreEqual(20, fit.SizeHeight, 0.001);

            var stretch = new FakeShape { SizeWidth = 20, SizeHeight = 10 };
            FitImportedRangeToPlaceholder(stretch, placeholder, "stretch");
            Assert.AreEqual(40, stretch.SizeWidth, 0.001);
            Assert.AreEqual(30, stretch.SizeHeight, 0.001);

            var center = new FakeShape { SizeWidth = 20, SizeHeight = 10 };
            FitImportedRangeToPlaceholder(center, placeholder, "center");
            Assert.AreEqual(20, center.SizeWidth, 0.001);
            Assert.AreEqual(10, center.SizeHeight, 0.001);
            Assert.AreEqual(100, center.CenterX, 0.001);
            Assert.AreEqual(200, center.CenterY, 0.001);
        }

        [TestMethod]
        public void BatchLayoutColumnsUsePerRowEvenWhenPageIsTooNarrow()
        {
            var options = new BatchLayoutOptions
            {
                PerRow = 10,
                PageMargin = 2,
                HorizontalSpacing = 3
            };

            Assert.AreEqual(10, CalculateDynamicColumnsPerPage(options, templateWidth: 210, pageWidth: 210));
            Assert.AreEqual(10, CalculateDynamicColumnsPerPage(options, templateWidth: 210, pageWidth: 1));

            var typedColumns = TryCalculateTypedColumnsPerPage(options, templateWidth: 210, pageWidth: 1);
            if (typedColumns.HasValue)
            {
                Assert.AreEqual(10, typedColumns.Value);
            }
        }

        [TestMethod]
        public void BatchExportTreatsPdfAsPublishToPdfFormat()
        {
            var isPdfFormat = typeof(DynamicCorelDocumentAdapter).GetMethod(
                "IsPdfFormat",
                BindingFlags.NonPublic | BindingFlags.Static);
            var mapExportFilter = typeof(DynamicCorelDocumentAdapter).GetMethod(
                "MapExportFilter",
                BindingFlags.NonPublic | BindingFlags.Static);
            var mapPdfExportRange = typeof(DynamicCorelDocumentAdapter).GetMethod(
                "MapPdfExportRange",
                BindingFlags.NonPublic | BindingFlags.Static);

            Assert.IsNotNull(isPdfFormat);
            Assert.IsNotNull(mapExportFilter);
            Assert.IsNotNull(mapPdfExportRange);
            Assert.IsTrue((bool)isPdfFormat.Invoke(null, new object[] { "PDF" })!);
            Assert.AreEqual(802, (int)mapExportFilter.Invoke(null, new object[] { "PDF" })!);
            Assert.AreEqual(2, (int)mapPdfExportRange.Invoke(null, new object[] { Moyu.Cdr.Shared.ToolRange.Selection })!);
        }

        [TestMethod]
        public void BatchExportMapsImageFiltersAndRanges()
        {
            var mapExportFilter = typeof(DynamicCorelDocumentAdapter).GetMethod(
                "MapExportFilter",
                BindingFlags.NonPublic | BindingFlags.Static);
            var mapExportRange = typeof(DynamicCorelDocumentAdapter).GetMethod(
                "MapExportRange",
                BindingFlags.NonPublic | BindingFlags.Static);
            var mapPdfExportRange = typeof(DynamicCorelDocumentAdapter).GetMethod(
                "MapPdfExportRange",
                BindingFlags.NonPublic | BindingFlags.Static);

            Assert.IsNotNull(mapExportFilter);
            Assert.IsNotNull(mapExportRange);
            Assert.IsNotNull(mapPdfExportRange);

            Assert.AreEqual(802, (int)mapExportFilter.Invoke(null, new object[] { "PNG" })!);
            Assert.AreEqual(774, (int)mapExportFilter.Invoke(null, new object[] { "JPG" })!);
            Assert.AreEqual(774, (int)mapExportFilter.Invoke(null, new object[] { "JPEG" })!);
            Assert.AreEqual(772, (int)mapExportFilter.Invoke(null, new object[] { "TIF" })!);
            Assert.AreEqual(772, (int)mapExportFilter.Invoke(null, new object[] { "TIFF" })!);
            Assert.AreEqual(788, (int)mapExportFilter.Invoke(null, new object[] { "PSD" })!);
            Assert.AreEqual(1345, (int)mapExportFilter.Invoke(null, new object[] { "SVG" })!);
            Assert.AreEqual(825, (int)mapExportFilter.Invoke(null, new object[] { "WEBP" })!);

            Assert.AreEqual(0, (int)mapExportRange.Invoke(null, new object[] { Moyu.Cdr.Shared.ToolRange.Document })!);
            Assert.AreEqual(1, (int)mapExportRange.Invoke(null, new object[] { Moyu.Cdr.Shared.ToolRange.CurrentPage })!);
            Assert.AreEqual(2, (int)mapExportRange.Invoke(null, new object[] { Moyu.Cdr.Shared.ToolRange.Selection })!);
            Assert.AreEqual(0, (int)mapPdfExportRange.Invoke(null, new object[] { Moyu.Cdr.Shared.ToolRange.Document })!);
            Assert.AreEqual(1, (int)mapPdfExportRange.Invoke(null, new object[] { Moyu.Cdr.Shared.ToolRange.CurrentPage })!);
            Assert.AreEqual(2, (int)mapPdfExportRange.Invoke(null, new object[] { Moyu.Cdr.Shared.ToolRange.Selection })!);
        }

        [TestMethod]
        public void BatchExportSequenceOnlyNamingUsesPlainSequenceFileName()
        {
            var targetType = typeof(DynamicCorelDocumentAdapter).Assembly
                .GetType("Moyu.Cdr.Host.Environment.DynamicCorelDocumentAdapter+DynamicBatchExportTarget");
            var shapeFactory = targetType?.GetMethod("Shape", BindingFlags.Public | BindingFlags.Static);
            var pageFactory = targetType?.GetMethod("Page", BindingFlags.Public | BindingFlags.Static);
            var createBaseName = typeof(DynamicCorelDocumentAdapter).GetMethod(
                "CreateSafeFileBaseName",
                BindingFlags.NonPublic | BindingFlags.Instance);
            var createExportFileName = typeof(DynamicCorelDocumentAdapter).GetMethod(
                "CreateExportFileName",
                BindingFlags.NonPublic | BindingFlags.Static);

            Assert.IsNotNull(targetType);
            Assert.IsNotNull(shapeFactory);
            Assert.IsNotNull(pageFactory);
            Assert.IsNotNull(createBaseName);
            Assert.IsNotNull(createExportFileName);

            var adapter = new DynamicCorelDocumentAdapter(
                new CorelHostContext(null),
                new InlineComDispatcher(),
                new NoopLogger());
            var document = new FakeBatchExportDocument { Name = "Doc.cdr" };
            var options = new BatchExportOptions
            {
                Format = "PNG",
                NamingParts = new[] { "sequence" }
            };
            var shapeTarget = shapeFactory!.Invoke(null, new object?[] { 10, null });
            var pageTarget = pageFactory!.Invoke(null, new object[] { 1 });
            targetType!.GetProperty("Index")!.SetValue(shapeTarget, 1);
            targetType.GetProperty("Index")!.SetValue(pageTarget, 1);

            var shapeBaseName = (string)createBaseName!.Invoke(adapter, new[] { document, options, shapeTarget })!;
            var pageBaseName = (string)createBaseName.Invoke(adapter, new[] { document, options, pageTarget })!;

            Assert.AreEqual("001.png", createExportFileName!.Invoke(null, new[] { shapeBaseName, options, shapeTarget }));
            Assert.AreEqual("001.png", createExportFileName.Invoke(null, new[] { pageBaseName, options, pageTarget }));
        }

        [TestMethod]
        public void BatchExportNamingUsesOneSequenceSourceForAllTargetKinds()
        {
            var targetType = typeof(DynamicCorelDocumentAdapter).Assembly
                .GetType("Moyu.Cdr.Host.Environment.DynamicCorelDocumentAdapter+DynamicBatchExportTarget");
            var shapeFactory = targetType?.GetMethod("Shape", BindingFlags.Public | BindingFlags.Static);
            var pageFactory = targetType?.GetMethod("Page", BindingFlags.Public | BindingFlags.Static);
            var createBaseName = typeof(DynamicCorelDocumentAdapter).GetMethod(
                "CreateSafeFileBaseName",
                BindingFlags.NonPublic | BindingFlags.Instance);
            var createExportFileName = typeof(DynamicCorelDocumentAdapter).GetMethod(
                "CreateExportFileName",
                BindingFlags.NonPublic | BindingFlags.Static);

            Assert.IsNotNull(targetType);
            Assert.IsNotNull(shapeFactory);
            Assert.IsNotNull(pageFactory);
            Assert.IsNotNull(createBaseName);
            Assert.IsNotNull(createExportFileName);

            var adapter = new DynamicCorelDocumentAdapter(
                new CorelHostContext(null),
                new InlineComDispatcher(),
                new NoopLogger());
            var document = new FakeBatchExportDocument { Name = "Doc.cdr" };
            var shapeTarget = shapeFactory!.Invoke(null, new object?[] { 10, null });
            var pageTarget = pageFactory!.Invoke(null, new object[] { 3 });
            targetType!.GetProperty("Index")!.SetValue(shapeTarget, 1);
            targetType.GetProperty("Index")!.SetValue(pageTarget, 1);

            AssertBatchExportName(adapter, createBaseName!, createExportFileName!, document, shapeTarget!, Array.Empty<string>(), string.Empty, "001.png");
            AssertBatchExportName(adapter, createBaseName, createExportFileName, document, pageTarget!, Array.Empty<string>(), string.Empty, "001.png");
            AssertBatchExportName(adapter, createBaseName, createExportFileName, document, pageTarget!, new[] { "sequence" }, string.Empty, "001.png");
            AssertBatchExportName(adapter, createBaseName, createExportFileName, document, pageTarget!, new[] { "customer", "sequence" }, "客户", "客户_001.png");
            AssertBatchExportName(adapter, createBaseName, createExportFileName, document, pageTarget!, new[] { "customer" }, "客户", "客户_001.png");
        }

        [TestMethod]
        public void BatchExportPageShapeTargetIsNotTreatedAsWholePage()
        {
            var targetType = typeof(DynamicCorelDocumentAdapter).Assembly
                .GetType("Moyu.Cdr.Host.Environment.DynamicCorelDocumentAdapter+DynamicBatchExportTarget");
            var shapeFactory = targetType?.GetMethod("Shape", BindingFlags.Public | BindingFlags.Static);
            var pageFactory = targetType?.GetMethod("Page", BindingFlags.Public | BindingFlags.Static);
            var isWholePage = targetType?.GetProperty("IsWholePage", BindingFlags.Public | BindingFlags.Instance);

            Assert.IsNotNull(targetType);
            Assert.IsNotNull(shapeFactory);
            Assert.IsNotNull(pageFactory);
            Assert.IsNotNull(isWholePage);

            var pageShapeTarget = shapeFactory!.Invoke(null, new object?[] { 10, 1 });
            var pageTarget = pageFactory!.Invoke(null, new object[] { 1 });

            Assert.IsFalse((bool)isWholePage!.GetValue(pageShapeTarget)!);
            Assert.IsTrue((bool)isWholePage.GetValue(pageTarget)!);
        }

        [TestMethod]
        public void BatchExportRangeTargetStoresRangeObject()
        {
            var targetType = typeof(DynamicCorelDocumentAdapter).Assembly
                .GetType("Moyu.Cdr.Host.Environment.DynamicCorelDocumentAdapter+DynamicBatchExportTarget");
            var rangeFactory = targetType?.GetMethod("Range", BindingFlags.Public | BindingFlags.Static);
            var rangeProperty = targetType?.GetProperty("RangeObject", BindingFlags.Public | BindingFlags.Instance);
            var isWholePage = targetType?.GetProperty("IsWholePage", BindingFlags.Public | BindingFlags.Instance);
            var range = new FakeShapeRange();

            Assert.IsNotNull(targetType);
            Assert.IsNotNull(rangeFactory);
            Assert.IsNotNull(rangeProperty);
            Assert.IsNotNull(isWholePage);

            var target = rangeFactory!.Invoke(null, new object?[] { range, 1 });

            Assert.AreSame(range, rangeProperty!.GetValue(target));
            Assert.IsFalse((bool)isWholePage!.GetValue(target)!);
        }

        [TestMethod]
        public void BatchExportAutoColorUsesRgbImageType()
        {
            var resolveExportColorMode = typeof(DynamicCorelDocumentAdapter).GetMethod(
                "ResolveExportColorMode",
                BindingFlags.NonPublic | BindingFlags.Static);

            Assert.IsNotNull(resolveExportColorMode);
            Assert.AreEqual(4, (int)resolveExportColorMode.Invoke(null, new object?[] { "Auto" })!);
            Assert.AreEqual(4, (int)resolveExportColorMode.Invoke(null, new object?[] { "RGB" })!);
            Assert.AreEqual(5, (int)resolveExportColorMode.Invoke(null, new object?[] { "CMYK" })!);
            Assert.AreEqual(2, (int)resolveExportColorMode.Invoke(null, new object?[] { "Gray" })!);
        }

        [TestMethod]
        public void BatchExportSpecNamingUsesTargetSizeText()
        {
            var formatSpecSize = typeof(DynamicCorelDocumentAdapter).GetMethod(
                "FormatSpecSize",
                BindingFlags.NonPublic | BindingFlags.Static);

            Assert.IsNotNull(formatSpecSize);
            Assert.AreEqual("210x297.13mm", (string)formatSpecSize.Invoke(null, new object[] { 210.0, 297.125, "mm", 1.0 })!);
            Assert.AreEqual("21x29.71cm", (string)formatSpecSize.Invoke(null, new object[] { 210.0, 297.125, "cm", 1.0 })!);
            Assert.AreEqual("0.21x0.3m", (string)formatSpecSize.Invoke(null, new object[] { 210.0, 297.125, "m", 1.0 })!);
            Assert.AreEqual("2480x3509px", (string)formatSpecSize.Invoke(null, new object[] { 210.0, 297.125, "px", 1.0 })!);
            Assert.AreEqual(string.Empty, (string)formatSpecSize.Invoke(null, new object[] { 0.0, 297.0, "mm", 1.0 })!);
            Assert.AreEqual("200x300mm", (string)formatSpecSize.Invoke(null, new object[] { 100.0, 150.0, "mm", 2.0 })!);
            Assert.AreEqual("20x30cm", (string)formatSpecSize.Invoke(null, new object[] { 100.0, 150.0, "cm", 2.0 })!);
            Assert.AreEqual("2362x3543px", (string)formatSpecSize.Invoke(null, new object[] { 100.0, 150.0, "px", 2.0 })!);
            Assert.AreEqual("150x225mm", (string)formatSpecSize.Invoke(null, new object[] { 100.0, 150.0, "mm", 1.5 })!);
        }

        [TestMethod]
        public void BatchExportAdapterFallbackParsesDecimalScale()
        {
            var resolveScaleFactor = typeof(DynamicCorelDocumentAdapter).GetMethod(
                "ResolveScaleFactor",
                BindingFlags.NonPublic | BindingFlags.Static);
            var resolveExportDpi = typeof(DynamicCorelDocumentAdapter).GetMethod(
                "ResolveExportDpi",
                BindingFlags.NonPublic | BindingFlags.Static);

            Assert.IsNotNull(resolveScaleFactor);
            Assert.IsNotNull(resolveExportDpi);

            var decimalScale = new BatchExportOptions
            {
                Dpi = 300,
                Scale = "1.5x",
                ScaleUnit = "x",
                ScaleFactor = 0
            };
            var percentScale = new BatchExportOptions
            {
                Dpi = 300,
                Scale = "150%",
                ScaleUnit = "%",
                ScaleFactor = 0
            };

            Assert.AreEqual(1.5d, (double)resolveScaleFactor!.Invoke(null, new object[] { decimalScale })!, 0.001);
            Assert.AreEqual(450, (int)resolveExportDpi!.Invoke(null, new object[] { decimalScale })!);
            Assert.AreEqual(1.5d, (double)resolveScaleFactor.Invoke(null, new object[] { percentScale })!, 0.001);
            Assert.AreEqual(450, (int)resolveExportDpi.Invoke(null, new object[] { percentScale })!);
        }

        [TestMethod]
        public void BatchExportSpecNamingDoesNotTreatInchesAsMillimeters()
        {
            var formatSpecSize = typeof(DynamicCorelDocumentAdapter).GetMethod(
                "FormatSpecSize",
                BindingFlags.NonPublic | BindingFlags.Static);

            Assert.IsNotNull(formatSpecSize);
            Assert.AreNotEqual("0.39x0.59cm", (string)formatSpecSize.Invoke(null, new object[] { 100.0, 150.0, "cm", 1.0 })!);
            Assert.AreEqual("10x15cm", (string)formatSpecSize.Invoke(null, new object[] { 100.0, 150.0, "cm", 1.0 })!);
        }

        [TestMethod]
        public void BatchExportSpecNamingUsesRangeObjectSizeForSplitTargets()
        {
            var targetType = typeof(DynamicCorelDocumentAdapter).Assembly
                .GetType("Moyu.Cdr.Host.Environment.DynamicCorelDocumentAdapter+DynamicBatchExportTarget");
            var rangeFactory = targetType?.GetMethod("Range", BindingFlags.Public | BindingFlags.Static);
            var createBaseName = typeof(DynamicCorelDocumentAdapter).GetMethod(
                "CreateSafeFileBaseName",
                BindingFlags.NonPublic | BindingFlags.Instance);

            Assert.IsNotNull(targetType);
            Assert.IsNotNull(rangeFactory);
            Assert.IsNotNull(createBaseName);

            var adapter = new DynamicCorelDocumentAdapter(
                new CorelHostContext(null),
                new InlineComDispatcher(),
                new NoopLogger());
            var document = new FakeBatchExportDocument { Name = "Doc.cdr" };
            var range = new FakeShapeRange
            {
                Count = 1,
                SizeWidth = 100,
                SizeHeight = 150
            };
            var target = rangeFactory!.Invoke(null, new object?[] { range, null });
            targetType!.GetProperty("Index")!.SetValue(target, 1);

            var specOnly = new BatchExportOptions
            {
                NamingParts = new[] { "spec" },
                Unit = "cm"
            };
            var specWithSequence = new BatchExportOptions
            {
                NamingParts = new[] { "spec", "sequence" },
                Unit = "cm"
            };

            Assert.AreEqual("10x15cm_001", createBaseName!.Invoke(adapter, new[] { document, specOnly, target }));
            Assert.AreEqual("10x15cm_001", createBaseName.Invoke(adapter, new[] { document, specWithSequence, target }));
        }

        [TestMethod]
        public void BatchExportSpecNamingUsesPixelsFromDpiAndScaleForSplitTargets()
        {
            var targetType = typeof(DynamicCorelDocumentAdapter).Assembly
                .GetType("Moyu.Cdr.Host.Environment.DynamicCorelDocumentAdapter+DynamicBatchExportTarget");
            var rangeFactory = targetType?.GetMethod("Range", BindingFlags.Public | BindingFlags.Static);
            var createBaseName = typeof(DynamicCorelDocumentAdapter).GetMethod(
                "CreateSafeFileBaseName",
                BindingFlags.NonPublic | BindingFlags.Instance);

            Assert.IsNotNull(targetType);
            Assert.IsNotNull(rangeFactory);
            Assert.IsNotNull(createBaseName);

            var adapter = new DynamicCorelDocumentAdapter(
                new CorelHostContext(null),
                new InlineComDispatcher(),
                new NoopLogger());
            var document = new FakeBatchExportDocument { Name = "Doc.cdr" };
            var range = new FakeShapeRange
            {
                Count = 1,
                SizeWidth = 100,
                SizeHeight = 150
            };
            var target = rangeFactory!.Invoke(null, new object?[] { range, null });
            targetType!.GetProperty("Index")!.SetValue(target, 1);

            var options = new BatchExportOptions
            {
                NamingParts = new[] { "spec" },
                Unit = "px",
                Dpi = 600,
                ScaleFactor = 2
            };

            Assert.AreEqual("4724x7087px_001", createBaseName!.Invoke(adapter, new[] { document, options, target }));
        }

        [TestMethod]
        public void BatchExportSpecNamingUsesExpectedTargetSizeAcrossSixModes()
        {
            var selectedShape = new FakeShape { Type = 3, StaticID = 101, SizeWidth = 10, SizeHeight = 20 };
            var selectedGroup = new FakeShape { Type = 7, StaticID = 102, SizeWidth = 50, SizeHeight = 60 };
            selectedGroup.Shapes.Add(new FakeShape { Type = 3, StaticID = 103, SizeWidth = 5, SizeHeight = 6 });
            var selectedPlain = new FakeShape { Type = 3, StaticID = 104, SizeWidth = 70, SizeHeight = 80 };
            var pageGroup = new FakeShape { Type = 7, StaticID = 201, SizeWidth = 11, SizeHeight = 22 };
            pageGroup.Shapes.Add(new FakeShape { Type = 3, StaticID = 202, SizeWidth = 1, SizeHeight = 2 });
            var pagePlain = new FakeShape { Type = 3, StaticID = 203, SizeWidth = 33, SizeHeight = 44 };
            var page = new FakePage
            {
                SizeWidth = 210,
                SizeHeight = 297,
                Shapes = new FakeShapeCollection(new object[] { selectedShape, selectedGroup, selectedPlain, pageGroup, pagePlain })
            };
            var document = new FakeBatchExportDocument
            {
                Name = "Doc.cdr",
                Pages = new FakePageCollection(new[] { page }),
                Shapes = page.Shapes
            };
            var app = new FakeCorelApplication
            {
                ActiveDocument = document,
                ActivePage = page,
                ActiveSelectionRange = new FakeShapeRange(new object[] { selectedGroup, selectedPlain })
            };
            var adapter = new DynamicCorelDocumentAdapter(
                new CorelHostContext(app),
                new InlineComDispatcher(),
                new NoopLogger());

            CollectionAssert.AreEqual(
                new[] { "10x20mm_001" },
                EnumerateBatchExportBaseNames(adapter, document, new BatchExportOptions
                {
                    Mode = "selection",
                    SubMode = "whole",
                    SelectionShapeIds = new[] { selectedShape.StaticID },
                    NamingParts = new[] { "spec", "sequence" },
                    Unit = "mm"
                }));

            CollectionAssert.AreEqual(
                new[] { "50x60mm_001" },
                EnumerateBatchExportBaseNames(adapter, document, new BatchExportOptions
                {
                    Mode = "selection",
                    SubMode = "group",
                    SelectionShapeIds = new[] { selectedGroup.StaticID, selectedPlain.StaticID },
                    NamingParts = new[] { "spec", "sequence" },
                    Unit = "mm"
                }));

            CollectionAssert.AreEqual(
                new[] { "50x60mm_001", "70x80mm_002" },
                EnumerateBatchExportBaseNames(adapter, document, new BatchExportOptions
                {
                    Mode = "selection",
                    SubMode = "all",
                    SelectionShapeIds = new[] { selectedGroup.StaticID, selectedPlain.StaticID },
                    NamingParts = new[] { "spec", "sequence" },
                    Unit = "mm"
                }));

            CollectionAssert.AreEqual(
                new[] { "210x297mm_001" },
                EnumerateBatchExportBaseNames(adapter, document, new BatchExportOptions
                {
                    Mode = "page",
                    SubMode = "whole",
                    PageFrom = 1,
                    PageTo = 1,
                    NamingParts = new[] { "spec", "sequence" },
                    Unit = "mm"
                }));

            CollectionAssert.AreEqual(
                new[] { "50x60mm_001", "11x22mm_002" },
                EnumerateBatchExportBaseNames(adapter, document, new BatchExportOptions
                {
                    Mode = "page",
                    SubMode = "group",
                    PageFrom = 1,
                    PageTo = 1,
                    NamingParts = new[] { "spec", "sequence" },
                    Unit = "mm"
                }));

            CollectionAssert.AreEqual(
                new[] { "10x20mm_001", "50x60mm_002", "70x80mm_003", "11x22mm_004", "33x44mm_005" },
                EnumerateBatchExportBaseNames(adapter, document, new BatchExportOptions
                {
                    Mode = "page",
                    SubMode = "all",
                    PageFrom = 1,
                    PageTo = 1,
                    NamingParts = new[] { "spec", "sequence" },
                    Unit = "mm"
                }));
        }

        [TestMethod]
        public void BatchExportSpecNamingIgnoresBleedForImageSizeText()
        {
            var targetType = typeof(DynamicCorelDocumentAdapter).Assembly
                .GetType("Moyu.Cdr.Host.Environment.DynamicCorelDocumentAdapter+DynamicBatchExportTarget");
            var rangeFactory = targetType?.GetMethod("Range", BindingFlags.Public | BindingFlags.Static);
            var createBaseName = typeof(DynamicCorelDocumentAdapter).GetMethod(
                "CreateSafeFileBaseName",
                BindingFlags.NonPublic | BindingFlags.Instance);

            Assert.IsNotNull(targetType);
            Assert.IsNotNull(rangeFactory);
            Assert.IsNotNull(createBaseName);

            var adapter = new DynamicCorelDocumentAdapter(
                new CorelHostContext(null),
                new InlineComDispatcher(),
                new NoopLogger());
            var document = new FakeBatchExportDocument { Name = "Doc.cdr" };
            var range = new FakeShapeRange
            {
                Count = 1,
                SizeWidth = 100,
                SizeHeight = 150
            };
            var target = rangeFactory!.Invoke(null, new object?[] { range, null });
            targetType!.GetProperty("Index")!.SetValue(target, 1);
            var withoutBleed = new BatchExportOptions
            {
                NamingParts = new[] { "spec", "sequence" },
                Unit = "mm",
                IncludeBleed = false
            };
            var withBleed = new BatchExportOptions
            {
                NamingParts = new[] { "spec", "sequence" },
                Unit = "mm",
                IncludeBleed = true
            };

            Assert.AreEqual("100x150mm_001", createBaseName!.Invoke(adapter, new[] { document, withoutBleed, target }));
            Assert.AreEqual("100x150mm_001", createBaseName.Invoke(adapter, new[] { document, withBleed, target }));
        }

        private static void AssertBatchExportName(
            DynamicCorelDocumentAdapter adapter,
            MethodInfo createBaseName,
            MethodInfo createExportFileName,
            object document,
            object target,
            IReadOnlyList<string> namingParts,
            string customer,
            string expected)
        {
            var options = new BatchExportOptions
            {
                Format = "PNG",
                Customer = customer,
                NamingParts = namingParts
            };
            var baseName = (string)createBaseName.Invoke(adapter, new[] { document, options, target })!;
            var fileName = (string)createExportFileName.Invoke(null, new[] { baseName, options, target })!;

            Assert.AreEqual(expected, fileName);
            Assert.IsFalse(fileName.Contains("_p"), fileName);
            Assert.IsFalse(fileName.Contains("_001_001"), fileName);
        }

        private static string[] EnumerateBatchExportBaseNames(
            DynamicCorelDocumentAdapter adapter,
            object document,
            BatchExportOptions options)
        {
            var enumerateTargets = typeof(DynamicCorelDocumentAdapter).GetMethod(
                "EnumerateBatchExportTargets",
                BindingFlags.NonPublic | BindingFlags.Instance);
            var assignIndexes = typeof(DynamicCorelDocumentAdapter).GetMethod(
                "AssignBatchExportTargetIndexes",
                BindingFlags.NonPublic | BindingFlags.Static);
            var createBaseName = typeof(DynamicCorelDocumentAdapter).GetMethod(
                "CreateSafeFileBaseName",
                BindingFlags.NonPublic | BindingFlags.Instance);

            Assert.IsNotNull(enumerateTargets);
            Assert.IsNotNull(assignIndexes);
            Assert.IsNotNull(createBaseName);

            var targets = enumerateTargets!.Invoke(adapter, new object[] { document, options, CancellationToken.None });
            Assert.IsNotNull(targets);
            assignIndexes!.Invoke(null, new[] { targets });

            return ((System.Collections.IEnumerable)targets!)
                .Cast<object>()
                .Select(target => (string)createBaseName!.Invoke(adapter, new[] { document, options, target })!)
                .ToArray();
        }

        [TestMethod]
        public void ConvertShapeByOptionsTemporarilyUnlocksLockedShape()
        {
            var adapter = new DynamicCorelDocumentAdapter(
                new CorelHostContext(null),
                new InlineComDispatcher(),
                new NoopLogger());
            var method = typeof(DynamicCorelDocumentAdapter).GetMethod(
                "ConvertShapeByOptions",
                BindingFlags.NonPublic | BindingFlags.Instance);
            var lockedShape = new FakeShape
            {
                Type = 6,
                StaticID = 7001,
                Locked = true
            };

            Assert.IsNotNull(method);
            var converted = (bool)method.Invoke(adapter, new object[] { lockedShape })!;

            Assert.IsTrue(converted);
            Assert.IsTrue(lockedShape.Locked);
            Assert.AreEqual(1, lockedShape.ConvertToCurvesCallCount);
        }

        [TestMethod]
        public void ConvertTextTypeClassificationDoesNotTreatTextAsOutline()
        {
            var classification = ClassifyDynamicConvertTarget(
                new FakeShape
                {
                    Type = 6,
                    Outline = new FakeOutline { Width = 1 }
                },
                new ConvertTextOptions(includeHidden: false, includeText: false, includeOutline: true, includeShape: false));

            Assert.IsFalse(ReadClassificationFlag(classification, "IsText"));
            Assert.IsFalse(ReadClassificationFlag(classification, "HasOutline"));
            Assert.IsFalse(ReadClassificationFlag(classification, "IsPresetShape"));
        }

        [TestMethod]
        public void ConvertTextTypeClassificationTreatsStrokedPresetShapeAsOutline()
        {
            var classification = ClassifyDynamicConvertTarget(
                new FakeShape
                {
                    Type = 1,
                    Outline = new FakeOutline { Width = 1 }
                },
                new ConvertTextOptions(includeHidden: false, includeText: false, includeOutline: true, includeShape: false));

            Assert.IsFalse(ReadClassificationFlag(classification, "IsText"));
            Assert.IsTrue(ReadClassificationFlag(classification, "HasOutline"));
            Assert.IsFalse(ReadClassificationFlag(classification, "IsPresetShape"));
        }

        [TestMethod]
        public void ConvertTextTypeClassificationTreatsPresetShapeWithoutStrokeAsShape()
        {
            var classification = ClassifyDynamicConvertTarget(
                new FakeShape
                {
                    Type = 1,
                    Outline = new FakeOutline { Width = 0 }
                },
                new ConvertTextOptions(includeHidden: false, includeText: false, includeOutline: false, includeShape: true));

            Assert.IsFalse(ReadClassificationFlag(classification, "IsText"));
            Assert.IsFalse(ReadClassificationFlag(classification, "HasOutline"));
            Assert.IsTrue(ReadClassificationFlag(classification, "IsPresetShape"));
        }

        [TestMethod]
        public void ConvertTextTypeClassificationTreatsCurveWithStrokeAsOutline()
        {
            var classification = ClassifyDynamicConvertTarget(
                new FakeShape
                {
                    Type = 3,
                    Outline = new FakeOutline { Width = 1 }
                },
                new ConvertTextOptions(includeHidden: false, includeText: false, includeOutline: true, includeShape: false));

            Assert.IsFalse(ReadClassificationFlag(classification, "IsText"));
            Assert.IsTrue(ReadClassificationFlag(classification, "HasOutline"));
            Assert.IsFalse(ReadClassificationFlag(classification, "IsPresetShape"));
        }

        private static List<object> VisitTargets(object target, List<string>? warnings = null)
        {
            var visited = new List<object>();
            var warn = warnings == null
                ? new Action<string>(_ => { })
                : new Action<string>(warnings.Add);
            var method = typeof(DynamicCorelDocumentAdapter).GetMethod(
                "ForEachTargetShape",
                BindingFlags.NonPublic | BindingFlags.Static,
                null,
                new[] { typeof(object), typeof(CancellationToken), typeof(Action<object>), typeof(Action<string>) },
                null);

            Assert.IsNotNull(method);
            method.Invoke(null, new object[]
            {
                target,
                CancellationToken.None,
                new Action<object>(visited.Add),
                warn
            });
            return visited;
        }

        private static List<(object Shape, bool IsPowerClipContent)> VisitTargetsWithPowerClipFlag(object target)
        {
            var visited = new List<(object Shape, bool IsPowerClipContent)>();
            var method = typeof(DynamicCorelDocumentAdapter).GetMethod(
                "ForEachTargetShape",
                BindingFlags.NonPublic | BindingFlags.Static,
                null,
                new[] { typeof(object), typeof(CancellationToken), typeof(Action<object, int?, bool>), typeof(Action<string>) },
                null);

            Assert.IsNotNull(method);
            method.Invoke(null, new object[]
            {
                target,
                CancellationToken.None,
                new Action<object, int?, bool>((shape, _, isPowerClipContent) => visited.Add((shape, isPowerClipContent))),
                new Action<string>(_ => { })
            });
            return visited;
        }

        private static List<object> VisitBatchLayoutTargets(object target)
        {
            var visited = new List<object>();
            var method = typeof(DynamicCorelDocumentAdapter).GetMethod(
                "ForEachBatchLayoutTargetShape",
                BindingFlags.NonPublic | BindingFlags.Static,
                null,
                new[] { typeof(object), typeof(CancellationToken), typeof(Action<object>), typeof(Action<string>) },
                null);

            Assert.IsNotNull(method);
            method.Invoke(null, new object[]
            {
                target,
                CancellationToken.None,
                new Action<object>(visited.Add),
                new Action<string>(_ => { })
            });
            return visited;
        }

        private static object? FindShapeByStaticIdInTarget(object target, int staticId)
        {
            var method = typeof(DynamicCorelDocumentAdapter).GetMethod(
                "FindShapeByStaticIdInTarget",
                BindingFlags.NonPublic | BindingFlags.Static);

            Assert.IsNotNull(method);
            return method.Invoke(null, new object[]
            {
                target,
                staticId,
                CancellationToken.None
            });
        }

        private static string CreateOptimizedBatchLayoutImage(string imagePath, double widthMm, double heightMm)
        {
            var method = typeof(DynamicCorelDocumentAdapter).GetMethod(
                "CreateOptimizedBatchLayoutImage",
                BindingFlags.NonPublic | BindingFlags.Static);

            Assert.IsNotNull(method);
            return (string)method.Invoke(null, new object[]
            {
                imagePath,
                widthMm,
                heightMm,
                new NoopLogger()
            })!;
        }

        private static void FitImportedRangeToPlaceholder(object imported, object placeholder, string imageFit)
        {
            var method = typeof(DynamicCorelDocumentAdapter).GetMethod(
                "FitImportedRangeToPlaceholder",
                BindingFlags.NonPublic | BindingFlags.Static);

            Assert.IsNotNull(method);
            method.Invoke(null, new[]
            {
                imported,
                placeholder,
                imageFit
            });
        }

        private static object ClassifyDynamicConvertTarget(object shape, ConvertTextOptions options)
        {
            var adapter = new DynamicCorelDocumentAdapter(
                new CorelHostContext(null),
                new InlineComDispatcher(),
                new NoopLogger());
            var method = typeof(DynamicCorelDocumentAdapter).GetMethod(
                "ClassifyConvertTarget",
                BindingFlags.NonPublic | BindingFlags.Instance,
                null,
                new[] { typeof(object), typeof(ConvertTextOptions) },
                null);

            Assert.IsNotNull(method);
            return method.Invoke(adapter, new object[] { shape, options })!;
        }

        private static bool ReadClassificationFlag(object classification, string propertyName)
        {
            var property = classification.GetType().GetProperty(propertyName, BindingFlags.Public | BindingFlags.Instance);
            Assert.IsNotNull(property);
            return (bool)property.GetValue(classification)!;
        }

        private static int CalculateDynamicColumnsPerPage(BatchLayoutOptions options, double templateWidth, double pageWidth)
        {
            var method = typeof(DynamicCorelDocumentAdapter).GetMethod(
                "CalculateColumnsPerPage",
                BindingFlags.NonPublic | BindingFlags.Static);

            Assert.IsNotNull(method);
            return (int)method.Invoke(null, new object[]
            {
                options,
                templateWidth,
                pageWidth
            })!;
        }

        private static int? TryCalculateTypedColumnsPerPage(BatchLayoutOptions options, double templateWidth, double pageWidth)
        {
            var adapterType = typeof(DynamicCorelDocumentAdapter).Assembly.GetType("Moyu.Cdr.Host.Environment.TypedCorelDocumentAdapter");
            if (adapterType == null)
            {
                return null;
            }

            var method = adapterType.GetMethod(
                "CalculateColumnsPerPage",
                BindingFlags.NonPublic | BindingFlags.Static);
            if (method == null)
            {
                return null;
            }

            return (int)method.Invoke(null, new object[]
            {
                options,
                templateWidth,
                pageWidth
            })!;
        }

        private static void TryDelete(string? path)
        {
            try
            {
                if (!string.IsNullOrWhiteSpace(path) && File.Exists(path))
                {
                    File.Delete(path);
                }
            }
            catch
            {
            }
        }

        public sealed class FakeShape
        {
            public int Type { get; set; }

            public int StaticID { get; set; }

            public bool Locked { get; set; }

            public double SizeWidth { get; set; }

            public double SizeHeight { get; set; }

            public double CenterX { get; set; }

            public double CenterY { get; set; }
            public double LeftX { get; set; }
            public double TopY { get; set; }
            public string TextContent { get; set; } = string.Empty;

            public List<object> Shapes { get; } = new List<object>();

            public object? PowerClip { get; set; }

            public object? Outline { get; set; }

            public int ConvertToCurvesCallCount { get; private set; }

            public void ConvertToCurves()
            {
                ConvertToCurvesCallCount++;
                if (Locked)
                {
                    throw new InvalidOperationException("Shape is locked.");
                }
            }
        }

        public sealed class FakeLayer
        {
            public List<FakeShape> CreatedShapes { get; } = new List<FakeShape>();

            public FakeShape CreateArtisticText(double left, double top, string text)
            {
                var shape = new FakeShape
                {
                    Type = 6,
                    LeftX = left,
                    TopY = top,
                    TextContent = text
                };
                CreatedShapes.Add(shape);
                return shape;
            }
        }

        public sealed class FakePowerClip
        {
            public List<object> Shapes { get; set; } = new List<object>();
        }

        public sealed class FakeOutline
        {
            public double Width { get; set; }
        }

        public sealed class FakeComCollection
        {
            private readonly IReadOnlyList<object> _items;

            public FakeComCollection(IReadOnlyList<object> items)
            {
                _items = items;
            }

            public int Count => _items.Count;

            public object Item(int index)
            {
                return _items[index - 1];
            }
        }

        public sealed class FakeShapeCollection : System.Collections.IEnumerable
        {
            private readonly IReadOnlyList<object> _items;

            public FakeShapeCollection(IReadOnlyList<object> items)
            {
                _items = items;
            }

            public int Count => _items.Count;

            public object Item(int index)
            {
                return _items[index - 1];
            }

            public FakeShapeRange All()
            {
                return new FakeShapeRange(_items);
            }

            public System.Collections.IEnumerator GetEnumerator()
            {
                return _items.GetEnumerator();
            }
        }

        public sealed class FakeShapeRange
        {
            public FakeShapeRange()
            {
            }

            public FakeShapeRange(IReadOnlyList<object> shapes)
            {
                foreach (var shape in shapes)
                {
                    Add(shape);
                }
            }

            public int Count { get; set; }
            public double SizeWidth { get; set; }
            public double SizeHeight { get; set; }
            public double LeftX { get; set; }
            public double TopY { get; set; }
            public List<object> Shapes { get; } = new List<object>();
            public bool SelectionCreated { get; private set; }

            public void Add(object shape)
            {
                Shapes.Add(shape);
                Count = Shapes.Count;
                SizeWidth = Math.Max(SizeWidth, SafeShapeDouble(shape, "SizeWidth"));
                SizeHeight = Math.Max(SizeHeight, SafeShapeDouble(shape, "SizeHeight"));
            }

            public void CreateSelection()
            {
                SelectionCreated = true;
            }

            public void Delete()
            {
            }
        }

        public sealed class FakeBatchExportDocument
        {
            public string Name { get; set; } = string.Empty;
            public FakePage? ActivePage { get; set; }
            public FakePageCollection Pages { get; set; } = new FakePageCollection(Array.Empty<FakePage>());
            public FakeShapeCollection Shapes { get; set; } = new FakeShapeCollection(Array.Empty<object>());

            public void BeginCommandGroup(string name)
            {
            }

            public void EndCommandGroup()
            {
            }
        }

        public sealed class FakePage
        {
            public int Index { get; set; }
            public double SizeWidth { get; set; }
            public double SizeHeight { get; set; }
            public FakeLayer? ActiveLayer { get; set; }
            public FakeShapeCollection Shapes { get; set; } = new FakeShapeCollection(Array.Empty<object>());

            public void Activate()
            {
            }
        }

        public sealed class FakePageCollection : System.Collections.IEnumerable
        {
            private readonly IReadOnlyList<FakePage> _pages;

            public FakePageCollection(IReadOnlyList<FakePage> pages)
            {
                _pages = pages;
                for (var index = 0; index < _pages.Count; index++)
                {
                    _pages[index].Index = index + 1;
                }
            }

            public int Count => _pages.Count;

            public FakePage Item(int index)
            {
                return _pages[index - 1];
            }

            public System.Collections.IEnumerator GetEnumerator()
            {
                return _pages.GetEnumerator();
            }
        }

        public sealed class FakeCorelApplication
        {
            public FakeBatchExportDocument? ActiveDocument { get; set; }
            public FakePage? ActivePage { get; set; }
            public FakeShapeRange? ActiveSelectionRange { get; set; }
            public List<FakeShapeRange> CreatedShapeRanges { get; } = new List<FakeShapeRange>();

            public FakeShapeRange CreateShapeRange()
            {
                var range = new FakeShapeRange();
                CreatedShapeRanges.Add(range);
                return range;
            }
        }

        public sealed class UnreadablePowerClip
        {
            public List<object> Shapes
            {
                get { throw new InvalidOperationException("PowerClip content is not readable."); }
            }
        }

        private static double SafeShapeDouble(object shape, string propertyName)
        {
            try
            {
                var property = shape.GetType().GetProperty(propertyName, BindingFlags.Public | BindingFlags.Instance);
                if (property == null)
                {
                    return 0;
                }

                return Convert.ToDouble(property.GetValue(shape), CultureInfo.InvariantCulture);
            }
            catch
            {
                return 0;
            }
        }

        private sealed class NoopLogger : ILogger
        {
            public void Info(string message)
            {
            }

            public void Warn(string message)
            {
            }

            public void Error(string message, Exception? exception = null)
            {
            }
        }

        private sealed class InlineComDispatcher : IComDispatcher
        {
            public System.Threading.Tasks.Task<T> InvokeAsync<T>(Func<T> action, CancellationToken token)
            {
                token.ThrowIfCancellationRequested();
                return System.Threading.Tasks.Task.FromResult(action());
            }

            public System.Threading.Tasks.Task InvokeAsync(Action action, CancellationToken token)
            {
                token.ThrowIfCancellationRequested();
                action();
                return System.Threading.Tasks.Task.CompletedTask;
            }
        }
    }
}
