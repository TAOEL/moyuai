using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;
using Moyu.Cdr.Bridge.Commands;
using Moyu.Cdr.Bridge.DTO;
using Moyu.Cdr.Infrastructure.State;
using Moyu.Cdr.Shared;

namespace Moyu.Cdr.Core.Tools
{
    public sealed class GetStateCommand : IBridgeCommand
    {
        private readonly PluginStateMachine _stateMachine;

        public GetStateCommand(PluginStateMachine stateMachine)
        {
            _stateMachine = stateMachine;
        }

        public string Action => Actions.GetState;
        public bool RequiresReadyState => false;

        public Task<ResponseDto> ExecuteAsync(RequestDto request, CancellationToken token)
        {
            return Task.FromResult(ResponseDto.Ok(request.RequestId, new JObject
            {
                ["state"] = _stateMachine.Current.ToString()
            }));
        }
    }
}
