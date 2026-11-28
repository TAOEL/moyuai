using System;

namespace Moyu.Cdr.Cloud.Modules
{
    public enum ModuleOperationKind
    {
        None = 0,
        Startup = 1,
        Update = 2
    }

    // AddonShell 的启动和更新入口共用。检查与占用在同一个 lock 内完成，
    // 避免“先检查空闲、再设置 busy”之间的窗口；占用时间只覆盖状态切换，
    // 不等待网络、文件安装或 UI 对话框，因此不会阻塞 UI 线程。
    public static class ModuleOperationCoordinator
    {
        private static readonly object Sync = new object();
        private static ModuleOperationKind _current;

        public static bool TryEnter(ModuleOperationKind operation)
        {
            if (operation == ModuleOperationKind.None)
            {
                throw new ArgumentOutOfRangeException(nameof(operation));
            }

            lock (Sync)
            {
                if (_current != ModuleOperationKind.None)
                {
                    return false;
                }
                _current = operation;
                return true;
            }
        }

        public static void Exit(ModuleOperationKind operation)
        {
            lock (Sync)
            {
                if (_current != operation)
                {
                    throw new InvalidOperationException(
                        "Module operation exit does not match current state: " + _current);
                }
                _current = ModuleOperationKind.None;
            }
        }

        public static ModuleOperationKind Current
        {
            get
            {
                lock (Sync)
                {
                    return _current;
                }
            }
        }

        internal static void ResetForTests()
        {
            lock (Sync)
            {
                _current = ModuleOperationKind.None;
            }
        }
    }
}
