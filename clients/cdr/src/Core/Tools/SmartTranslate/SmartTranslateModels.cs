using System.Collections.Generic;
using Moyu.Cdr.Core.Host;

namespace Moyu.Cdr.Core.Tools.SmartTranslate
{
    public sealed class SmartTranslateOptions
    {
        public string Mode { get; set; } = "QuickTranslate";
        public string SourceLanguage { get; set; } = "auto";
        public string TargetLanguage { get; set; } = "en";
        public string InputText { get; set; } = string.Empty;
        public string Prompt { get; set; } = string.Empty;
        public string Provider { get; set; } = string.Empty;
        public string Endpoint { get; set; } = string.Empty;
        public string Model { get; set; } = string.Empty;
        public string ApiKey { get; set; } = string.Empty;
        public string ApiFormat { get; set; } = "OpenAI";
        public string HttpProxy { get; set; } = string.Empty;
        public IReadOnlyList<SmartTranslateMessage> Messages { get; set; } = new List<SmartTranslateMessage>();
    }

    public sealed class SmartTranslateMessage
    {
        public string Role { get; set; } = "user";
        public string Content { get; set; } = string.Empty;
    }

    public sealed class SmartTranslateResult
    {
        public SmartTranslateResult(string outputText, string provider, string model)
            : this(outputText, provider, model, new List<SmartTranslateOcrTextLine>(), string.Empty)
        {
        }

        public SmartTranslateResult(string outputText, string provider, string model, IReadOnlyList<SmartTranslateOcrTextLine> ocrLayoutLines)
            : this(outputText, provider, model, ocrLayoutLines, string.Empty)
        {
        }

        public SmartTranslateResult(string outputText, string provider, string model, IReadOnlyList<SmartTranslateOcrTextLine> ocrLayoutLines, string ocrCoordinateSystem)
            : this(
                outputText,
                provider,
                model,
                ocrLayoutLines,
                ocrCoordinateSystem,
                null)
        {
        }

        public SmartTranslateResult(
            string outputText,
            string provider,
            string model,
            OcrDocument? ocrDocument)
            : this(
                outputText,
                provider,
                model,
                ocrDocument?.ToLegacyLines() ?? new List<SmartTranslateOcrTextLine>(),
                ocrDocument?.CoordinateSystem ?? string.Empty,
                ocrDocument)
        {
        }

        private SmartTranslateResult(
            string outputText,
            string provider,
            string model,
            IReadOnlyList<SmartTranslateOcrTextLine> ocrLayoutLines,
            string ocrCoordinateSystem,
            OcrDocument? ocrDocument)
        {
            OutputText = outputText ?? string.Empty;
            Provider = provider ?? string.Empty;
            Model = model ?? string.Empty;
            OcrLayoutLines = ocrLayoutLines ?? new List<SmartTranslateOcrTextLine>();
            OcrCoordinateSystem = ocrCoordinateSystem ?? string.Empty;
            OcrDocument = ocrDocument;
        }

        public string OutputText { get; }
        public string Provider { get; }
        public string Model { get; }
        public IReadOnlyList<SmartTranslateOcrTextLine> OcrLayoutLines { get; }
        public string OcrCoordinateSystem { get; }
        public OcrDocument? OcrDocument { get; }
    }
}
