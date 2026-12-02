using Moyu.Cdr.Shared;
using System.Collections.Generic;

namespace Moyu.Cdr.Core.Host
{
    public sealed class BatchExportOptions
    {
        public ToolRange Range { get; set; } = ToolRange.Selection;
        public string OutputFolder { get; set; } = string.Empty;
        public string Format { get; set; } = "PNG";
        public string Mode { get; set; } = "selection";
        public string SubMode { get; set; } = "whole";
        public IReadOnlyList<int> SelectionShapeIds { get; set; } = new List<int>();
        public int? PageFrom { get; set; }
        public int? PageTo { get; set; }
        public bool SeparatePages { get; set; }
        public bool OpenFolderAfterExport { get; set; } = true;
        public string Customer { get; set; } = string.Empty;
        public string Craft { get; set; } = string.Empty;
        public string Spec { get; set; } = string.Empty;
        public string Unit { get; set; } = "mm";
        public string Quantity { get; set; } = string.Empty;
        public string QuantityUnit { get; set; } = string.Empty;
        public IReadOnlyList<string> NamingParts { get; set; } = new List<string> { "sequence" };
        public string Joiner { get; set; } = "_";
        public int? Dpi { get; set; }
        public string ColorMode { get; set; } = "Auto";
        public string Scale { get; set; } = "1x";
        public string ScaleUnit { get; set; } = "x";
        public double ScaleFactor { get; set; } = 1;
        public bool IncludeBleed { get; set; }
        public bool TransparentBackground { get; set; } = true;
        public bool IccProfile { get; set; }
        public bool OverprintBlack { get; set; }
        public bool LzwCompression { get; set; }
        public bool SmoothEdges { get; set; }
    }
}
