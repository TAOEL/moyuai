using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading.Tasks;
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
        private readonly object _subscriptionLock = new object();
        private long _eventSequence;
        private string _activeSubscriptionId;
        private bool _disposed;

        internal BridgeRouter(CdrHostAdapter host, string hostSessionId, Action<string> postMessage)
            : this(host, hostSessionId, postMessage, CapabilityTable.Cdr2024())
        {
        }

        internal BridgeRouter(
            CdrHostAdapter host,
            string hostSessionId,
            Action<string> postMessage,
            CapabilityTable capabilities)
        {
            _host = host;
            _hostSessionId = hostSessionId;
            _postMessage = postMessage;
            _capabilities = capabilities;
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

                object data;
                switch (request.Command)
                {
                    case "bridge.hello":
                        data = Hello();
                        break;
                    case "host.ping":
                        data = new { timestamp = DateTimeOffset.Now.ToString("o") };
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
            return BridgeJson.CreateSerializer().Serialize(new Dictionary<string, object>
            {
                ["type"] = "response",
                ["requestId"] = requestId ?? string.Empty,
                ["ok"] = false,
                ["hostSessionId"] = _hostSessionId,
                ["error"] = new Dictionary<string, object>
                {
                    ["code"] = code,
                    ["message"] = message
                }
            });
        }
    }
}
