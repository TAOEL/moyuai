using System.Threading;
using System.Threading.Tasks;
using Moyu.Cdr.Bridge.Commands;
using Moyu.Cdr.Bridge.DTO;
using Moyu.Cdr.Shared;

namespace Moyu.Cdr.Core.Tools.Export
{
    public sealed class BatchExportReadDocumentInfoCommand : IBridgeCommand
    {
        private readonly BatchExportService _service;

        public BatchExportReadDocumentInfoCommand(BatchExportService service)
        {
            _service = service;
        }

        public string Action => Actions.BatchExportReadDocumentInfo;
        public bool RequiresReadyState => true;

        public Task<ResponseDto> ExecuteAsync(RequestDto request, CancellationToken token)
        {
            return _service.ReadDocumentInfoAsync(request, token);
        }
    }
}
