using System.Collections.Generic;

namespace Moyu.Cdr.Core.Host
{
    public sealed class BatchLayoutOptions
    {
        public int PerRow { get; set; } = 3;
        public double PageMargin { get; set; }
        public double HorizontalSpacing { get; set; }
        public double VerticalSpacing { get; set; }
        public string ImageFit { get; set; } = "fill";
        public bool AutoPage { get; set; }
        public int AutoPageStartPage { get; set; } = 2;
        public bool GroupLayouts { get; set; } = true;
        public bool SkipFirstRow { get; set; } = true;
        public string DataSource { get; set; } = "excel";
        public bool HasTemplate { get; set; }
        public IReadOnlyList<int> TemplateShapeIds { get; set; } = new List<int>();
        public IReadOnlyList<BatchLayoutBinding> Bindings { get; set; } = new List<BatchLayoutBinding>();
        public IReadOnlyList<IDictionary<string, string>> Rows { get; set; } = new List<IDictionary<string, string>>();
    }
}
