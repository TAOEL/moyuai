using System.Threading;
using System.Threading.Tasks;
using Moyu.Cdr.Bridge.DTO;

namespace Moyu.Cdr.Core.Tools
{
    public interface IToolService
    {
        Task<ResponseDto> ExecuteAsync(RequestDto dto, CancellationToken token);
    }
}
