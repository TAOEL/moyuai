using System;
using System.IO;
using System.Text;
using System.Web.Script.Serialization;

namespace Moyu.Cdr.Cloud.Releases
{
    // T4-08 卡 1：更新状态必须原子落盘。写入中途断电不能留下半截 JSON，
    // 否则下次启动会把“已跳过版本”或“待安装器”读错。
    public sealed class ReleaseUpdateState
    {
        public string LastCheckedAt { get; set; }
        public string SkippedVersion { get; set; }
        public string PendingInstallerPath { get; set; }
        public long HighestSequence { get; set; }
        public string LastFailureCode { get; set; }
        public string LastFailureMessage { get; set; }
        // T4-09/A+C：后台轮询会把“已经提示过的版本”记下来，
        // 否则每 4 小时轮询一次就会重复弹窗骚扰用户。
        public string LastNotifiedVersion { get; set; }
    }

    public sealed class ReleaseUpdateStateStore
    {
        private static readonly JavaScriptSerializer Serializer = new JavaScriptSerializer();
        private readonly string _path;
        private readonly object _gate = new object();

        public ReleaseUpdateStateStore(string path)
        {
            if (string.IsNullOrWhiteSpace(path))
            {
                throw new ArgumentException("state path is required", "path");
            }
            _path = path;
        }

        public string Path
        {
            get { return _path; }
        }

        public ReleaseUpdateState Load()
        {
            lock (_gate)
            {
                if (!File.Exists(_path)) return new ReleaseUpdateState();
                try
                {
                    var json = File.ReadAllText(_path, Encoding.UTF8);
                    if (string.IsNullOrWhiteSpace(json)) return new ReleaseUpdateState();
                    var raw = Serializer.DeserializeObject(json);
                    var root = ReleaseJson.AsMap(raw, "RELEASE_UPDATE_STATE_INVALID", "update state");
                    return new ReleaseUpdateState
                    {
                        LastCheckedAt = OptionalText(root, "lastCheckedAt"),
                        SkippedVersion = OptionalText(root, "skippedVersion"),
                        PendingInstallerPath = OptionalText(root, "pendingInstallerPath"),
                        HighestSequence = OptionalLong(root, "highestSequence"),
                        LastFailureCode = OptionalText(root, "lastFailureCode"),
                        LastFailureMessage = OptionalText(root, "lastFailureMessage"),
                        LastNotifiedVersion = OptionalText(root, "lastNotifiedVersion")
                    };
                }
                catch (Exception)
                {
                    // 状态文件损坏时不能阻止更新检查；保留原文件供排查，
                    // 由下一次成功写入覆盖为完整新状态。
                    return new ReleaseUpdateState();
                }
            }
        }

        public void RecordNotifiedVersion(string version)
        {
            if (string.IsNullOrWhiteSpace(version)) return;
            lock (_gate)
            {
                var state = LoadUnsafe();
                state.LastNotifiedVersion = version;
                SaveUnsafe(state);
            }
        }

        public void RecordCheck(ReleaseUpdateCheck check)
        {
            if (check == null) throw new ArgumentNullException("check");
            lock (_gate)
            {
                var state = LoadUnsafe();
                state.LastCheckedAt = ToUtcSecond(check.CheckedAt);
                if (check.ReleaseSequence > 0 && check.ReleaseSequence > state.HighestSequence)
                {
                    state.HighestSequence = check.ReleaseSequence;
                }
                state.LastFailureCode = null;
                state.LastFailureMessage = null;
                SaveUnsafe(state);
            }
        }

        public void RecordFailure(DateTime now, string code, string message)
        {
            lock (_gate)
            {
                var state = LoadUnsafe();
                state.LastCheckedAt = ToUtcSecond(now);
                state.LastFailureCode = code;
                state.LastFailureMessage = message;
                SaveUnsafe(state);
            }
        }

        public void RecordSkippedVersion(string version)
        {
            lock (_gate)
            {
                var state = LoadUnsafe();
                state.SkippedVersion = version;
                SaveUnsafe(state);
            }
        }

