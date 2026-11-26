using System.Threading;
using System.Threading.Tasks;
using Moyu.Cdr.Bridge.Commands;
using Moyu.Cdr.Bridge.DTO;
using Moyu.Cdr.Shared;

namespace Moyu.Cdr.Core.Tools.Layout
{
    public sealed class BatchLayoutCommand : IBridgeCommand
    {
        private readonly BatchLayoutService _service;

        public BatchLayoutCommand(BatchLayoutService service)
        {
            _service = service;
        }

        public string Action => Actions.BatchLayout;
        public bool RequiresReadyState => true;

        public Task<ResponseDto> ExecuteAsync(RequestDto request, CancellationToken token)
        {
            return _service.ExecuteAsync(request, token);
        }
    }
}
