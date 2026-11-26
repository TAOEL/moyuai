using System.Threading;
using System.Threading.Tasks;
using Moyu.Cdr.Bridge.Commands;
using Moyu.Cdr.Bridge.DTO;
using Moyu.Cdr.Shared;

namespace Moyu.Cdr.Core.Tools.Fonts
{
    public sealed class FontManagerReadDocumentFontsCommand : IBridgeCommand
    {
        private readonly FontManagerService _service;

        public FontManagerReadDocumentFontsCommand(FontManagerService service)
        {
            _service = service;
        }

        public string Action => Actions.FontManagerReadDocumentFonts;
        public bool RequiresReadyState => true;

        public Task<ResponseDto> ExecuteAsync(RequestDto dto, CancellationToken cancellationToken)
        {
            return _service.ReadDocumentFontsAsync(dto, cancellationToken);
        }
    }
}
