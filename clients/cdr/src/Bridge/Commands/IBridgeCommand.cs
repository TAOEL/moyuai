using System.Threading;
using System.Threading.Tasks;
using Moyu.Cdr.Bridge.DTO;

namespace Moyu.Cdr.Bridge.Commands
{
    public interface IBridgeCommand
    {
        string Action { get; }
        bool RequiresReadyState { get; }
        Task<ResponseDto> ExecuteAsync(RequestDto request, CancellationToken token);
    }
}
