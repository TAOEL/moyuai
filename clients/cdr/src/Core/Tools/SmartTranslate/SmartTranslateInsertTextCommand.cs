using System.Threading;
using System.Threading.Tasks;
using Moyu.Cdr.Bridge.Commands;
using Moyu.Cdr.Bridge.DTO;
using Moyu.Cdr.Shared;

namespace Moyu.Cdr.Core.Tools.SmartTranslate
{
    public sealed class SmartTranslateInsertTextCommand : IBridgeCommand
    {
        private readonly SmartTranslateService _service;

        public SmartTranslateInsertTextCommand(SmartTranslateService service)
        {
            _service = service;
        }

        public string Action => Actions.SmartTranslateInsertText;
        public bool RequiresReadyState => true;

        public Task<ResponseDto> ExecuteAsync(RequestDto dto, CancellationToken cancellationToken)
        {
            return _service.InsertTextAsync(dto, cancellationToken);
        }
    }
}
