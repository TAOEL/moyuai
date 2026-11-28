namespace Moyu.Cdr.Shared
{
    public static class ErrorCodes
    {
        public const string NoDocument = "NO_DOCUMENT";
        public const string EmptyDocument = "EMPTY_DOCUMENT";
        public const string EmptySelection = "EMPTY_SELECTION";
        public const string InvalidPayload = "INVALID_PAYLOAD";
        public const string WebViewNotReady = "WEBVIEW_NOT_READY";
        public const string ComException = "COM_EXCEPTION";
        public const string TaskCancelled = "TASK_CANCELLED";
        public const string StateForbidden = "STATE_FORBIDDEN";
        public const string OcrUnavailable = "OCR_UNAVAILABLE";
        public const string CloudNotConfigured = "CLOUD_NOT_CONFIGURED";
        public const string CommandNotAllowed = "COMMAND_NOT_ALLOWED";
        public const string OnlineRequired = "ONLINE_REQUIRED";
        public const string EntitlementRequired = "ENTITLEMENT_REQUIRED";
        public const string CloudUnavailable = "CLOUD_UNAVAILABLE";
        public const string ModuleSigningKeyRevoked = "MODULE_SIGNING_KEY_REVOKED";
        public const string ModuleStartupLockedUntilRestart = "MODULE_STARTUP_LOCKED_UNTIL_RESTART";
        public const string Unknown = "UNKNOWN_ERROR";
    }
}
