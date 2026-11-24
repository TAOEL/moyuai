using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;
using DesignStudio.Cdr2024.Cloud;
using DesignStudio.Cdr2024.Host;
using DesignStudio.Cdr2024.Logging;

namespace DesignStudio.Cdr2024.Bridge
{
    internal sealed class BridgeRouter : IDisposable
    {
        private readonly CdrHostAdapter _host;
        private readonly CapabilityTable _capabilities;
        private readonly Action<string> _postMessage;
        private readonly string _hostSessionId;
        private readonly ICloudAccessGate _cloud;
        // 只有 UI 处于自测模式（selftest.flag 存在）时才为 true；
        // 用来放行 host.dev* 这类“自动化专用”命令，正常面板永远拿不到。
        private readonly bool _devMode;
        private readonly object _subscriptionLock = new object();
        private long _eventSequence;
        private string _activeSubscriptionId;
        private bool _disposed;

        internal BridgeRouter(CdrHostAdapter host, string hostSessionId, Action<string> postMessage)
            : this(host, hostSessionId, postMessage, CapabilityTable.Cdr2024(), null)
        {
        }

        internal BridgeRouter(
            CdrHostAdapter host,
            string hostSessionId,
            Action<string> postMessage,
            CapabilityTable capabilities)
            : this(host, hostSessionId, postMessage, capabilities, null)
        {
        }

        internal BridgeRouter(
            CdrHostAdapter host,
            string hostSessionId,
            Action<string> postMessage,
            CapabilityTable capabilities,
            ICloudAccessGate cloud,
            bool devMode = false)
        {
            _host = host;
            _hostSessionId = hostSessionId;
            _postMessage = postMessage;
            _capabilities = capabilities;
            _cloud = cloud;
            _devMode = devMode;
            _host.HostEvent += OnHostEvent;
            if (_capabilities.HasOverride)
            {
                PocLog.Info(
                    "bridge.capabilities",
                    "Diagnostic capability override active; enabled=" +
                    string.Join(",", _capabilities.Commands()));
            }
        }

