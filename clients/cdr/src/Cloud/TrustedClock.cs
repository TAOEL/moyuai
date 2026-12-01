using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Threading;
using Moyu.Cdr.Cloud.Logging;

namespace Moyu.Cdr.Cloud
{
    // 可信时钟：授权与签名校验里的“现在”不能直接用 DateTime.UtcNow。
    //
    // 为什么需要它：有些用户会用 RunAsDate 之类的时间包装工具启动 CorelDRAW
    // （例如为了让某个老插件认为系统时间是 2018 年）。这类工具通过 hook 系统时间
    // API 生效，于是进程内的 DateTime.UtcNow 也跟着回到过去，而授权票据、
    // 模块签名是按真实时间签发的，客户端就会把明明有效的票据判成
    // “尚未生效（not valid yet）”，界面表现为“登录成功但账号同步失败”。
    //
    // 解决办法（不降低任何安全强度）：
    // 1. 时间基准取服务端 HTTP 响应的 Date 头 —— 服务端进程不在被篡改的进程里，
    //    它返回的就是真实时间；本机授权服务和云端服务都带这个头。
    // 2. 校准后用 Stopwatch 的单调计数向前推进 —— 单调钟不受系统时间改动影响，
    //    也不会因为用户手动调时间而跳变。
    // 3. 把最后一次可信时刻落盘，作为“下限”兜底：还没连上服务端时也不会把
    //    “现在”算到落盘时刻之前，避免时间回拨把有效票据判成未生效。
    //
    // 服务端的 exp/nbf 校验本来就用服务端时间，这里只是让客户端拿同一把尺子量。
    public static class TrustedClock
    {
        private static readonly object Gate = new object();
        private static readonly long TickFrequency = Stopwatch.Frequency > 0 ? Stopwatch.Frequency : 1000L;

        // 已经同步过的可信基线（UTC）与当时的单调计数快照。
        private static DateTime _baselineUtc;
        private static long _baselineStamp;
        private static bool _serverSynchronized;
        private static string _source;

        // 落盘下限：最后一次可信时刻。只用于防止“现在”被算到过去。
        private static DateTime _floorUtc = DateTime.MinValue;

        // 避免每次同步都写日志：偏差变化不超过这个阈值就不再重复提示。
        private static double _lastLoggedDriftMinutes = double.NaN;

        static TrustedClock()
        {
            lock (Gate)
            {
                _floorUtc = LoadFloor();
                _baselineUtc = DateTime.UtcNow;
                _baselineStamp = Stopwatch.GetTimestamp();
            }
        }

        // 授权与签名校验统一用这个时间，不要再用 DateTime.UtcNow。
        public static DateTime UtcNow
        {
            get
            {
                DateTime baseline;
                long stamp;
                DateTime floor;
                lock (Gate)
                {
                    baseline = _baselineUtc;
                    stamp = _baselineStamp;
                    floor = _floorUtc;
                }

                var elapsedSeconds = (Stopwatch.GetTimestamp() - stamp) / (double)TickFrequency;
                if (elapsedSeconds < 0) elapsedSeconds = 0;
                var value = baseline.AddSeconds(elapsedSeconds);
                return value < floor ? floor : value;
            }
        }

        // 是否已经拿到过服务端时间。false 表示当前用的是本地时间（可能被篡改）或落盘下限。
        public static bool IsServerSynchronized
        {
            get
            {
                lock (Gate)
                {
                    return _serverSynchronized;
                }
            }
        }

        public static string Source
        {
            get
            {
                lock (Gate)
                {
                    return _source;
                }
            }
        }

        // 本地时钟与可信时钟的差；正值表示本地时间跑得快（或被改到未来）。
        public static TimeSpan LocalOffset
        {
            get { return DateTime.UtcNow - UtcNow; }
        }

