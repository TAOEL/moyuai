using System;
using System.Collections.Generic;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Moyu.Cdr.Host.Environment;

namespace Moyu.Cdr.Tests
{
    [TestClass]
    public sealed class BannerTextLayoutTests
    {
        [TestMethod]
        public void DefaultAndSingleStylesKeepOneLine()
        {
            Assert.AreEqual(1, BannerTextLayout.ResolveLines("开业大吉财源广进", "default").Count);
            Assert.AreEqual(1, BannerTextLayout.ResolveLines("开业大吉财源广进", "单行").Count);
            Assert.AreEqual(1, BannerTextLayout.ResolveLines("开业大吉财源广进", string.Empty).Count);
        }

        [TestMethod]
        public void DoubleStyleSplitsIntoTwoLines()
        {
            var lines = BannerTextLayout.ResolveLines("开业大吉财源广进", "双行");

            Assert.AreEqual(2, lines.Count);
            Assert.AreEqual("开业大吉财源广进", string.Concat(lines));
        }

        [TestMethod]
        public void DoubleStylePrefersNaturalBreakCharacter()
        {
            var lines = BannerTextLayout.ResolveLines("开业大吉，财源广进", "双行");

            Assert.AreEqual(2, lines.Count);
            Assert.AreEqual("开业大吉，", lines[0]);
            Assert.AreEqual("财源广进", lines[1]);
        }

        [TestMethod]
        public void DoubleStyleFallsBackForTooShortContent()
        {
            Assert.AreEqual(1, BannerTextLayout.ResolveLines("开业", "双行").Count);
        }

        [TestMethod]
        public void UnknownStyleNormalizesToDefault()
        {
            Assert.AreEqual("default", BannerTextLayout.NormalizeStyle("未知样式"));
            Assert.AreEqual("single", BannerTextLayout.NormalizeStyle("单行"));
            Assert.AreEqual("double", BannerTextLayout.NormalizeStyle("双行"));
        }

        [TestMethod]
        public void FontSizeConversionRespectsPointBounds()
        {
            Assert.AreEqual(4, BannerTextLayout.ConvertMmToPoints(0.01), 0.001);
            Assert.AreEqual(160, BannerTextLayout.ConvertMmToPoints(10000), 0.001);
            Assert.AreEqual(28.35, Math.Round(BannerTextLayout.ConvertMmToPoints(10), 2), 0.01);
        }

        [TestMethod]
        public void TextWidthRatioLeavesSideMargin()
        {
            Assert.IsTrue(BannerTextLayout.MaxTextWidthRatio < 1);
            Assert.IsTrue(BannerTextLayout.MaxTextWidthRatio >= 0.8);
        }
    }
}
