using System.Threading;
using System.Threading.Tasks;
using Moyu.Cdr.Bridge.Commands;
using Moyu.Cdr.Bridge.DTO;
using Moyu.Cdr.Shared;

namespace Moyu.Cdr.Core.Tools.Cleanup
{
    public sealed class CleanupRedundantCommand : IBridgeCommand
    {
        private readonly CleanupRedundantService _service;

        public CleanupRedundantCommand(CleanupRedundantService service)
        {
            _service = service;
        }

        public string Action => Actions.CleanupRedundant;
        public bool RequiresReadyState => true;

        public Task<ResponseDto> ExecuteAsync(RequestDto request, CancellationToken token) => _service.ExecuteAsync(request, token);
    }
}
