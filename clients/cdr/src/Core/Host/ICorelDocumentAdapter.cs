using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Moyu.Cdr.Core.Selection;
using Moyu.Cdr.Shared;

namespace Moyu.Cdr.Core.Host
{
    public interface ICorelDocumentAdapter
    {
        bool HasOpenDocument { get; }
        Task<SelectionSnapshot> CaptureSelectionSnapshotAsync(CancellationToken token);
        Task<IReadOnlyList<CorelShapeSnapshot>> GetShapeSnapshotsAsync(ToolRange range, SelectionSnapshot? selectionSnapshot, bool includeHidden, CancellationToken token);
        Task<IReadOnlyList<CorelShapeSnapshot>> GetBatchLayoutShapeSnapshotsAsync(SelectionSnapshot selectionSnapshot, bool includeHidden, CancellationToken token);
        Task<bool> CanResolveSelectionSnapshotAsync(SelectionSnapshot selectionSnapshot, CancellationToken token);
        Task<ConvertTextResult> ConvertTextAsync(ToolRange range, SelectionSnapshot? selectionSnapshot, ConvertTextOptions options, int batchSize, Action<ConvertTextResult> progress, CancellationToken token);
        Task<int> CenterObjectsAsync(SelectionSnapshot selectionSnapshot, string mode, CancellationToken token);
        Task<int> NormalizeSizeAsync(SelectionSnapshot selectionSnapshot, NormalizeSizeOptions options, CancellationToken token);
        Task<int> CleanupRedundantAsync(CancellationToken token);
        Task<BatchExportDocumentInfo> GetBatchExportDocumentInfoAsync(CancellationToken token);
        Task<BatchExportResult> BatchExportAsync(BatchExportOptions options, Action<int, int, string?> progress, CancellationToken token);
        Task BindBatchLayoutSelectionAsync(SelectionSnapshot selectionSnapshot, string field, string targetType, CancellationToken token);
        Task<BatchLayoutResult> BatchLayoutAsync(SelectionSnapshot selectionSnapshot, BatchLayoutOptions options, Action<BatchLayoutProgress> progress, CancellationToken token);
        Task<BannerBatchMakeResult> BannerBatchMakeAsync(BannerBatchMakeOptions options, Action<BannerBatchMakeProgress> progress, CancellationToken token);
        Task<IReadOnlyList<FontManagerAvailableFont>> GetAvailableFontsAsync(CancellationToken token);
        Task<IReadOnlyList<FontManagerDocumentFont>> GetDocumentFontsAsync(ToolRange range, SelectionSnapshot? selectionSnapshot, CancellationToken token);
        Task<string> GetSelectionTextAsync(SelectionSnapshot selectionSnapshot, CancellationToken token);
        Task<FontManagerApplyResult> ApplyFontAsync(FontManagerApplyOptions options, SelectionSnapshot? selectionSnapshot, CancellationToken token);
        Task<FontManagerCreateDocumentFontListResult> CreateDocumentFontListAsync(IReadOnlyList<FontManagerDocumentFont> fonts, CancellationToken token);
        Task<SmartTranslateApplyResult> ReplaceSelectionTextAsync(SelectionSnapshot selectionSnapshot, string replacementText, CancellationToken token);
        Task<SmartTranslateInsertResult> InsertTranslatedTextAsync(string text, SelectionSnapshot? selectionSnapshot, int offsetX, int offsetY, bool deleteOriginal, string fontName, string textColor, CancellationToken token);
        Task<SmartTranslateInsertResult> InsertRecognizedTextLayoutAsync(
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
            CancellationToken token);
        Task<SmartTranslateCaptureResult> CaptureSelectionImageAsync(SelectionSnapshot selectionSnapshot, CancellationToken token);
    }
}
