using System;
using System.IO;
using System.Reflection;

#nullable enable

namespace Moyu.Cdr.Cloud.Modules
{
    // T4-06：AddonEntry 与 HostHarness 必须走同一段“先核对、再 LoadFrom”的代码，
    // 避免测试工具和生产入口各写一套门禁，出现测试通过但宿主仍可绕过的偏差。
    public static class InstalledModuleLoader
    {
        private static readonly object ResolverLock = new object();
        private static ResolveEventHandler? s_resolver;
        private static string? s_resolverInstallDirectory;
        private static string? s_resolverKey;

        public static Assembly LoadFromCache(
            string installDirectory,
            string relativeAssemblyPath,
            string cachePath,
            bool installed,
            DateTime now)
        {
            var verifiedPath = ModuleLoadGate.VerifyInstalledAssemblyFromCache(
                installDirectory,
                relativeAssemblyPath,
                cachePath,
                installed,
                now);
            return Assembly.LoadFrom(verifiedPath);
        }

        // 已经由调用方完成根签名的 trust 对象；AddonEntry 用缓存入口，
        // 隔离测试宿主用临时 trust，但两者进入的是同一个门禁和加载实现。
        public static Assembly LoadFromTrust(
            string installDirectory,
            string relativeAssemblyPath,
            ModuleTrustStore trust,
            DateTime now)
        {
            var verifiedPath = ModuleLoadGate.VerifyInstalledAssemblyWithTrust(
                installDirectory,
                relativeAssemblyPath,
                trust,
                now);
            return Assembly.LoadFrom(verifiedPath);
        }

        // 注册依赖解析器；每次解析候选 DLL 都重新过 package.zip 门禁。
        // 同一目录/缓存只注册一次，避免重复点击导致 AppDomain 处理器泄漏。
        public static void EnsureAssemblyResolver(string installDirectory, string cachePath)
        {
            EnsureResolverCore(
                installDirectory,
                "cache:" + cachePath,
                relative => LoadFromCache(installDirectory, relative, cachePath, true, TrustedClock.UtcNow));
        }

        // 隔离测试宿主使用固定 trust 注册同一个解析器；生产 AddonEntry 不会调用此入口。
        public static void EnsureAssemblyResolverWithTrust(string installDirectory, ModuleTrustStore trust)
        {
            EnsureResolverCore(
                installDirectory,
                "trust:" + installDirectory,
                relative => LoadFromTrust(installDirectory, relative, trust, TrustedClock.UtcNow));
        }

        private static void EnsureResolverCore(
            string installDirectory,
            string resolverKey,
            Func<string, Assembly> load)
        {
            lock (ResolverLock)
            {
                if (s_resolver != null &&
                    string.Equals(s_resolverInstallDirectory, installDirectory, StringComparison.OrdinalIgnoreCase) &&
                    string.Equals(s_resolverKey, resolverKey, StringComparison.Ordinal))
                {
                    return;
                }
                if (s_resolver != null)
                {
                    AppDomain.CurrentDomain.AssemblyResolve -= s_resolver;
                }
                s_resolverInstallDirectory = installDirectory;
                s_resolverKey = resolverKey;
                s_resolver = (resolveSender, resolveArgs) =>
                {
                    var requested = new AssemblyName(resolveArgs.Name);
                    var relative = requested.Name + ".dll";
                    var candidate = Path.Combine(installDirectory, relative);
                    if (!File.Exists(candidate))
                    {
                        return null;
                    }
                    try
                    {
                        return load(relative);
                    }
                    catch (ModuleTrustException)
                    {
                        // 未列入签名包或内容不匹配时不放行，让 CLR 的正常解析失败。
                        return null;
                    }
                };
                AppDomain.CurrentDomain.AssemblyResolve += s_resolver;
            }
        }
    }
}
