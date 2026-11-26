using System.Collections.Generic;
using System;
using System.IO;
using System.Reflection;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Moyu.Cdr.Core.Composition;
using Moyu.Cdr.Core.Host;
using Moyu.Cdr.Core.Tools.SmartTranslate;
using Moyu.Cdr.Host.Environment;

namespace Moyu.Cdr.Tests
{
    [TestClass]
    public sealed class RapidOcrTests
    {
        [TestMethod]
        public void OcrTextLineCalculatesPolygonAngleAndKeepsBounds()
        {
            var line = new SmartTranslateOcrTextLine(
                "Hello",
                10,
                20,
                80,
                24,
                0.98,
                string.Empty,
                new List<OcrPoint>
                {
                    new OcrPoint(10, 20),
                    new OcrPoint(90, 20),
                    new OcrPoint(90, 44),
                    new OcrPoint(10, 44)
                });

            Assert.AreEqual(0, line.AngleDegrees, 0.001);
            Assert.AreEqual(10, line.Left);
            Assert.AreEqual(20, line.Top);
            Assert.AreEqual(80, line.Width);
            Assert.AreEqual(24, line.Height);
        }

        [TestMethod]
        public void PolygonPlacementMapsPixelCoordinatesToDocumentCoordinates()
        {
            var line = new SmartTranslateOcrTextLine(
                "Hello",
                0,
                0,
                100,
                20,
                0.98,
                string.Empty,
                new List<OcrPoint>
                {
                    new OcrPoint(10, 20),
                    new OcrPoint(110, 20),
                    new OcrPoint(110, 40),
                    new OcrPoint(10, 40)
                });

            var placement = RecognizedTextLayoutMapper.Map(
                line,
                200,
                100,
                50,
                300,
                400,
                200,
                0,
                0);

            Assert.AreEqual(70, placement.Left, 0.001);
            Assert.AreEqual(220, placement.Top, 0.001);
            Assert.AreEqual(40, placement.Height, 0.001);
        }

        [TestMethod]
        public void RapidOcrPayloadParserKeepsPolygonAndImageSize()
        {
            var method = typeof(RapidOcrProcessClient).GetMethod(
                "ParseResult",
                BindingFlags.NonPublic | BindingFlags.Static);
            Assert.IsNotNull(method);

            var result = (SmartTranslateResult)method!.Invoke(null, new object[]
            {
                "{\"ok\":true,\"image_size\":{\"width\":640,\"height\":480},\"items\":[{\"text\":\"A\",\"score\":0.9,\"polygon\":[[10,20],[110,20],[110,44],[10,44]]}]}"
            })!;

            Assert.AreEqual("A", result.OutputText);
            Assert.AreEqual("pixel_top_left", result.OcrCoordinateSystem);
            Assert.AreEqual(1, result.OcrLayoutLines.Count);
            Assert.AreEqual(4, result.OcrLayoutLines[0].Polygon.Count);
            Assert.AreEqual(100, result.OcrLayoutLines[0].Width, 0.001);
            Assert.AreEqual(24, result.OcrLayoutLines[0].Height, 0.001);
        }

        [TestMethod]
        public void RapidOcrPayloadParserSkipsEmptyOrInvalidLines()
        {
            var method = typeof(RapidOcrProcessClient).GetMethod(
                "ParseResult",
                BindingFlags.NonPublic | BindingFlags.Static);
            Assert.IsNotNull(method);

            var result = (SmartTranslateResult)method!.Invoke(null, new object[]
            {
                "{\"ok\":true,\"image_size\":{\"width\":640,\"height\":480},\"items\":[{\"text\":\" \",\"score\":0.9,\"polygon\":[[10,20],[110,20],[110,44],[10,44]]},{\"text\":\"bad\",\"score\":0.9,\"bbox\":{\"x\":0,\"y\":0,\"w\":0,\"h\":0}}]}"
            })!;

            Assert.AreEqual(0, result.OcrLayoutLines.Count);
            Assert.AreEqual(string.Empty, result.OutputText);
        }

        [TestMethod]
        public void RapidOcrWorkerArgumentsForwardAutoCorrectChoice()
        {
            var method = typeof(RapidOcrProcessClient).GetMethod(
                "BuildWorkerArguments",
                BindingFlags.NonPublic | BindingFlags.Static);
            Assert.IsNotNull(method);

            var enabled = (string)method!.Invoke(null, new object[] { "worker.py", "image.png", true })!;
            var disabled = (string)method.Invoke(null, new object[] { "worker.py", "image.png", false })!;

            StringAssert.Contains(enabled, "--auto-correct true");
            StringAssert.Contains(disabled, "--auto-correct false");
        }

        [TestMethod]
        public void RapidOcrRuntimeResolverPrefersPluginAssemblyDirectoryOverHostBaseDirectory()
        {
            var root = Path.Combine(Path.GetTempPath(), "Moyu.Cdr.Tests", Guid.NewGuid().ToString("N"));
            var pluginDirectory = Path.Combine(root, "Addons", "Moyu.Cdr");
            var runtimeDirectory = Path.Combine(pluginDirectory, "Assets", "RapidOCR");
            Directory.CreateDirectory(runtimeDirectory);
            File.WriteAllText(Path.Combine(runtimeDirectory, "python.exe"), string.Empty);
            File.WriteAllText(Path.Combine(runtimeDirectory, "rapidocr_worker.py"), string.Empty);

            try
            {
                var method = typeof(CoreServiceFactory).GetMethod(
                    "ResolveRapidOcrRoot",
                    BindingFlags.NonPublic | BindingFlags.Static);
                Assert.IsNotNull(method);

                var resolved = (string)method!.Invoke(null, new object[]
                {
                    Path.Combine(pluginDirectory, "Moyu.Cdr.Core.dll"),
                    Path.Combine(root, "Programs64")
                })!;

                Assert.AreEqual(Path.GetFullPath(runtimeDirectory), Path.GetFullPath(resolved));
            }
            finally
            {
                if (Directory.Exists(root))
                {
                    Directory.Delete(root, true);
                }
            }
        }
    }
}
