using System.Threading;
using System.Threading.Tasks;
using Moyu.Cdr.Bridge.Commands;
using Moyu.Cdr.Bridge.DTO;
using Moyu.Cdr.Shared;

namespace Moyu.Cdr.Core.Tools.ConvertText
{
    public sealed class DetectConvertTextCommand : IBridgeCommand
    {
        private readonly DetectConvertTextService _service;

        public DetectConvertTextCommand(DetectConvertTextService service)
        {
            _service = service;
        }

        public string Action => Actions.DetectConvertText;

        public bool RequiresReadyState => true;

        public Task<ResponseDto> ExecuteAsync(RequestDto request, CancellationToken token)
        {
            return _service.ExecuteAsync(request, token);
        }
    }
}
