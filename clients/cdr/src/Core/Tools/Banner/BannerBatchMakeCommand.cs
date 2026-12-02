using System.Threading;
using System.Threading.Tasks;
using Moyu.Cdr.Bridge.Commands;
using Moyu.Cdr.Bridge.DTO;
using Moyu.Cdr.Shared;

namespace Moyu.Cdr.Core.Tools.Banner
{
    public sealed class BannerBatchMakeCommand : IBridgeCommand
    {
        private readonly BannerBatchMakeService _service;

        public BannerBatchMakeCommand(BannerBatchMakeService service)
        {
            _service = service;
        }

        public string Action => Actions.BannerBatchMake;
        public bool RequiresReadyState => true;

        public Task<ResponseDto> ExecuteAsync(RequestDto request, CancellationToken token)
        {
            return _service.ExecuteAsync(request, token);
        }
    }
}
