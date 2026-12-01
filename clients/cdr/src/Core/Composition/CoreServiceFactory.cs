using System;
using System.IO;
using Moyu.Cdr.Bridge.Commands;
using Moyu.Cdr.Bridge.Events;
using Moyu.Cdr.Cloud;
using Moyu.Cdr.Core.Host;
using Moyu.Cdr.Core.Selection;
using Moyu.Cdr.Core.Tools;
using Moyu.Cdr.Core.Tools.Banner;
using Moyu.Cdr.Core.Tools.Center;
using Moyu.Cdr.Core.Tools.Cleanup;
using Moyu.Cdr.Core.Tools.Cloud;
using Moyu.Cdr.Core.Tools.ConvertText;
using Moyu.Cdr.Core.Tools.Export;
using Moyu.Cdr.Core.Tools.Fonts;
using Moyu.Cdr.Core.Tools.Layout;
using Moyu.Cdr.Core.Tools.Normalize;
using Moyu.Cdr.Core.Tools.Runtime;
using Moyu.Cdr.Core.Tools.SmartTranslate;
using Moyu.Cdr.Core.Validators;
using Moyu.Cdr.Infrastructure.Config;
using Moyu.Cdr.Infrastructure.Logging;
using Moyu.Cdr.Infrastructure.State;
using Moyu.Cdr.Infrastructure.Tasks;

namespace Moyu.Cdr.Core.Composition
{
    public sealed class CoreServiceFactory
    {
        public CoreServiceFactory(
            ICorelDocumentAdapter documentAdapter,
            PluginStateMachine stateMachine,
            TaskCancellationHub cancellationHub,
            EventBus eventBus,
            PluginConfig config,
            ILogger logger)
        {
            DocumentAdapter = documentAdapter;
            StateMachine = stateMachine;
            CancellationHub = cancellationHub;
            EventBus = eventBus;
            Config = config;
            Logger = logger;
        }

        public ICorelDocumentAdapter DocumentAdapter { get; }
        public PluginStateMachine StateMachine { get; }
        public TaskCancellationHub CancellationHub { get; }
        public EventBus EventBus { get; }
        public PluginConfig Config { get; }
        public ILogger Logger { get; }

