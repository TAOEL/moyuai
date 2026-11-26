using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Moyu.Cdr.Core.Selection;
using Moyu.Cdr.Shared;

namespace Moyu.Cdr.Core.Host
{
    public sealed class NullCorelDocumentAdapter : ICorelDocumentAdapter
    {
        public bool HasOpenDocument => false;

        public Task<SelectionSnapshot> CaptureSelectionSnapshotAsync(CancellationToken token)
        {
            return Task.FromResult(new SelectionSnapshot(Array.Empty<int>()));
        }

        public Task<IReadOnlyList<CorelShapeSnapshot>> GetShapeSnapshotsAsync(ToolRange range, SelectionSnapshot? selectionSnapshot, bool includeHidden, CancellationToken token)
        {
            return Task.FromResult<IReadOnlyList<CorelShapeSnapshot>>(Array.Empty<CorelShapeSnapshot>());
        }

        public Task<IReadOnlyList<CorelShapeSnapshot>> GetBatchLayoutShapeSnapshotsAsync(SelectionSnapshot selectionSnapshot, bool includeHidden, CancellationToken token)
        {
            return Task.FromResult<IReadOnlyList<CorelShapeSnapshot>>(Array.Empty<CorelShapeSnapshot>());
        }

        public Task<bool> CanResolveSelectionSnapshotAsync(SelectionSnapshot selectionSnapshot, CancellationToken token)
        {
            return Task.FromResult(false);
        }

        public Task<ConvertTextResult> ConvertTextAsync(ToolRange range, SelectionSnapshot? selectionSnapshot, ConvertTextOptions options, int batchSize, Action<ConvertTextResult> progress, CancellationToken token)
        {
            return Task.FromResult(new ConvertTextResult(0, 0, 0));
        }

        public Task<int> CenterObjectsAsync(SelectionSnapshot selectionSnapshot, string mode, CancellationToken token)
        {
            return Task.FromResult(0);
        }

        public Task<int> NormalizeSizeAsync(SelectionSnapshot selectionSnapshot, NormalizeSizeOptions options, CancellationToken token)
        {
            return Task.FromResult(0);
        }

        public Task<int> CleanupRedundantAsync(CancellationToken token)
        {
            return Task.FromResult(0);
        }

        public Task<BatchExportDocumentInfo> GetBatchExportDocumentInfoAsync(CancellationToken token)
        {
            return Task.FromResult(new BatchExportDocumentInfo(string.Empty, string.Empty, string.Empty));
        }

        public Task<BatchExportResult> BatchExportAsync(BatchExportOptions options, Action<int, int, string?> progress, CancellationToken token)
        {
            return Task.FromResult(new BatchExportResult(0, options.OutputFolder, Array.Empty<string>()));
        }

        public Task BindBatchLayoutSelectionAsync(SelectionSnapshot selectionSnapshot, string field, string targetType, CancellationToken token)
        {
            return Task.CompletedTask;
        }

        public Task<BatchLayoutResult> BatchLayoutAsync(SelectionSnapshot selectionSnapshot, BatchLayoutOptions options, Action<BatchLayoutProgress> progress, CancellationToken token)
        {
            return Task.FromResult(new BatchLayoutResult(0, 0, 0));
        }

        public Task<BannerBatchMakeResult> BannerBatchMakeAsync(BannerBatchMakeOptions options, Action<BannerBatchMakeProgress> progress, CancellationToken token)
        {
            return Task.FromResult(new BannerBatchMakeResult(0, options.Rows.Count, 0));
        }

        public Task<IReadOnlyList<FontManagerAvailableFont>> GetAvailableFontsAsync(CancellationToken token)
        {
            return Task.FromResult<IReadOnlyList<FontManagerAvailableFont>>(Array.Empty<FontManagerAvailableFont>());
        }

        public Task<IReadOnlyList<FontManagerDocumentFont>> GetDocumentFontsAsync(ToolRange range, SelectionSnapshot? selectionSnapshot, CancellationToken token)
        {
            return Task.FromResult<IReadOnlyList<FontManagerDocumentFont>>(Array.Empty<FontManagerDocumentFont>());
        }

        public Task<string> GetSelectionTextAsync(SelectionSnapshot selectionSnapshot, CancellationToken token)
        {
            return Task.FromResult(string.Empty);
        }

        public Task<FontManagerApplyResult> ApplyFontAsync(FontManagerApplyOptions options, SelectionSnapshot? selectionSnapshot, CancellationToken token)
        {
            return Task.FromResult(new FontManagerApplyResult(0, 0));
        }

        public Task<FontManagerCreateDocumentFontListResult> CreateDocumentFontListAsync(IReadOnlyList<FontManagerDocumentFont> fonts, CancellationToken token)
        {
            return Task.FromResult(new FontManagerCreateDocumentFontListResult(0, fonts?.Count ?? 0));
        }

        public Task<SmartTranslateApplyResult> ReplaceSelectionTextAsync(SelectionSnapshot selectionSnapshot, string replacementText, CancellationToken token)
        {
            return Task.FromResult(new SmartTranslateApplyResult(0, 0));
        }

        public Task<SmartTranslateInsertResult> InsertTranslatedTextAsync(string text, SelectionSnapshot? selectionSnapshot, int offsetX, int offsetY, bool deleteOriginal, string fontName, string textColor, CancellationToken token)
        {
            return Task.FromResult(new SmartTranslateInsertResult(0));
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
            return Task.FromResult(new SmartTranslateInsertResult(0));
        }

        public Task<SmartTranslateCaptureResult> CaptureSelectionImageAsync(SelectionSnapshot selectionSnapshot, CancellationToken token)
        {
            return Task.FromResult(new SmartTranslateCaptureResult(string.Empty, string.Empty));
        }
    }
}
