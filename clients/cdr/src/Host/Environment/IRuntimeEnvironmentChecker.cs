namespace Moyu.Cdr.Host.Environment
{
    public interface IRuntimeEnvironmentChecker
    {
        RuntimeCheckResult Check(object? corelApplication);
    }
}
