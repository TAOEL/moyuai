using System.Threading;
using System.Threading.Tasks;
using Moyu.Cdr.Bridge.Commands;
using Moyu.Cdr.Bridge.DTO;
using Moyu.Cdr.Shared;

namespace Moyu.Cdr.Core.Tools.Layout
{
    public sealed class BatchLayoutBindSelectionCommand : IBridgeCommand
    {
        private readonly BatchLayoutSelectionService _service;

        public BatchLayoutBindSelectionCommand(BatchLayoutSelectionService service)
        {
            _service = service;
        }

        public string Action => Actions.BatchLayoutBindSelection;
        public bool RequiresReadyState => true;

        public Task<ResponseDto> ExecuteAsync(RequestDto request, CancellationToken token)
        {
            return _service.BindSelectionAsync(request, token);
        }
    }
}
