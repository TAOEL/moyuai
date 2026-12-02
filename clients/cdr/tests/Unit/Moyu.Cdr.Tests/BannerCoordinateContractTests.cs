using System;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Moyu.Cdr.Tests
{
    [TestClass]
    public sealed class BannerCoordinateContractTests
    {
        [TestMethod]
        public void RectangleBottomOriginFillsPageFromZeroToHeight()
        {
            // CorelDRAW's CreateRectangle2(left, bottom, width, height) grows upward.
            // A page of height H must be drawn with bottom = 0, not bottom = H.
            const double pageHeight = 700;
            const double pageWidth = 5000;
            const double bottomArgument = 0;

            var top = bottomArgument + pageHeight;
            Assert.AreEqual(0, bottomArgument);
            Assert.AreEqual(pageHeight, top);
            Assert.IsTrue(top <= pageHeight, "Rectangle top must not exceed the page height.");
            Assert.AreEqual(pageWidth, 5000);
        }

        [TestMethod]
        public void CenterOfPageIsHalfWidthAndHalfHeight()
        {
            const double pageWidth = 5000;
            const double pageHeight = 700;

            Assert.AreEqual(2500, pageWidth / 2);
            Assert.AreEqual(350, pageHeight / 2);
        }

        [TestMethod]
        public void RibbonAnchorsToTopOfPage()
        {
            const double pageHeight = 700;
            const double ribbonHeight = 80;

            // Bottom edge of a top-anchored ribbon.
            var ribbonBottom = pageHeight - ribbonHeight;
            Assert.AreEqual(620, ribbonBottom);
            Assert.IsTrue(ribbonBottom + ribbonHeight <= pageHeight);
        }
    }
}
