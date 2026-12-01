using System;
using System.Threading.Tasks;
using System.Windows.Threading;
using Moyu.Cdr.Cloud;
using Moyu.Cdr.Cloud.Releases;

namespace Moyu.Cdr.Host.Updates
{
    // 后台发现的“可用更新”快照。只读数据，UI 直接消费。
    internal sealed class MoyuUpdateAvailability
    {
        public string CurrentVersion = string.Empty;
        public string LatestVersion = string.Empty;
        public string DownloadUrl = string.Empty;
        public bool Mandatory;
        public DateTime CheckedAt;
    }

    // T4-09/A+C：把“检查更新”从纯手动，升级为“启动静默查一次 + 之后定时轮询”。
    // 设计底线：
    // 1. 静默失败——网络不通、服务端没起、证书过期，都只记状态文件，绝不弹错误框打扰画图。
    // 2. 同一版本只提示一次——LastNotifiedVersion 落盘，避免每次轮询都弹窗。
    // 3. 只提示 + 打开下载页，绝不静默替换运行中的程序。
    internal sealed class MoyuUpdateWatcher
    {
        // 首次检查延迟：等 Dock 与 CorelDRAW 都稳定下来再发请求，避免启动瞬间抢网络和 IO。
        internal static readonly TimeSpan StartupDelay = TimeSpan.FromSeconds(20);

        // 轮询间隔：4 小时。一天最多 6 次，足够发现新版本，也不会把服务端压出噪音。
        internal static readonly TimeSpan PollInterval = TimeSpan.FromHours(4);

        private static readonly object SyncRoot = new object();
        private static MoyuUpdateWatcher? s_current;

        private readonly object _gate = new object();
        private Dispatcher? _dispatcher;
        private DispatcherTimer? _startupTimer;
        private DispatcherTimer? _intervalTimer;
        private bool _started;
        private bool _running;
        private MoyuUpdateAvailability? _latest;

        public static MoyuUpdateWatcher Current
        {
            get
            {
                lock (SyncRoot)
                {
                    if (s_current == null) s_current = new MoyuUpdateWatcher();
                    return s_current;
                }
            }
        }

        // 发现可用更新时触发；回调一定在创建 watcher 时传入的 UI 线程上执行。
        // 每次轮询都会触发，用来刷新面板红点。
        public event EventHandler<MoyuUpdateAvailability>? AvailabilityChanged;

        // 只有“这一版还没提示过”才会触发，用来弹一次右下角卡片，避免每 4 小时骚扰一次。
        public event EventHandler<MoyuUpdateAvailability>? NewVersionFound;

        public MoyuUpdateAvailability? Latest
        {
            get { lock (_gate) { return _latest; } }
        }

        public void EnsureStarted(Dispatcher dispatcher)
        {
            if (dispatcher == null) return;
            lock (_gate)
            {
                if (_started) return;
                _started = true;
                _dispatcher = dispatcher;
            }

            var startupTimer = new DispatcherTimer(DispatcherPriority.Background, dispatcher)
            {
                Interval = StartupDelay
            };
            startupTimer.Tick += (sender, args) =>
            {
                startupTimer.Stop();
                lock (_gate) { _startupTimer = null; }
                RunCheckInBackground();
            };
            _startupTimer = startupTimer;
            startupTimer.Start();

            var intervalTimer = new DispatcherTimer(DispatcherPriority.Background, dispatcher)
            {
                Interval = PollInterval
            };
            intervalTimer.Tick += (sender, args) => RunCheckInBackground();
            _intervalTimer = intervalTimer;
            intervalTimer.Start();
        }

        public void Stop()
        {
            lock (_gate)
            {
                if (_startupTimer != null) { _startupTimer.Stop(); _startupTimer = null; }
                if (_intervalTimer != null) { _intervalTimer.Stop(); _intervalTimer = null; }
                _started = false;
            }
        }

        // 手动“检查更新”按钮也可以走这里，复用同一份节流与提示去重逻辑。
        public void RequestCheck()
        {
            RunCheckInBackground();
        }

        private void RunCheckInBackground()
        {
            lock (_gate)
            {
                if (_running) return;
                _running = true;
            }

            Task.Run((Action)CheckOnce).ContinueWith(
                task =>
                {
                    lock (_gate) { _running = false; }
                },
                TaskScheduler.Default);
        }