        internal string HandleMessage(string json)
        {
            string requestId = null;
            try
            {
                if (string.IsNullOrWhiteSpace(json) || json.Length > 1024 * 1024)
                {
                    throw new HostException("INVALID_MESSAGE", "Bridge 消息为空或超过 1 MB。");
                }

                var request = BridgeJson.CreateSerializer().Deserialize<BridgeRequest>(json);
                if (request == null)
                {
                    throw new HostException("INVALID_MESSAGE", "Bridge 消息格式无效。");
                }
                requestId = request.RequestId;
                ValidateEnvelope(request);
                RequireCapability(request.Command);
                ApplyEntitlementGate(request);

                object data;
                switch (request.Command)
                {
                    case "bridge.hello":
                        data = Hello();
                        break;
                    case "host.ping":
                        data = new { timestamp = DateTimeOffset.Now.ToString("o") };
                        break;
                    case "cloud.status":
                        data = CloudStatus();
                        break;
                    case "cloud.login":
                        data = CloudLogin(
                            BridgeJson.RequiredString(request, "email", 320),
                            BridgeJson.RequiredString(request, "password", 256));
                        break;
                    case "cloud.activate":
                        data = CloudActivate(BridgeJson.RequiredString(request, "activationCode", 256));
                        break;
                    case "cloud.logout":
                        data = CloudLogout();
                        break;
                    case "cloud.releases":
                        data = CloudReleases(BridgeJson.OptionalString(request, "hostVersion"));
                        break;
                    case "cloud.announcements":
                        data = CloudAnnouncements();
                        break;
                    case "cloud.feedbackSubmit":
                        data = CloudFeedbackSubmit(
                            BridgeJson.RequiredString(request, "category", 32),
                            BridgeJson.RequiredString(request, "message", 2000));
                        break;
                    case "host.getSnapshot":
                        data = _host.GetSnapshot();
                        break;
                    case "host.createRectangle":
                        data = _host.CreateRectangle(
                            BridgeJson.RequiredNumber(request, "x"),
                            BridgeJson.RequiredNumber(request, "y"),
                            BridgeJson.RequiredNumber(request, "width"),
                            BridgeJson.RequiredNumber(request, "height"));
                        break;
                    case "host.devCreateDocument":
                    {
                        if (!_devMode)
                        {
                            throw new HostException("COMMAND_NOT_ALLOWED", "该命令仅在自测模式下可用。");
                        }
                        data = _host.DevCreateDocument();
                        break;
                    }
                    case "host.devCreateText":
                    {
                        if (!_devMode)
                        {
                            throw new HostException("COMMAND_NOT_ALLOWED", "该命令仅在自测模式下可用。");
                        }
                        data = _host.DevCreateText(BridgeJson.OptionalString(request, "text") ?? "SELFTEST");
                        break;
                    }
                    case "host.devWriteSelftestResult":
                    {
                        if (!_devMode)
                        {
                            throw new HostException("COMMAND_NOT_ALLOWED", "该命令仅在自测模式下可用。");
                        }
                        data = _host.DevWriteSelftestResult(
                            BridgeJson.RequiredString(request, "json", 64 * 1024));
                        break;
                    }
                    case "host.modifySelection":
                        data = _host.ModifyFirstSelectedShape(
                            BridgeJson.OptionalNumber(request, "width"),
                            BridgeJson.OptionalNumber(request, "height"),
                            BridgeJson.OptionalNumber(request, "deltaX"),
                            BridgeJson.OptionalNumber(request, "deltaY"));
                        break;
                    case "font.list":
                        data = TextJson.FontListResult(
                            _host.ListFonts(
                                BridgeJson.OptionalString(request, "query"),
                                BridgeJson.OptionalInt(request, "limit", 200),
                                BridgeJson.OptionalBool(request, "includeStyles", true)));
                        break;
                    case "text.list":
                        data = TextJson.ListResult(
                            _host.ListTexts(
                                IsPageScope(request),
                                BridgeJson.OptionalBool(request, "includeGeometry", true),
                                BridgeJson.OptionalBool(request, "includeTextPreview", true),
                                BridgeJson.OptionalInt(request, "maxItems", 200)));
                        break;
                    case "text.replaceFont":
                        data = TextJson.MutationResult(
                            _host.ReplaceFont(
                                IsPageScope(request),
                                BridgeJson.OptionalString(request, "sourceFont"),
                                BridgeJson.RequiredString(request, "targetFont", 128),
                                BridgeJson.OptionalString(request, "targetStyle"),
                                BridgeJson.OptionalBool(request, "includeArtistic", true),
                                BridgeJson.OptionalBool(request, "includeParagraph", true),
                                BridgeJson.OptionalBool(request, "expandGroups", true),
                                BridgeJson.OptionalInt(request, "maxItems", 200)));
                        break;
                    case "text.fitSize":
                    {
                        var containerShapeId = BridgeJson.OptionalInt(request, "containerShapeId");
                        var fitWidth = BridgeJson.OptionalNumber(request, "width");
                        var fitHeight = BridgeJson.OptionalNumber(request, "height");
                        var padding = ReadPadding(request);
                        var fitUnit = BridgeJson.OptionalString(request, "unit");
                        data = TextJson.MutationResult(
                            _host.FitTextSize(
                                IsPageScope(request),
                                containerShapeId,
                                fitWidth,
                                fitHeight,
                                padding,
                                fitUnit,
                                BridgeJson.OptionalNumber(request, "minFontSize") ?? 4.0,
                                BridgeJson.OptionalNumber(request, "maxFontSize") ?? 200.0,
                                BridgeJson.OptionalBool(request, "includeArtistic", true),
                                BridgeJson.OptionalBool(request, "includeParagraph", true),
                                BridgeJson.OptionalBool(request, "expandGroups", true),
                                BridgeJson.OptionalInt(request, "maxItems", 100)));
                        break;
                    }
                    case "text.setFillColor":
                        data = TextJson.MutationResult(
                            _host.SetTextFill(
                                IsPageScope(request),
                                BridgeJson.RequiredColor(request, "color"),
                                BridgeJson.OptionalBool(request, "includeArtistic", true),
                                BridgeJson.OptionalBool(request, "includeParagraph", true),
                                BridgeJson.OptionalBool(request, "expandGroups", true),
                                BridgeJson.OptionalInt(request, "maxItems", 200)));
                        break;
                    case "events.subscribe":
                        var subscriptionId = _host.Subscribe();
                        lock (_subscriptionLock)
                        {
                            _activeSubscriptionId = subscriptionId;
                        }
                        data = new { subscriptionId = subscriptionId };
                        break;
                    case "events.unsubscribe":
                        _host.Unsubscribe();
                        lock (_subscriptionLock)
                        {
                            _activeSubscriptionId = null;
                        }
                        data = new { unsubscribed = true };
                        break;
                    default:
                        throw new HostException("COMMAND_NOT_ALLOWED", "命令不在白名单中：" + request.Command);
                }

                return Success(request.RequestId, data);
            }
            catch (HostException exception)
            {
                PocLog.Error("bridge.request", exception.Code + ": " + exception.Message, exception);
                return Failure(requestId, exception.Code, exception.Message);
            }
            catch (CloudApiException exception)
            {
                PocLog.Error("bridge.cloud", exception.Code + ": " + exception.Message, exception);
                return Failure(requestId, exception.Code, exception.Message, exception.Reasons);
            }
            catch (Exception exception)
            {
                PocLog.Error("bridge.request", "Unhandled bridge error.", exception);
                return Failure(requestId, "INVALID_MESSAGE", "Bridge 请求无法处理：" + exception.Message);
            }
        }

