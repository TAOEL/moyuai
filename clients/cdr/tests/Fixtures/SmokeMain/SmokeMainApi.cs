using System.Reflection;

namespace Moyu.Cdr.Smoke.Main
{
    // 主 DLL 自己触发附属 DLL：
    // RunNormal 直接引用附属类型，依赖 CLR 正常查找；
    // RunByLoad 不直接引用该类型，只按程序集名加载，依赖 AssemblyResolve 回调。
    public static class SmokeMainApi
    {
        public static string RunNormal()
        {
            return Moyu.Cdr.Smoke.Ancillary.SmokeAncillaryApi.Value()
                + "|" + typeof(Moyu.Cdr.Smoke.Ancillary.SmokeAncillaryApi).Assembly.Location;
        }

        public static string RunByLoad()
        {
            var assembly = Assembly.Load("Moyu.Cdr.Smoke.Ancillary");
            var type = assembly.GetType("Moyu.Cdr.Smoke.Ancillary.SmokeAncillaryApi", throwOnError: true);
            var method = type.GetMethod("Value", BindingFlags.Public | BindingFlags.Static);
            var value = (string)method.Invoke(null, new object[0]);
            return value + "|" + assembly.Location;
        }
    }
}
