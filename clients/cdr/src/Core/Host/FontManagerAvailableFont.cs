namespace Moyu.Cdr.Core.Host
{
    public sealed class FontManagerAvailableFont
    {
        public FontManagerAvailableFont(string family, string displayName, string styleName)
        {
            Family = family ?? string.Empty;
            DisplayName = string.IsNullOrWhiteSpace(displayName) ? Family : displayName;
            StyleName = styleName ?? string.Empty;
        }

        public string Family { get; }

        public string DisplayName { get; }

        public string StyleName { get; }
    }
}
