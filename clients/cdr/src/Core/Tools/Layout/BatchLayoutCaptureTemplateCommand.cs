using System.Threading;
using System.Threading.Tasks;
using Moyu.Cdr.Bridge.Commands;
using Moyu.Cdr.Bridge.DTO;
using Moyu.Cdr.Shared;

namespace Moyu.Cdr.Core.Tools.Layout
{
    public sealed class BatchLayoutCaptureTemplateCommand : IBridgeCommand
    {
        private readonly BatchLayoutSelectionService _service;

        public BatchLayoutCaptureTemplateCommand(BatchLayoutSelectionService service)
        {
            _service = service;
        }

        public string Action => Actions.BatchLayoutCaptureTemplate;
        public bool RequiresReadyState => true;

        public Task<ResponseDto> ExecuteAsync(RequestDto request, CancellationToken token)
        {
            return _service.CaptureTemplateAsync(request, token);
        }
    }
}
