using System.Collections.Generic;

namespace Moyu.Cdr.Core.Host
{
    public sealed class BatchExportResult
    {
        public BatchExportResult(int exported, string outputFolder, IReadOnlyList<string> files)
        {
            Exported = exported;
            OutputFolder = outputFolder;
            Files = files;
        }

        public int Exported { get; }
        public string OutputFolder { get; }
        public IReadOnlyList<string> Files { get; }
    }
}
