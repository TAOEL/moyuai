using Moyu.Cdr.Shared;

namespace Moyu.Cdr.Core.Host
{
    public sealed class FontManagerApplyOptions
    {
        public ToolRange Range { get; set; } = ToolRange.Selection;
        public string? SourceFont { get; set; }
        public string TargetFont { get; set; } = string.Empty;
    }
}