        internal Task<string> HandleMessageAsync(string json)
        {
            return Task.Run(() => HandleMessage(json));
        }

        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }
            _host.HostEvent -= OnHostEvent;
            try
            {
                _host.Unsubscribe();
            }
            catch (Exception exception)
            {
                PocLog.Error("bridge.dispose", "Host unsubscribe during dispose failed.", exception);
            }
            lock (_subscriptionLock)
            {
                _activeSubscriptionId = null;
            }
            _disposed = true;
        }

        private void ValidateEnvelope(BridgeRequest request)
        {
            if (string.IsNullOrWhiteSpace(request.RequestId) || request.RequestId.Length > 80)
            {
                throw new HostException("INVALID_MESSAGE", "requestId 缺失或过长。");
            }
            if (!string.Equals(request.ProtocolVersion, "1", StringComparison.Ordinal))
            {
                throw new HostException("PROTOCOL_MISMATCH", "仅支持 Bridge protocolVersion=1。");
            }
            if (string.IsNullOrWhiteSpace(request.Command))
            {
                throw new HostException("INVALID_MESSAGE", "command 不能为空。");
            }
            if (!string.Equals(request.Command, "bridge.hello", StringComparison.Ordinal) &&
                !string.Equals(request.HostSessionId, _hostSessionId, StringComparison.Ordinal))
            {
                throw new HostException("SESSION_MISMATCH", "hostSessionId 与当前 Docker 会话不一致。");
            }
        }

        // C3-B dual gating: a business command runs only when the online
        // license grants every policy-required entitlement AND the host
        // capability is enabled. Auth/bootstrap commands stay exempt.
        private void ApplyEntitlementGate(BridgeRequest request)
        {
            var command = request.Command;
            if (string.Equals(command, "bridge.hello", StringComparison.Ordinal) ||
                string.Equals(command, "host.ping", StringComparison.Ordinal) ||
                string.Equals(command, "cloud.status", StringComparison.Ordinal) ||
                string.Equals(command, "cloud.login", StringComparison.Ordinal) ||
                string.Equals(command, "cloud.activate", StringComparison.Ordinal) ||
                string.Equals(command, "cloud.logout", StringComparison.Ordinal))
            {
                return;
            }
            // Unknown commands fall through to the whitelist default branch
            // (COMMAND_NOT_ALLOWED); the policy only gates known commands.
            if (!EntitlementPolicy.IsKnownCommand(command))
            {
                return;
            }
            if (_cloud == null)
            {
                throw new HostException(
                    "ONLINE_REQUIRED",
                    "云授权未配置；离线使用已禁用。");
            }
            CloudLicenseStatus status;
            try
            {
                status = _cloud.EnsureOnlineAccess(null);
            }
            catch (CloudApiException exception)
            {
                throw new HostException(
                    string.Equals(exception.Code, "ENTITLEMENT_REQUIRED", StringComparison.Ordinal)
                        ? "ENTITLEMENT_REQUIRED"
                        : "ONLINE_REQUIRED",
                    "在线授权校验失败（" + exception.Code + "）；离线使用已禁用。");
            }
            var missing = EntitlementPolicy.MissingEntitlements(status.Entitlements, command);
            if (missing.Count > 0)
            {
                throw new HostException(
                    "ENTITLEMENT_REQUIRED",
                    "缺少权益：" + string.Join("、", missing));
            }
            if (EntitlementPolicy.IsObjectLimited(command))
            {
                ClampObjectLimit(request, EntitlementPolicy.EffectiveObjectLimit(status.Entitlements));
            }
        }

        // Effective batch cap = min(max.objects entitlement, host hard cap).
        // A missing/non-positive entitlement denies batch commands outright.
        private static void ClampObjectLimit(BridgeRequest request, int limit)
        {
            if (limit <= 0)
            {
                throw new HostException(
                    "ENTITLEMENT_REQUIRED",
                    "缺少有效批量权益：" + EntitlementPolicy.MaxObjectsEntitlement);
            }
            // host.modifySelection always touches a single object; no batch
            // parameter exists to clamp.
            if (string.Equals(request.Command, "host.modifySelection", StringComparison.Ordinal))
            {
                return;
            }
            var requested = BridgeJson.OptionalInt(request, "maxItems") ?? DefaultMaxItems(request.Command);
            if (request.Payload == null)
            {
                request.Payload = new Dictionary<string, object>();
            }
            request.Payload["maxItems"] = Math.Min(requested, limit);
        }

        private static int DefaultMaxItems(string command)
        {
            return string.Equals(command, "text.fitSize", StringComparison.Ordinal) ? 100 : 200;
        }

        private object CloudStatus()
        {
            if (_cloud == null)
            {
                throw new HostException("CLOUD_NOT_CONFIGURED", "云授权客户端未配置。");
            }
            if (_cloud.State != null && _cloud.State.HasLicense)
            {
                try
                {
                    _cloud.EnsureOnlineAccess(null);
                }
                catch (CloudApiException exception)
                {
                    PocLog.Info("bridge.cloud", "Status refresh failed: " + exception.Code);
                }
            }
            return CloudStatusPayload(_cloud.GetStatus());
        }

        private object CloudLogin(string email, string password)
        {
            if (_cloud == null)
            {
                throw new HostException("CLOUD_NOT_CONFIGURED", "云授权客户端未配置。");
            }
            _cloud.Login(email, password);
            _cloud.EnsureDevice();
            return CloudStatus();
        }

        private object CloudActivate(string activationCode)
        {
            if (_cloud == null)
            {
                throw new HostException("CLOUD_NOT_CONFIGURED", "云授权客户端未配置。");
            }
            _cloud.ActivateWithCode(activationCode);
            _cloud.EnsureOnlineAccess("core.app");
            return CloudStatusPayload(_cloud.GetStatus());
        }

        private object CloudLogout()
        {
            if (_cloud == null)
            {
                throw new HostException("CLOUD_NOT_CONFIGURED", "云授权客户端未配置。");
            }
            _cloud.Logout();
            return CloudStatusPayload(_cloud.GetStatus());
        }

        // C3-A2：发布列表。hostVersion 缺省时取当前宿主 exe 版本，
        // 让服务端过滤掉“装不上”的版本；撤回版本仍会返回，仅带 withdrawn 标记。
        private object CloudReleases(string hostVersion)
        {
            if (_cloud == null)
            {
                throw new HostException("CLOUD_NOT_CONFIGURED", "云授权客户端未配置。");
            }
            var host = string.IsNullOrWhiteSpace(hostVersion) ? HostFileVersion() : hostVersion;
            var items = new List<object>();
            foreach (var release in _cloud.ListReleases(host))
            {
                items.Add(new Dictionary<string, object>
                {
                    ["releaseId"] = release.ReleaseId,
                    ["version"] = release.Version,
                    ["channel"] = release.Channel,
                    ["minHostVersion"] = release.MinHostVersion,
                    ["sha256"] = release.Sha256,
                    ["sizeBytes"] = release.SizeBytes,
                    ["downloadUrl"] = release.DownloadUrl,
                    ["notes"] = release.Notes,
                    ["withdrawn"] = release.Withdrawn,
                    ["publishedAt"] = release.PublishedAt.HasValue
                        ? release.PublishedAt.Value.ToString("o")
                        : null
                });
            }
            return new Dictionary<string, object>
            {
                ["releases"] = items,
                ["hostVersion"] = host
            };
        }

        private object CloudAnnouncements()
        {
            if (_cloud == null)
            {
                throw new HostException("CLOUD_NOT_CONFIGURED", "云授权客户端未配置。");
            }
            var items = new List<object>();
            foreach (var announcement in _cloud.ListAnnouncements())
            {
                items.Add(new Dictionary<string, object>
                {
                    ["announcementId"] = announcement.AnnouncementId,
                    ["title"] = announcement.Title,
                    ["body"] = announcement.Body,
                    ["level"] = announcement.Level,
                    ["dismissible"] = announcement.Dismissible,
                    ["startsAt"] = announcement.StartsAt.HasValue
                        ? announcement.StartsAt.Value.ToString("o")
                        : null,
                    ["endsAt"] = announcement.EndsAt.HasValue
                        ? announcement.EndsAt.Value.ToString("o")
                        : null
                });
            }
            return new Dictionary<string, object> { ["announcements"] = items };
        }

        // 反馈只收文本：不接收设计文件内容或路径，避免把用户作品上传到服务端。
        private object CloudFeedbackSubmit(string category, string message)
        {
            if (_cloud == null)
            {
                throw new HostException("CLOUD_NOT_CONFIGURED", "云授权客户端未配置。");
            }
            var normalizedCategory = (category ?? string.Empty).Trim();
            if (!IsFeedbackCategory(normalizedCategory))
            {
                throw new HostException("INVALID_ARGUMENT", "反馈类型仅支持 bug / suggestion / other。");
            }
            var normalizedMessage = (message ?? string.Empty).Trim();
            if (normalizedMessage.Length < 10)
            {
                throw new HostException("INVALID_ARGUMENT", "反馈内容至少 10 个字。");
            }
            var result = _cloud.SubmitFeedback(
                normalizedCategory,
                normalizedMessage,
                HostFileVersion(),
                FeedbackIdempotencyKey(normalizedCategory, normalizedMessage));
            return new Dictionary<string, object>
            {
                ["feedbackId"] = result.FeedbackId,
                ["receivedAt"] = result.ReceivedAt.HasValue
                    ? result.ReceivedAt.Value.ToString("o")
                    : null,
                ["correlationId"] = result.CorrelationId
            };
        }

        private static bool IsFeedbackCategory(string category)
        {
            return string.Equals(category, "bug", StringComparison.Ordinal) ||
                   string.Equals(category, "suggestion", StringComparison.Ordinal) ||
                   string.Equals(category, "other", StringComparison.Ordinal);
        }

        // 用内容派生幂等键：用户因为网络超时重复点提交时，服务端只会落一条记录。
        // 同一个人确实想再提一次同样内容的情况极少；比起重复写库，这个取舍更安全。
        private static string FeedbackIdempotencyKey(string category, string message)
        {
            using (var sha = SHA256.Create())
            {
                var bytes = Encoding.UTF8.GetBytes(category + "|" + message);
                var hash = sha.ComputeHash(bytes);
                return "cdr-fb-" + BitConverter.ToString(hash).Replace("-", string.Empty).Substring(0, 24).ToLowerInvariant();
            }
        }

        private static string HostFileVersion()
        {
            try
            {
                return Process.GetCurrentProcess().MainModule.FileVersionInfo.FileVersion;
            }
            catch (Exception exception)
            {
                // 读不到版本不该阻断公告/发布列表，只是服务端不再做版本过滤。
                PocLog.Info("bridge.host", "Host file version unavailable: " + exception.Message);
                return null;
            }
        }

        private static Dictionary<string, object> CloudStatusPayload(CloudStatusView view)
        {
            var entitlements = new List<object>();
            if (view.Entitlements != null)
            {
                foreach (var entitlement in view.Entitlements)
                {
                    entitlements.Add(new Dictionary<string, object>
                    {
                        ["key"] = entitlement.Key,
                        ["value"] = entitlement.Value
                    });
                }
            }
            return new Dictionary<string, object>
            {
                ["loggedIn"] = view.LoggedIn,
                ["deviceRegistered"] = view.DeviceRegistered,
                ["licenseActive"] = view.LicenseActive,
                ["email"] = view.Email,
                ["deviceId"] = view.DeviceId,
                ["licenseId"] = view.LicenseId,
                ["revocationEpoch"] = view.RevocationEpoch,
                ["entitlements"] = entitlements,
                ["lastError"] = view.LastError,
                ["lastSyncAt"] = view.LastSyncAt.HasValue ? view.LastSyncAt.Value.ToString("o") : null,
                ["onlineVerifiedAt"] = view.OnlineVerifiedAt.HasValue ? view.OnlineVerifiedAt.Value.ToString("o") : null
            };
        }

        private static bool IsPageScope(BridgeRequest request)
        {
            return string.Equals(
                BridgeJson.OptionalEnum(request, "scope", "selection", "selection", "page"),
                "page",
                StringComparison.OrdinalIgnoreCase);
        }

        private static TextPadding ReadPadding(BridgeRequest request)
        {
            return new TextPadding
            {
                Left = BridgeJson.OptionalNestedNumber(request, "padding", "left") ?? 0.0,
                Right = BridgeJson.OptionalNestedNumber(request, "padding", "right") ?? 0.0,
                Top = BridgeJson.OptionalNestedNumber(request, "padding", "top") ?? 0.0,
                Bottom = BridgeJson.OptionalNestedNumber(request, "padding", "bottom") ?? 0.0
            };
        }

        private void RequireCapability(string command)
        {
            if (string.Equals(command, "bridge.hello", StringComparison.Ordinal) ||
                string.Equals(command, "host.ping", StringComparison.Ordinal))
            {
                return;
            }

            // Unknown commands stay COMMAND_NOT_ALLOWED; only known but disabled commands
            // become UNSUPPORTED_CAPABILITY.
            if (!_capabilities.IsKnownCommand(command))
            {
                return;
            }
            if (!_capabilities.IsEnabled(command))
            {
                throw new HostException(
                    "UNSUPPORTED_CAPABILITY",
                    "当前宿主未提供能力：" + command);
            }
        }

        private object Hello()
        {
            var process = Process.GetCurrentProcess();
            return new
            {
                host = "CorelDRAW 2024",
                hostVersion = process.MainModule.FileVersionInfo.FileVersion,
                hostSessionId = _hostSessionId,
                protocolVersion = "1",
                capabilities = _capabilities.Commands()
            };
        }

        private void OnHostEvent(string eventName, HostSnapshot snapshot)
        {
            if (_disposed)
            {
                return;
            }

            string subscriptionId;
            lock (_subscriptionLock)
            {
                subscriptionId = _activeSubscriptionId;
            }
            if (string.IsNullOrEmpty(subscriptionId))
            {
                return;
            }

            var envelope = new Dictionary<string, object>
            {
                ["type"] = "event",
                ["event"] = eventName,
                ["hostSessionId"] = _hostSessionId,
                ["subscriptionId"] = subscriptionId,
                ["seq"] = ++_eventSequence,
                ["data"] = snapshot
            };
            _postMessage(BridgeJson.CreateSerializer().Serialize(envelope));
            if (string.Equals(eventName, "host.documentClosed", StringComparison.Ordinal))
            {
                lock (_subscriptionLock)
                {
                    if (string.Equals(_activeSubscriptionId, subscriptionId, StringComparison.Ordinal))
                    {
                        _activeSubscriptionId = null;
                    }
                }
            }
        }

        private string Success(string requestId, object data)
        {
            return BridgeJson.CreateSerializer().Serialize(new Dictionary<string, object>
            {
                ["type"] = "response",
                ["requestId"] = requestId,
                ["ok"] = true,
                ["hostSessionId"] = _hostSessionId,
                ["data"] = data
            });
        }

        private string Failure(string requestId, string code, string message)
        {
            return Failure(requestId, code, message, null);
        }

        // details 只在有原因类别时出现，保持旧响应结构不变（老面板/老自测不感知）。
        private string Failure(string requestId, string code, string message, IReadOnlyList<string> reasons)
        {
            var error = new Dictionary<string, object>
            {
                ["code"] = code,
                ["message"] = message
            };
            if (reasons != null && reasons.Count > 0)
            {
                error["details"] = new Dictionary<string, object>
                {
                    ["reasons"] = reasons
                };
            }
            return BridgeJson.CreateSerializer().Serialize(new Dictionary<string, object>
            {
                ["type"] = "response",
                ["requestId"] = requestId ?? string.Empty,
                ["ok"] = false,
                ["hostSessionId"] = _hostSessionId,
                ["error"] = error
            });
        }
    }
}
