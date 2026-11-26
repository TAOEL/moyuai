using System.Threading;
using System.Threading.Tasks;
using Moyu.Cdr.Bridge.Commands;
using Moyu.Cdr.Bridge.DTO;
using Moyu.Cdr.Shared;

namespace Moyu.Cdr.Core.Tools.ConvertText
{
    public sealed class ConvertTextCommand : IBridgeCommand
    {
        private readonly ConvertTextService _service;

        public ConvertTextCommand(ConvertTextService service)
        {
            _service = service;
        }

        public string Action => Actions.ConvertText;
        public bool RequiresReadyState => true;

        public Task<ResponseDto> ExecuteAsync(RequestDto request, CancellationToken token)
        {
            return _service.ExecuteAsync(request, token);
        }
    }
}
