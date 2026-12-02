using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;
using Moyu.Cdr.Bridge.Commands;
using Moyu.Cdr.Bridge.DTO;
using Moyu.Cdr.Infrastructure.Tasks;
using Moyu.Cdr.Shared;

namespace Moyu.Cdr.Core.Tools
{
    public sealed class CancelCurrentTaskCommand : IBridgeCommand
    {
        private readonly TaskCancellationHub _cancellationHub;

        public CancelCurrentTaskCommand(TaskCancellationHub cancellationHub)
        {
            _cancellationHub = cancellationHub;
        }

        public string Action => Actions.CancelCurrentTask;
        public bool RequiresReadyState => false;

        public Task<ResponseDto> ExecuteAsync(RequestDto request, CancellationToken token)
        {
            _cancellationHub.CancelCurrentTask();
            return Task.FromResult(ResponseDto.Ok(request.RequestId, new JObject
            {
                ["cancelled"] = true
            }));
        }
    }
}
