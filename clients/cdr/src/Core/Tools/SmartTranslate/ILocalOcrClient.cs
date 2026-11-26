using System.Threading;
using System.Threading.Tasks;

namespace Moyu.Cdr.Core.Tools.SmartTranslate
{
    public interface ILocalOcrClient
    {
        bool IsAvailable { get; }

        Task<SmartTranslateResult> ExtractTextFromImageAsync(
            string imageData,
            string mimeType,
            bool autoCorrect,
            CancellationToken token);
    }
}
