namespace Moyu.Cdr.Cloud.Releases
{
    // 发布渠道常量的唯一来源：Shell 右键菜单与 Dock 面板两个“检查更新”入口
    // 都从这里取值，避免一处写 trial、另一处写 stable，导致同一台机器查到不同结果。
    public static class ReleaseChannels
    {
        public const string Stable = "stable";
        public const string Beta = "beta";
        public const string Trial = "trial";
    }
}
