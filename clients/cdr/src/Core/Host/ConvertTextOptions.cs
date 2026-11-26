namespace Moyu.Cdr.Core.Host
{
    public sealed class ConvertTextOptions
    {
        public ConvertTextOptions(bool includeHidden, bool includeText, bool includeOutline, bool includeShape)
        {
            IncludeHidden = includeHidden;
            IncludeText = includeText;
            IncludeOutline = includeOutline;
            IncludeShape = includeShape;
        }

        public bool IncludeHidden { get; }

        public bool IncludeText { get; }

        public bool IncludeOutline { get; }

        public bool IncludeShape { get; }
    }
}