        private void CheckOnce()
        {
            string installRoot;
            try
            {
                installRoot = MoyuUpdateContext.ResolveInstallRoot();
            }
            catch (Exception)
            {
                return;
            }

            var stateStore = new ReleaseUpdateStateStore(MoyuUpdateContext.ResolveStatePath(installRoot));

            try
            {
                var rootTrust = ReleaseRootTrust.LoadDefault();
                if (rootTrust.Roots == null || rootTrust.Roots.Count == 0)
                {
                    // 没有内置根公钥 = 校验不了，宁可什么都不提示，也不能显示“已是最新”。
                    return;
                }

                string baseUrl;
                var checker = MoyuUpdateContext.CreateChecker(installRoot, out baseUrl);
                var currentVersion = MoyuUpdateContext.ReadCurrentVersion();
                var result = checker.Check(TrustedClock.UtcNow, currentVersion, currentVersion);
                stateStore.RecordCheck(result);

                if (result.Status != ReleaseUpdateStatus.Available &&
                    result.Status != ReleaseUpdateStatus.Mandatory)
                {
                    return;
                }

                var availability = new MoyuUpdateAvailability
                {
                    CurrentVersion = result.CurrentVersion,
                    LatestVersion = result.LatestVersion,
                    DownloadUrl = MoyuUpdateContext.ResolveDownloadUrl(baseUrl, result.DownloadPath) ?? string.Empty,
                    Mandatory = result.Status == ReleaseUpdateStatus.Mandatory,
                    CheckedAt = result.CheckedAt
                };

                lock (_gate) { _latest = availability; }

                var lastNotified = stateStore.Load().LastNotifiedVersion;
                if (!ShouldNotify(currentVersion, result.LatestVersion, lastNotified))
                {
                    // 版本知道了，但这一版已经提示过：只刷新面板红点，不再打扰。
                    RaiseOnUiThread(AvailabilityChanged, availability);
                    return;
                }

                // 先落盘“已提示”，再弹窗；即使弹窗过程中进程被杀，下次也不会重复弹。
                stateStore.RecordNotifiedVersion(result.LatestVersion);
                RaiseOnUiThread(AvailabilityChanged, availability);
                RaiseOnUiThread(NewVersionFound, availability);
            }
            catch (Exception exception)
            {
                // 静默失败：只记录原因供排查，绝不弹框。
                try
                {
                    stateStore.RecordFailure(
                        TrustedClock.UtcNow,
                        "AUTO_CHECK_FAILED",
                        exception.GetType().Name + ": " + exception.Message);
                }
                catch (Exception)
                {
                }
            }
        }

        private void RaiseOnUiThread(EventHandler<MoyuUpdateAvailability> handler, MoyuUpdateAvailability availability)
        {
            if (handler == null) return;
            var dispatcher = _dispatcher;
            if (dispatcher == null) return;
            try
            {
                dispatcher.BeginInvoke(
                    new Action(() =>
                    {
                        try
                        {
                            handler(this, availability);
                        }
                        catch (Exception)
                        {
                            // UI 回调出错不能把后台检查线程带崩。
                        }
                    }));
            }
            catch (Exception)
            {
                // Dock 已关闭 / 线程已退出时，丢弃这次提示即可。
            }
        }

        // 纯逻辑抽出来便于单测：只有“确实更新 + 这一版还没提示过”才打扰用户。
        internal static bool ShouldNotify(string currentVersion, string latestVersion, string lastNotifiedVersion)
        {
            if (string.IsNullOrWhiteSpace(latestVersion)) return false;
            if (CompareVersions(latestVersion, currentVersion) <= 0) return false;
            if (string.Equals(latestVersion, lastNotifiedVersion, StringComparison.Ordinal)) return false;
            return true;
        }

        // 版本号按“数字段”比较：0.1.10 必须大于 0.1.9，不能按字符串比。
        internal static int CompareVersions(string left, string right)
        {
            var leftParts = SplitVersion(left);
            var rightParts = SplitVersion(right);
            var length = Math.Max(leftParts.Length, rightParts.Length);
            for (var index = 0; index < length; index++)
            {
                var leftValue = index < leftParts.Length ? leftParts[index] : 0;
                var rightValue = index < rightParts.Length ? rightParts[index] : 0;
                if (leftValue != rightValue) return leftValue < rightValue ? -1 : 1;
            }

            return 0;
        }

        private static int[] SplitVersion(string value)
        {
            if (string.IsNullOrWhiteSpace(value)) return new int[0];
            var parts = value.Trim().Split('.');
            var numbers = new int[parts.Length];
            for (var index = 0; index < parts.Length; index++)
            {
                int parsed;
                if (!int.TryParse(parts[index], out parsed)) return new int[0];
                numbers[index] = parsed;
            }

            return numbers;
        }
    }
}
