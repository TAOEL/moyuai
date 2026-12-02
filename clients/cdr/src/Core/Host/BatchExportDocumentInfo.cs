namespace Moyu.Cdr.Core.Host
{
    public sealed class BatchExportDocumentInfo
    {
        public BatchExportDocumentInfo(string documentName, string documentNameWithoutExtension, string documentDirectory, int pageCount = 0)
        {
            DocumentName = documentName ?? string.Empty;
            DocumentNameWithoutExtension = documentNameWithoutExtension ?? string.Empty;
            DocumentDirectory = documentDirectory ?? string.Empty;
            PageCount = pageCount < 0 ? 0 : pageCount;
        }

        public string DocumentName { get; }
        public string DocumentNameWithoutExtension { get; }
        public string DocumentDirectory { get; }
        public int PageCount { get; }
    }
}
