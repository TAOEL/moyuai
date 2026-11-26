using System.Threading;
using System.Threading.Tasks;

namespace Moyu.Cdr.Core.Tools.SmartTranslate
{
    public interface ITranslationClient
    {
        Task<SmartTranslateResult> TranslateAsync(SmartTranslateOptions options, CancellationToken token);
        Task<SmartTranslateResult> ExtractTextFromImageAsync(SmartTranslateOptions options, string imageData, string mimeType, CancellationToken token);
        Task TestConnectionAsync(SmartTranslateOptions options, CancellationToken token);
    }
}
