using System.Threading;
using System.Threading.Tasks;
using Moyu.Cdr.Bridge.Commands;
using Moyu.Cdr.Bridge.DTO;
using Moyu.Cdr.Shared;

namespace Moyu.Cdr.Core.Tools.SmartTranslate
{
    public sealed class SmartTranslateRunCommand : IBridgeCommand
    {
        private readonly SmartTranslateService _service;

        public SmartTranslateRunCommand(SmartTranslateService service)
        {
            _service = service;
        }

        public string Action => Actions.SmartTranslateRun;
        public bool RequiresReadyState => false;

        public Task<ResponseDto> ExecuteAsync(RequestDto dto, CancellationToken cancellationToken)
        {
            return _service.RunAsync(dto, cancellationToken);
        }
    }
}
