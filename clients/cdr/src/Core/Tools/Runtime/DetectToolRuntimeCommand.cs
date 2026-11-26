using System.Threading;
using System.Threading.Tasks;
using Moyu.Cdr.Bridge.Commands;
using Moyu.Cdr.Bridge.DTO;
using Moyu.Cdr.Shared;

namespace Moyu.Cdr.Core.Tools.Runtime
{
    public sealed class DetectToolRuntimeCommand : IBridgeCommand
    {
        private readonly DetectToolRuntimeService _service;

        public DetectToolRuntimeCommand(DetectToolRuntimeService service)
        {
            _service = service;
        }

        public string Action => Actions.DetectToolRuntime;

        public bool RequiresReadyState => true;

        public Task<ResponseDto> ExecuteAsync(RequestDto request, CancellationToken token)
        {
            return _service.ExecuteAsync(request, token);
        }
    }
}
