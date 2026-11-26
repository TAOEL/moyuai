using System;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;
using Moyu.Cdr.Bridge.DTO;
using Moyu.Cdr.Bridge.Events;
using Moyu.Cdr.Core.Bridge;
using Moyu.Cdr.Core.Composition;
using Moyu.Cdr.Core.Host;
using Moyu.Cdr.Infrastructure.Config;
using Moyu.Cdr.Infrastructure.Logging;
using Moyu.Cdr.Infrastructure.State;
using Moyu.Cdr.Infrastructure.Tasks;
using Moyu.Cdr.Shared;

namespace Moyu.Cdr.Host.NativePanels
{
    internal static class NativeToolCommandExecutor
    {
        private static readonly object Sync = new object();
        private static BridgeDispatcher? s_dispatcher;
        private static TaskCancellationHub? s_cancellationHub;
        private static PluginConfig? s_config;
        private static ILogger? s_logger;
        private static EventBus? s_eventBus;
        private static bool s_isLifecycleDispatcher;

        public static event EventHandler<EventDto>? HostEventPublished;

        public static void AttachLifecycleDispatcher(
            BridgeDispatcher dispatcher,
            TaskCancellationHub cancellationHub,
            EventBus eventBus,
            PluginConfig config,
            ILogger logger)
        {
            if (dispatcher == null)
            {
                throw new ArgumentNullException(nameof(dispatcher));
            }

            if (cancellationHub == null)
            {
                throw new ArgumentNullException(nameof(cancellationHub));
            }

            if (eventBus == null)
            {
                throw new ArgumentNullException(nameof(eventBus));
            }

            if (config == null)
            {
                throw new ArgumentNullException(nameof(config));
            }

            if (logger == null)
            {
                throw new ArgumentNullException(nameof(logger));
            }

            lock (Sync)
            {
                s_dispatcher = dispatcher;
                s_cancellationHub = cancellationHub;
                if (s_eventBus != null)
                {
                    s_eventBus.EventPublished -= OnLifecycleEventPublished;
                }

                s_eventBus = eventBus;
                s_eventBus.EventPublished += OnLifecycleEventPublished;
                s_config = config;
                s_logger = logger;
                s_isLifecycleDispatcher = true;
                s_logger.Info("Native tool command executor attached to lifecycle dispatcher.");
            }
        }

        public static void DetachLifecycleDispatcher()
        {
            lock (Sync)
            {
                if (!s_isLifecycleDispatcher)
                {
                    return;
                }

                s_logger?.Info("Native tool command executor detached from lifecycle dispatcher.");
                if (s_eventBus != null)
                {
                    s_eventBus.EventPublished -= OnLifecycleEventPublished;
                }

                s_dispatcher = null;
                s_cancellationHub = null;
                s_eventBus = null;
                s_config = null;
                s_logger = null;
                s_isLifecycleDispatcher = false;
            }
        }

        private static void OnLifecycleEventPublished(object? sender, EventDto dto)
        {
            HostEventPublished?.Invoke(null, dto);
        }

        public static async Task<ResponseDto> ExecuteAsync(string action, JObject payload, CancellationToken token)
        {
            EnsureInitialized();

            var request = new RequestDto
            {
                RequestId = Guid.NewGuid().ToString("N"),
                Action = action,
                Payload = payload
            };

            s_logger?.Info("Native tool command dispatch: " + action + " payload=" + FormatPayloadForLog(payload));
            return await s_dispatcher!.DispatchAsync(
                request,
                () => s_cancellationHub!.ResetForNewTask(TimeSpan.FromMilliseconds(s_config!.TaskTimeoutMs)),
                token).ConfigureAwait(false);
        }

