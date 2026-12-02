using System.Collections.Generic;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Moyu.Cdr.Core.Host;
using Moyu.Cdr.Core.Tools.ConvertText;

namespace Moyu.Cdr.Tests
{
    [TestClass]
    public sealed class ConvertTextProgressTrackerTests
    {
        [TestMethod]
        public void PublishesByProcessedObjectBatchAndFinalProgress()
        {
            var published = new List<ConvertTextResult>();
            var tracker = new ConvertTextProgressTracker(50, 120, published.Add);

            for (var processed = 1; processed <= 120; processed++)
            {
                tracker.ReportProcessed(converted: processed, skipped: 0);
            }

            Assert.AreEqual(3, published.Count);
            Assert.AreEqual(3, tracker.PublishedCount);
            Assert.AreEqual(50, published[0].Converted);
            Assert.AreEqual(100, published[1].Converted);
            Assert.AreEqual(120, published[2].Converted);
        }

        [TestMethod]
        public void SkippedOnlyShapesPublishFinalProgressOnce()
        {
            var published = new List<ConvertTextResult>();
            var tracker = new ConvertTextProgressTracker(50, 3, published.Add);

            tracker.ReportProcessed(converted: 0, skipped: 1);
            tracker.ReportProcessed(converted: 0, skipped: 2);
            tracker.ReportProcessed(converted: 0, skipped: 3);
            tracker.ReportProcessed(converted: 0, skipped: 3);

            Assert.AreEqual(1, published.Count);
            Assert.AreEqual(1, tracker.PublishedCount);
            Assert.AreEqual(0, published[0].Converted);
            Assert.AreEqual(3, published[0].Skipped);
            Assert.AreEqual(3, published[0].Total);
        }

        [TestMethod]
        public void ExplicitProcessedCountPreventsOperationCountFromAdvancingProgress()
        {
            var published = new List<ConvertTextResult>();
            var tracker = new ConvertTextProgressTracker(2, 2, published.Add);

            tracker.ReportProcessed(converted: 1, skipped: 0, processed: 1, textCount: 1, outlineCount: 1, shapeCount: 0);
            tracker.ReportProcessed(converted: 2, skipped: 0, processed: 2, textCount: 2, outlineCount: 2, shapeCount: 0);

            Assert.AreEqual(1, published.Count);
            Assert.AreEqual(1, tracker.PublishedCount);
            Assert.AreEqual(2, published[0].Converted);
            Assert.AreEqual(2, published[0].Total);
            Assert.AreEqual(2, published[0].TextCount);
            Assert.AreEqual(2, published[0].OutlineCount);
        }

        [TestMethod]
        public void InvalidBatchSizeFallsBackToDefaultBatchSize()
        {
            var published = new List<ConvertTextResult>();
            var tracker = new ConvertTextProgressTracker(0, 51, published.Add);

            for (var processed = 1; processed <= 51; processed++)
            {
                tracker.ReportProcessed(converted: processed, skipped: 0);
            }

            Assert.AreEqual(2, published.Count);
            Assert.AreEqual(2, tracker.PublishedCount);
            Assert.AreEqual(50, published[0].Converted);
            Assert.AreEqual(51, published[1].Converted);
        }

        [TestMethod]
        public void UnknownTotalPublishesByBatchWithoutPreCounting()
        {
            var published = new List<ConvertTextResult>();
            var tracker = new ConvertTextProgressTracker(2, -1, published.Add);

            tracker.ReportProcessed(converted: 1, skipped: 0, processed: 1, textCount: 1, outlineCount: 0, shapeCount: 0);
            tracker.ReportProcessed(converted: 2, skipped: 0, processed: 2, textCount: 2, outlineCount: 0, shapeCount: 0);
            tracker.ReportProcessed(converted: 3, skipped: 0, processed: 3, textCount: 3, outlineCount: 0, shapeCount: 0);
            tracker.ReportProcessed(converted: 4, skipped: 0, processed: 4, textCount: 4, outlineCount: 0, shapeCount: 0);

            Assert.AreEqual(2, published.Count);
            Assert.AreEqual(2, tracker.PublishedCount);
            Assert.AreEqual(2, published[0].Total);
            Assert.AreEqual(4, published[1].Total);
            Assert.AreEqual(4, published[1].Converted);
        }
    }
}
