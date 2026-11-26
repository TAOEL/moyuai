using System.Threading;
using System.Threading.Tasks;

namespace Moyu.Cdr.Core.Selection
{
    public interface ISelectionSnapshotService
    {
        Task<SelectionSnapshot> CaptureAsync(CancellationToken token);
    }
}
