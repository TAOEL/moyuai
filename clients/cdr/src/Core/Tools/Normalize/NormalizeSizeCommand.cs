using System.Threading;
using System.Threading.Tasks;
using Moyu.Cdr.Bridge.Commands;
using Moyu.Cdr.Bridge.DTO;
using Moyu.Cdr.Shared;

namespace Moyu.Cdr.Core.Tools.Normalize
{
    public sealed class NormalizeSizeCommand : IBridgeCommand
    {
        private readonly NormalizeSizeService _service;

        public NormalizeSizeCommand(NormalizeSizeService service)
        {
            _service = service;
        }

        public string Action => Actions.NormalizeSize;
        public bool RequiresReadyState => true;

        public Task<ResponseDto> ExecuteAsync(RequestDto request, CancellationToken token) => _service.ExecuteAsync(request, token);
    }
}
