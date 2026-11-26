using System.Threading;
using System.Threading.Tasks;
using Moyu.Cdr.Bridge.Commands;
using Moyu.Cdr.Bridge.DTO;
using Moyu.Cdr.Shared;

namespace Moyu.Cdr.Core.Tools.Fonts
{
    public sealed class FontManagerReadSelectionTextCommand : IBridgeCommand
    {
        private readonly FontManagerService _service;

        public FontManagerReadSelectionTextCommand(FontManagerService service)
        {
            _service = service;
        }

        public string Action => Actions.FontManagerReadSelectionText;
        public bool RequiresReadyState => true;

        public Task<ResponseDto> ExecuteAsync(RequestDto dto, CancellationToken cancellationToken)
        {
            return _service.ReadSelectionTextAsync(dto, cancellationToken);
        }
    }
}
