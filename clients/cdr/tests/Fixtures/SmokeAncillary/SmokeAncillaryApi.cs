namespace Moyu.Cdr.Smoke.Ancillary
{
    // 真实附属 DLL：由主 DLL 在隔离宿主里触发加载，不直接由测试代码加载。
    public static class SmokeAncillaryApi
    {
        public static string Value()
        {
            return "ancillary-ok";
        }
    }
}