        public IBridgeCommand[] CreateCommands(ICloudAccessGate? cloudGate = null)
        {
            var validator = new ToolRequestValidator();
            var selectionSnapshotService = new SelectionSnapshotService(DocumentAdapter);
            var detectToolRuntimeService = new DetectToolRuntimeService(DocumentAdapter, selectionSnapshotService);
            var detectConvertTextService = new DetectConvertTextService(DocumentAdapter, selectionSnapshotService, validator, Logger);
            var convertTextService = new ConvertTextService(DocumentAdapter, selectionSnapshotService, validator, EventBus, Config, Logger);
            var centerObjectsService = new CenterObjectsService(DocumentAdapter, selectionSnapshotService, EventBus, Logger);
            var cleanupService = new CleanupRedundantService(DocumentAdapter, EventBus, Logger);
            var normalizeService = new NormalizeSizeService(DocumentAdapter, selectionSnapshotService, EventBus, Logger);
            var batchExportService = new BatchExportService(DocumentAdapter, selectionSnapshotService, EventBus, Logger);
            var batchLayoutService = new BatchLayoutService(DocumentAdapter, selectionSnapshotService, EventBus, Logger);
            var batchLayoutSelectionService = new BatchLayoutSelectionService(DocumentAdapter, selectionSnapshotService, Logger);
            var bannerBatchMakeService = new BannerBatchMakeService(DocumentAdapter, EventBus, Logger);
            var fontManagerService = new FontManagerService(DocumentAdapter, selectionSnapshotService, EventBus, Logger);
            var rapidOcrRoot = ResolveRapidOcrRoot(
                typeof(CoreServiceFactory).Assembly.Location,
                AppDomain.CurrentDomain.BaseDirectory);
            var smartTranslateService = new SmartTranslateService(
                DocumentAdapter,
                selectionSnapshotService,
                new OpenAICompatibleTranslationClient(),
                EventBus,
                Config,
                Logger,
                new RapidOcrProcessClient(rapidOcrRoot, Logger));

            return new IBridgeCommand[]
            {
                new EchoCommand(),
                new GetStateCommand(StateMachine),
                new CancelCurrentTaskCommand(CancellationHub),
                new DetectToolRuntimeCommand(detectToolRuntimeService),
                new DetectConvertTextCommand(detectConvertTextService),
                new ConvertTextCommand(convertTextService),
                new CenterObjectsCommand(centerObjectsService),
                new CleanupRedundantCommand(cleanupService),
                new NormalizeSizeCommand(normalizeService),
                new BatchExportReadDocumentInfoCommand(batchExportService),
                new BatchExportCommand(batchExportService),
                new BatchLayoutBindSelectionCommand(batchLayoutSelectionService),
                new BatchLayoutCaptureTemplateCommand(batchLayoutSelectionService),
                new BatchLayoutCommand(batchLayoutService),
                new BannerBatchMakeCommand(bannerBatchMakeService),
                new FontManagerReadAvailableFontsCommand(fontManagerService),
                new FontManagerReadDocumentFontsCommand(fontManagerService),
                new FontManagerReadSelectionTextCommand(fontManagerService),
                new FontManagerApplyFontCommand(fontManagerService),
                new BatchReplaceFontCreateDocumentListCommand(fontManagerService),
                new SmartTranslateReadSelectionTextCommand(smartTranslateService),
                new SmartTranslateCaptureSelectionImageCommand(smartTranslateService),
                new SmartTranslateRunCommand(smartTranslateService),
                new SmartTranslateApplyTextCommand(smartTranslateService),
                new SmartTranslateInsertTextCommand(smartTranslateService),
                new CloudLoginCommand(cloudGate, Logger),
                new CloudRegisterCommand(cloudGate, Logger),
                new CloudPasswordResetRequestCommand(cloudGate, Logger),
                new CloudPasswordResetConfirmCommand(cloudGate, Logger),
                new CloudActivateCommand(cloudGate, Logger),
                new CloudStatusCommand(cloudGate, Logger),
                new CloudLogoutCommand(cloudGate, Logger),
                new CloudEnsureCommand(cloudGate, Logger),
                new CloudModulesCommand(cloudGate, Logger),
                new CloudPlansCommand(cloudGate, Logger),
                new CloudOrderCommand(cloudGate, Logger),
                new CloudSyncPullCommand(cloudGate, Logger),
                new CloudSyncPushCommand(cloudGate, Logger)
            };
        }

        private static string ResolveRapidOcrRoot(string coreAssemblyLocation, string appBaseDirectory)
        {
            var assemblyDirectory = Path.GetDirectoryName(coreAssemblyLocation);
            var assemblyCandidate = string.IsNullOrWhiteSpace(assemblyDirectory)
                ? string.Empty
                : Path.Combine(assemblyDirectory, "Assets", "RapidOCR");
            if (HasRapidOcrRuntime(assemblyCandidate))
            {
                return assemblyCandidate;
            }

            var hostCandidate = Path.Combine(appBaseDirectory ?? string.Empty, "Assets", "RapidOCR");
            return HasRapidOcrRuntime(hostCandidate) || string.IsNullOrWhiteSpace(assemblyCandidate)
                ? hostCandidate
                : assemblyCandidate;
        }

        private static bool HasRapidOcrRuntime(string runtimeRoot)
        {
            return !string.IsNullOrWhiteSpace(runtimeRoot)
                && File.Exists(Path.Combine(runtimeRoot, "python.exe"))
                && File.Exists(Path.Combine(runtimeRoot, "rapidocr_worker.py"));
        }
    }
}
