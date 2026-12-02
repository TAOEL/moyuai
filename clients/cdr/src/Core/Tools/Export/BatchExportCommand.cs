using System.Threading;
using System.Threading.Tasks;
using Moyu.Cdr.Bridge.Commands;
using Moyu.Cdr.Bridge.DTO;
using Moyu.Cdr.Shared;

namespace Moyu.Cdr.Core.Tools.Export
{
    public sealed class BatchExportCommand : IBridgeCommand
    {
        private readonly BatchExportService _service;

        public BatchExportCommand(BatchExportService service)
        {
            _service = service;
        }

        public string Action => Actions.BatchExport;
        public bool RequiresReadyState => true;

        public Task<ResponseDto> ExecuteAsync(RequestDto request, CancellationToken token)
        {
            return _service.ExecuteAsync(request, token);
        }
    }
}
