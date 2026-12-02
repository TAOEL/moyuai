using System;
using Moyu.Cdr.Core.Host;

namespace Moyu.Cdr.Core.Tools.ConvertText
{
    public sealed class ConvertTextProgressTracker
    {
        private readonly int _batchSize;
        private readonly int _total;
        private readonly bool _hasKnownTotal;
        private readonly Action<ConvertTextResult> _publish;
        private int _lastPublishedProcessed;

        public ConvertTextProgressTracker(int batchSize, int total, Action<ConvertTextResult> publish)
        {
            _batchSize = batchSize > 0 ? batchSize : 50;
            _hasKnownTotal = total >= 0;
            _total = total;
            _publish = publish;
        }

        public int PublishedCount { get; private set; }

        public void ReportProcessed(int converted, int skipped)
        {
            ReportProcessed(converted, skipped, converted + skipped, 0, 0, 0);
        }

        public void ReportProcessed(int converted, int skipped, int processed, int textCount, int outlineCount, int shapeCount)
        {
            if (_hasKnownTotal)
            {
                processed = Math.Min(processed, _total);
            }

            if (processed <= 0)
            {
                return;
            }

            if (processed <= _lastPublishedProcessed)
            {
                return;
            }

            if (processed - _lastPublishedProcessed >= _batchSize || (_hasKnownTotal && processed == _total))
            {
                _publish(new ConvertTextResult(converted, skipped, _hasKnownTotal ? _total : processed, textCount, outlineCount, shapeCount));
                PublishedCount++;
                _lastPublishedProcessed = processed;
            }
        }
    }
}