        // 解析 HTTP 响应里的 Date 头；解析不了返回 false，不影响调用方。
        public static bool TrySynchronizeFromHttpDate(string httpDate, string source)
        {
            if (string.IsNullOrWhiteSpace(httpDate)) return false;
            DateTime parsed;
            if (!DateTime.TryParse(
                    httpDate,
                    CultureInfo.InvariantCulture,
                    DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal,
                    out parsed))
            {
                return false;
            }
            return Synchronize(parsed, source);
        }

        // 记录一个服务端权威时间。返回 false 表示这次给出的时间被拒绝（例如回拨）。
        public static bool Synchronize(DateTime serverUtc, string source)
        {
            if (serverUtc.Kind == DateTimeKind.Local)
            {
                serverUtc = serverUtc.ToUniversalTime();
            }
            else if (serverUtc.Kind != DateTimeKind.Utc)
            {
                serverUtc = DateTime.SpecifyKind(serverUtc, DateTimeKind.Utc);
            }

            var localNow = DateTime.UtcNow;
            var drift = localNow - serverUtc;
            var accepted = false;

            lock (Gate)
            {
                // 已经同步过就不再接受更早的时间：服务端时间不会真的回到过去，
                // 若真收到一个明显更早的时间，说明来源不可信，直接忽略，避免被诱导回拨。
                if (_serverSynchronized && serverUtc < _baselineUtc.AddMinutes(-5))
                {
                    return false;
                }

                _baselineUtc = serverUtc;
                _baselineStamp = Stopwatch.GetTimestamp();
                _serverSynchronized = true;
                _source = source;
                accepted = true;

                if (serverUtc > _floorUtc)
                {
                    _floorUtc = serverUtc;
                    SaveFloor(serverUtc);
                }
            }

            // 只在偏差发生变化时才打日志，避免每次请求刷屏。
            var driftMinutes = Math.Round(drift.TotalMinutes, 1);
            var shouldLog = double.IsNaN(_lastLoggedDriftMinutes) ||
                            Math.Abs(driftMinutes - _lastLoggedDriftMinutes) >= 1.0;
            if (accepted && shouldLog && Math.Abs(driftMinutes) >= 1.0)
            {
                _lastLoggedDriftMinutes = driftMinutes;
                CloudLog.Info(
                    "cloud.clock",
                    "Local clock differs from server time by " + driftMinutes.ToString("0.#", CultureInfo.InvariantCulture) +
                    " min; licensing uses the trusted time from " + source + ".");
            }

            return accepted;
        }

        private static string FloorPath
        {
            get
            {
                return Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "Moyu.Cdr",
                    "Cloud",
                    "trusted-clock.dat");
            }
        }

        private static DateTime LoadFloor()
        {
            try
            {
                var path = FloorPath;
                if (!File.Exists(path)) return DateTime.MinValue;
                DateTime parsed;
                if (!DateTime.TryParse(
                        File.ReadAllText(path).Trim(),
                        CultureInfo.InvariantCulture,
                        DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal,
                        out parsed))
                {
                    return DateTime.MinValue;
                }
                return DateTime.SpecifyKind(parsed, DateTimeKind.Utc);
            }
            catch (Exception)
            {
                // 读不到下限只是少一层兜底，不能因此让插件启动失败。
                return DateTime.MinValue;
            }
        }

        private static void SaveFloor(DateTime valueUtc)
        {
            try
            {
                var path = FloorPath;
                var directory = Path.GetDirectoryName(path);
                if (!string.IsNullOrEmpty(directory) && !Directory.Exists(directory))
                {
                    Directory.CreateDirectory(directory);
                }

                // 先写临时文件再替换，避免写到一半断电留下半截时间。
                var temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
                File.WriteAllText(temp, valueUtc.ToString("o", CultureInfo.InvariantCulture));
                if (File.Exists(path))
                {
                    File.Replace(temp, path, null);
                }
                else
                {
                    File.Move(temp, path);
                }
            }
            catch (Exception)
            {
                // 落盘失败不影响当前进程内的时间判断，下次同步会再试。
            }
        }
    }
}
