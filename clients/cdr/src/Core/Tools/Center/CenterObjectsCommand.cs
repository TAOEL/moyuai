using System.Threading;
using System.Threading.Tasks;
using Moyu.Cdr.Bridge.Commands;
using Moyu.Cdr.Bridge.DTO;
using Moyu.Cdr.Shared;

namespace Moyu.Cdr.Core.Tools.Center
{
    public sealed class CenterObjectsCommand : IBridgeCommand
    {
        private readonly CenterObjectsService _service;

        public CenterObjectsCommand(CenterObjectsService service)
        {
            _service = service;
        }

        public string Action => Actions.CenterObjects;
        public bool RequiresReadyState => true;

        public Task<ResponseDto> ExecuteAsync(RequestDto request, CancellationToken token) => _service.ExecuteAsync(request, token);
    }
}