        public void RecordPendingInstaller(string path)
        {
            lock (_gate)
            {
                var state = LoadUnsafe();
                state.PendingInstallerPath = path;
                SaveUnsafe(state);
            }
        }

        public void ClearPendingInstaller()
        {
            lock (_gate)
            {
                var state = LoadUnsafe();
                state.PendingInstallerPath = null;
                SaveUnsafe(state);
            }
        }

        public bool IsSkipped(string version)
        {
            if (string.IsNullOrWhiteSpace(version)) return false;
            return string.Equals(Load().SkippedVersion, version, StringComparison.Ordinal);
        }

        private ReleaseUpdateState LoadUnsafe()
        {
            if (!File.Exists(_path)) return new ReleaseUpdateState();
            try
            {
                var json = File.ReadAllText(_path, Encoding.UTF8);
                if (string.IsNullOrWhiteSpace(json)) return new ReleaseUpdateState();
                var raw = Serializer.DeserializeObject(json);
                var root = ReleaseJson.AsMap(raw, "RELEASE_UPDATE_STATE_INVALID", "update state");
                return new ReleaseUpdateState
                {
                    LastCheckedAt = OptionalText(root, "lastCheckedAt"),
                    SkippedVersion = OptionalText(root, "skippedVersion"),
                    PendingInstallerPath = OptionalText(root, "pendingInstallerPath"),
                    HighestSequence = OptionalLong(root, "highestSequence"),
                    LastFailureCode = OptionalText(root, "lastFailureCode"),
                    LastFailureMessage = OptionalText(root, "lastFailureMessage"),
                    LastNotifiedVersion = OptionalText(root, "lastNotifiedVersion")
                };
            }
            catch (Exception)
            {
                return new ReleaseUpdateState();
            }
        }

        private void SaveUnsafe(ReleaseUpdateState state)
        {
            var directory = System.IO.Path.GetDirectoryName(_path);
            if (!string.IsNullOrEmpty(directory))
            {
                Directory.CreateDirectory(directory);
            }
            var json = Serializer.Serialize(new
            {
                schema = "moyu.release.update-state.v1",
                lastCheckedAt = state.LastCheckedAt,
                skippedVersion = state.SkippedVersion,
                pendingInstallerPath = state.PendingInstallerPath,
                highestSequence = state.HighestSequence,
                lastFailureCode = state.LastFailureCode,
                lastFailureMessage = state.LastFailureMessage,
                lastNotifiedVersion = state.LastNotifiedVersion
            });
            var temp = _path + ".tmp-" + Guid.NewGuid().ToString("N");
            try
            {
                File.WriteAllText(temp, json, new UTF8Encoding(false));
                if (File.Exists(_path))
                {
                    // File.Replace 在同一目录内是原子的；目标不存在时才 Move。
                    File.Replace(temp, _path, null);
                }
                else
                {
                    File.Move(temp, _path);
                }
            }
            finally
            {
                if (File.Exists(temp))
                {
                    try
                    {
                        File.Delete(temp);
                    }
                    catch (IOException)
                    {
                    }
                }
            }
        }

        private static string OptionalText(System.Collections.Generic.IDictionary<string, object> map, string key)
        {
            if (!map.ContainsKey(key) || map[key] == null) return null;
            var value = map[key] as string;
            if (value == null) return null;
            return value.Length == 0 ? null : value;
        }

        private static long OptionalLong(System.Collections.Generic.IDictionary<string, object> map, string key)
        {
            if (!map.ContainsKey(key) || map[key] == null) return 0;
            var value = map[key];
            if (value is int) return (int)value;
            if (value is long) return (long)value;
            return 0;
        }

        private static string ToUtcSecond(DateTime value)
        {
            return value.ToUniversalTime().ToString(
                "yyyy-MM-dd'T'HH:mm:ss'Z'",
                System.Globalization.CultureInfo.InvariantCulture);
        }
    }
}
