using System.Threading;
using System.Threading.Tasks;
using Moyu.Cdr.Bridge.Commands;
using Moyu.Cdr.Bridge.DTO;
using Moyu.Cdr.Shared;

namespace Moyu.Cdr.Core.Tools.Fonts
{
    public sealed class FontManagerReadAvailableFontsCommand : IBridgeCommand
    {
        private readonly FontManagerService _service;

        public FontManagerReadAvailableFontsCommand(FontManagerService service)
        {
            _service = service;
        }

        public string Action => Actions.FontManagerReadAvailableFonts;
        public bool RequiresReadyState => true;

        public Task<ResponseDto> ExecuteAsync(RequestDto dto, CancellationToken cancellationToken)
        {
            return _service.ReadAvailableFontsAsync(dto, cancellationToken);
        }
    }
}
