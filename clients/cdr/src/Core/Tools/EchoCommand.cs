using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;
using Moyu.Cdr.Bridge.Commands;
using Moyu.Cdr.Bridge.DTO;
using Moyu.Cdr.Shared;

namespace Moyu.Cdr.Core.Tools
{
    public sealed class EchoCommand : IBridgeCommand
    {
        public string Action => Actions.Echo;
        public bool RequiresReadyState => false;

        public Task<ResponseDto> ExecuteAsync(RequestDto request, CancellationToken token)
        {
            var payload = new JObject
            {
                ["echo"] = request.Payload,
                ["native"] = "Moyu.Cdr bridge online"
            };

            return Task.FromResult(ResponseDto.Ok(request.RequestId, payload));
        }
    }
}
