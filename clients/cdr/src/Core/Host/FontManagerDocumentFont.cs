using System.Collections.Generic;
using System.Linq;

namespace Moyu.Cdr.Core.Host
{
    public sealed class FontManagerDocumentFont
    {
        public FontManagerDocumentFont(string family, int count, IReadOnlyList<int> pageNumbers)
        {
            Family = family ?? string.Empty;
            Count = count;
            PageNumbers = pageNumbers == null
                ? new List<int>()
                : pageNumbers.Distinct().OrderBy(page => page).ToArray();
        }

        public string Family { get; }
        public int Count { get; }
        public IReadOnlyList<int> PageNumbers { get; }
    }
}
