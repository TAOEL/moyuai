using System.Threading;
using System.Threading.Tasks;
using Moyu.Cdr.Bridge.Commands;
using Moyu.Cdr.Bridge.DTO;
using Moyu.Cdr.Shared;

namespace Moyu.Cdr.Core.Tools.Fonts
{
    public sealed class BatchReplaceFontCreateDocumentListCommand : IBridgeCommand
    {
        private readonly FontManagerService _service;

        public BatchReplaceFontCreateDocumentListCommand(FontManagerService service)
        {
            _service = service;
        }

        public string Action => Actions.BatchReplaceFontCreateDocumentList;
        public bool RequiresReadyState => true;

        public Task<ResponseDto> ExecuteAsync(RequestDto dto, CancellationToken cancellationToken)
        {
            return _service.CreateDocumentFontListAsync(dto, cancellationToken);
        }
    }
}
