using System.Threading;
using System.Threading.Tasks;
using Moyu.Cdr.Bridge.Commands;
using Moyu.Cdr.Bridge.DTO;
using Moyu.Cdr.Shared;

namespace Moyu.Cdr.Core.Tools.SmartTranslate
{
    public sealed class SmartTranslateApplyTextCommand : IBridgeCommand
    {
        private readonly SmartTranslateService _service;

        public SmartTranslateApplyTextCommand(SmartTranslateService service)
        {
            _service = service;
        }

        public string Action => Actions.SmartTranslateApplyText;
        public bool RequiresReadyState => true;

        public Task<ResponseDto> ExecuteAsync(RequestDto dto, CancellationToken cancellationToken)
        {
            return _service.ApplyTextAsync(dto, cancellationToken);
        }
    }
}
