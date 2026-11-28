using System;

namespace Moyu.Cdr.Cloud.Modules
{
    // 进程级启动失败闩锁：失败后当前 CorelDRAW 进程不再允许重新 Prepare/加载，
    // 必须重启进程才能让 ModuleBootstrapper 读取 attempt 并回退旧版。
    public static class ModuleStartupGate
    {
        private static readonly object Sync = new object();
        private static string _reason;

        public static void MarkFailed(string reason)
        {
            lock (Sync)
            {
                if (string.IsNullOrWhiteSpace(_reason))
                {
                    _reason = string.IsNullOrWhiteSpace(reason) ? "startup failed" : reason;
                }
            }
        }

        public static bool IsLocked
        {
            get
            {
                lock (Sync)
                {
                    return !string.IsNullOrWhiteSpace(_reason);
                }
            }
        }

        public static string Reason
        {
            get
            {
                lock (Sync)
                {
                    return _reason;
                }
            }
        }

        internal static void ResetForTests()
        {
            lock (Sync) _reason = null;
        }
    }
}
