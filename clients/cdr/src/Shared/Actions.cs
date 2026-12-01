namespace Moyu.Cdr.Shared
{
    public static class Actions
    {
        public const string Echo = "echo";
        public const string GetState = "getState";
        public const string DetectToolRuntime = "detectToolRuntime";
        public const string DetectConvertText = "detectConvertText";
        public const string ConvertText = "convertText";
        public const string CenterObjects = "centerObjects";
        public const string CleanupRedundant = "cleanupRedundant";
        public const string NormalizeSize = "normalizeSize";
        public const string BatchExport = "batchExport";
        public const string BatchExportReadDocumentInfo = "batchExportReadDocumentInfo";
        public const string BatchLayout = "batchLayout";
        public const string BatchLayoutBindSelection = "batchLayoutBindSelection";
        public const string BatchLayoutCaptureTemplate = "batchLayoutCaptureTemplate";
        public const string BannerBatchMake = "bannerBatchMake";
        public const string FontManagerReadDocumentFonts = "fontManagerReadDocumentFonts";
        public const string FontManagerReadAvailableFonts = "fontManagerReadAvailableFonts";
        public const string FontManagerReadSelectionText = "fontManagerReadSelectionText";
        public const string FontManagerApplyFont = "fontManagerApplyFont";
        public const string BatchReplaceFontCreateDocumentList = "batchReplaceFontCreateDocumentList";
        public const string SmartTranslateReadSelectionText = "smartTranslateReadSelectionText";
        public const string SmartTranslateCaptureSelectionImage = "smartTranslateCaptureSelectionImage";
        public const string SmartTranslateRun = "smartTranslateRun";
        public const string SmartTranslateApplyText = "smartTranslateApplyText";
        public const string SmartTranslateInsertText = "smartTranslateInsertText";
        public const string CancelCurrentTask = "cancelCurrentTask";
        public const string CloudLogin = "cloud.login";
        public const string CloudActivate = "cloud.activate";
        public const string CloudStatus = "cloud.status";
        public const string CloudLogout = "cloud.logout";
        public const string CloudEnsure = "cloud.ensure";
        public const string CloudModules = "cloud.modules";
        public const string CloudPlans = "cloud.plans";
        public const string CloudOrder = "cloud.order";
        public const string CloudSyncPull = "cloud.sync.pull";
        public const string CloudSyncPush = "cloud.sync.push";
        // 注册与找回密码：供登录弹窗直接调用，不需要用户离开 CorelDRAW。
        public const string CloudRegister = "cloud.register";
        public const string CloudPasswordResetRequest = "cloud.password.resetRequest";
        public const string CloudPasswordResetConfirm = "cloud.password.resetConfirm";
    }
}
