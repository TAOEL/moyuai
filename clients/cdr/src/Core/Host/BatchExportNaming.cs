using System.Collections.Generic;

namespace Moyu.Cdr.Core.Host
{
    public sealed class BatchExportNaming
    {
        public string Spec { get; set; } = string.Empty;
        public string Quantity { get; set; } = string.Empty;
        public string QuantityUnit { get; set; } = string.Empty;
        public IReadOnlyList<string> Parts { get; set; } = new List<string> { "customer", "craft" };
    }
}