        public static void UpdateSmartTranslateConfig(SmartTranslateConfig smartTranslate)
        {
            if (smartTranslate == null)
            {
                throw new ArgumentNullException(nameof(smartTranslate));
            }

            EnsureInitialized();
            lock (Sync)
            {
                if (s_config == null)
                {
                    return;
                }

                s_config.SmartTranslate.Mode = smartTranslate.Mode;
                s_config.SmartTranslate.SourceLanguage = smartTranslate.SourceLanguage;
                s_config.SmartTranslate.TargetLanguage = smartTranslate.TargetLanguage;
                s_config.SmartTranslate.Provider = smartTranslate.Provider;
                s_config.SmartTranslate.Endpoint = smartTranslate.Endpoint;
                s_config.SmartTranslate.Model = smartTranslate.Model;
                s_config.SmartTranslate.ApiFormat = "OpenAI";
                s_config.SmartTranslate.ApiKeyProtected = smartTranslate.ApiKeyProtected;
                s_config.SmartTranslate.VisionProvider = smartTranslate.VisionProvider;
                s_config.SmartTranslate.VisionEndpoint = smartTranslate.VisionEndpoint;
                s_config.SmartTranslate.VisionModel = smartTranslate.VisionModel;
                s_config.SmartTranslate.VisionApiFormat = "OpenAI";
                s_config.SmartTranslate.VisionApiKeyProtected = smartTranslate.VisionApiKeyProtected;
                s_config.SmartTranslate.SelectedOcrCustomModelId = smartTranslate.SelectedOcrCustomModelId;
                s_config.SmartTranslate.SelectedTranslationCustomModelId = smartTranslate.SelectedTranslationCustomModelId;
                s_config.SmartTranslate.OcrEngine = OcrEngineOptions.Normalize(smartTranslate.OcrEngine);
                s_config.SmartTranslate.OcrInputMode = smartTranslate.OcrInputMode;
                s_config.SmartTranslate.OcrWritebackMode = smartTranslate.OcrWritebackMode;
                s_config.SmartTranslate.OcrAutoCorrect = smartTranslate.OcrAutoCorrect;
                s_config.SmartTranslate.OcrFontName = smartTranslate.OcrFontName;
                s_config.SmartTranslate.OcrTextColor = smartTranslate.OcrTextColor;
                s_config.SmartTranslate.OcrOffsetX = smartTranslate.OcrOffsetX;
                s_config.SmartTranslate.OcrOffsetY = smartTranslate.OcrOffsetY;
                s_config.SmartTranslate.OcrDeleteOriginal = smartTranslate.OcrDeleteOriginal;
                s_config.SmartTranslate.HistoryLimit = smartTranslate.HistoryLimit;
                s_config.SmartTranslate.Normalize();
            }
        }

        public static void UpdateAiModelsConfig(AiModelsConfig aiModels)
        {
            if (aiModels == null)
            {
                throw new ArgumentNullException(nameof(aiModels));
            }

            lock (Sync)
            {
                if (s_config == null)
                {
                    return;
                }

                s_config.AiModels = aiModels;
                s_config.AiModels.Normalize(s_config.SmartTranslate);
            }
        }

        private static string FormatPayloadForLog(JObject payload)
        {
            var logPayload = new JObject();
            foreach (var property in payload.Properties())
            {
                if (property.Name.IndexOf("apiKey", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    logPayload[property.Name] = "<redacted>";
                    continue;
                }

                // 登录密码与激活码都是凭证，不能落进本地日志。
                if (property.Name.IndexOf("password", StringComparison.OrdinalIgnoreCase) >= 0
                    || property.Name.IndexOf("activationCode", StringComparison.OrdinalIgnoreCase) >= 0
                    || property.Name.IndexOf("token", StringComparison.OrdinalIgnoreCase) >= 0
                    || property.Name.IndexOf("secret", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    logPayload[property.Name] = "<redacted>";
                    continue;
                }

                if (string.Equals(property.Name, "rows", StringComparison.OrdinalIgnoreCase)
                    && property.Value is JArray rows)
                {
                    logPayload[property.Name] = "<" + rows.Count + " rows omitted>";
                    continue;
                }

                logPayload[property.Name] = property.Value.DeepClone();
            }

            var text = logPayload.ToString(Newtonsoft.Json.Formatting.None);
            const int maxLength = 1800;
            if (text.Length <= maxLength)
            {
                return text;
            }

            return text.Substring(0, maxLength) + "...<truncated>";
        }

        public static async Task<ResponseDto> CancelCurrentTaskAsync(CancellationToken token)
        {
            EnsureInitialized();

            var request = new RequestDto
            {
                RequestId = Guid.NewGuid().ToString("N"),
                Action = Actions.CancelCurrentTask,
                Payload = new JObject()
            };

            return await s_dispatcher!.DispatchAsync(request, token).ConfigureAwait(false);
        }

        private static void EnsureInitialized()
        {
            if (s_dispatcher != null)
            {
                return;
            }

            lock (Sync)
            {
                if (s_dispatcher != null)
                {
                    return;
                }

                var logger = new FileLogger();
                logger.Warn("Native tool command executor using preview fallback dispatcher with NullCorelDocumentAdapter.");
                s_config = new JsonPluginConfigStore(logger: logger).Load();
                var stateMachine = new PluginStateMachine();
                stateMachine.TransitionTo(PluginState.Preheating);
                stateMachine.TransitionTo(PluginState.Ready);
                s_cancellationHub = new TaskCancellationHub();

                var cloudGate = CloudRuntime.GetGate(logger, s_config.Cloud);
                var factory = new CoreServiceFactory(
                    new NullCorelDocumentAdapter(),
                    stateMachine,
                    s_cancellationHub,
                    new EventBus(),
                    s_config,
                    logger);
                s_dispatcher = new BridgeDispatcher(factory.CreateCommands(cloudGate), stateMachine, logger, cloudGate);
                s_logger = logger;
                s_isLifecycleDispatcher = false;
            }
        }
    }
}
