using Moyu.Cdr.Core.Host;
using Moyu.Cdr.Infrastructure.COM;
using Moyu.Cdr.Infrastructure.Config;
using Moyu.Cdr.Infrastructure.Logging;

namespace Moyu.Cdr.Host.Environment
{
    public interface ICorelDocumentAdapterFactory
    {
        ICorelDocumentAdapter Create(object? corelApplication, IComDispatcher comDispatcher, PluginConfig config, ILogger logger);
    }
}
