namespace Moyu.Cdr.Infrastructure.Config
{
    using System.Collections.Generic;
    using System.Linq;
    using System;
    using System.Security.Cryptography;
    using System.Text;

    public sealed class PluginConfig
    {
        public int WebViewPreheatDelayMs { get; set; } = 4000;
        public int BatchSize { get; set; } = 50;
        public int TaskTimeoutMs { get; set; } = 120000;
        public bool PreferTypedCorelInterop { get; set; }
        public bool AllowOfficialCorelDockerAdapter { get; set; }
        public string DockHostMode { get; set; } = DockHostModes.Debug;
        public FloatingDockConfig FloatingDock { get; set; } = new FloatingDockConfig();
        public LauncherConfig Launcher { get; set; } = new LauncherConfig();
        public FontManagerConfig FontManager { get; set; } = new FontManagerConfig();
        public SmartTranslateConfig SmartTranslate { get; set; } = new SmartTranslateConfig();
        public AiModelsConfig AiModels { get; set; } = new AiModelsConfig();
        public NativePanelConfig NativePanel { get; set; } = new NativePanelConfig();
        public CloudConfig Cloud { get; set; } = new CloudConfig();

        public void Normalize()
        {
            if (FloatingDock == null)
            {
                FloatingDock = new FloatingDockConfig();
            }

            if (NativePanel == null)
            {
                NativePanel = new NativePanelConfig();
            }

            if (Launcher == null)
            {
                Launcher = new LauncherConfig();
            }

            if (FontManager == null)
            {
                FontManager = new FontManagerConfig();
            }

            if (SmartTranslate == null)
            {
                SmartTranslate = new SmartTranslateConfig();
            }

            if (AiModels == null)
            {
                AiModels = new AiModelsConfig();
            }

            if (Cloud == null)
            {
                Cloud = new CloudConfig();
            }

            FloatingDock.Normalize();
            Launcher.Normalize();
            FontManager.Normalize();
            SmartTranslate.Normalize();
            AiModels.Normalize(SmartTranslate);
            NativePanel.Normalize();
            Cloud.Normalize();
        }
    }

    // 云授权配置只保存服务地址和产品标识；设备密钥、会话令牌仍由 Cloud/Licensing 层加密保存。
    public sealed class CloudConfig
    {
        public const string DefaultBaseUrl = "http://127.0.0.1:3000";
        public const string DefaultProductId = "prod_moyu";

        public string BaseUrl { get; set; } = DefaultBaseUrl;
        public string ProductId { get; set; } = DefaultProductId;

        public void Normalize()
        {
            BaseUrl = string.IsNullOrWhiteSpace(BaseUrl)
                ? DefaultBaseUrl
                : BaseUrl.Trim().TrimEnd('/');
            ProductId = string.IsNullOrWhiteSpace(ProductId)
                ? DefaultProductId
                : ProductId.Trim();
        }
    }

    public sealed class FloatingDockConfig
    {
        public string DisplayMode { get; set; } = "Icon";
        public string Orientation { get; set; } = "Horizontal";
        public string ThemeMode { get; set; } = "Dark";

        public void Normalize()
        {
            DisplayMode = NormalizeValue(DisplayMode, "Icon", "IconText", "Icon");
            Orientation = NormalizeValue(Orientation, "Horizontal", "Vertical", "Horizontal");
            ThemeMode = NormalizeValue(ThemeMode, "Light", "Dark", "Dark");
        }

        private static string NormalizeValue(string? value, string first, string second, string fallback)
        {
            if (string.Equals(value, first, System.StringComparison.OrdinalIgnoreCase))
            {
                return first;
            }

            if (string.Equals(value, second, System.StringComparison.OrdinalIgnoreCase))
            {
                return second;
            }

            return fallback;
        }
    }

    public sealed class NativePanelConfig
    {
        public bool WindowTopmost { get; set; }
        public bool SaveWindowPosition { get; set; } = true;
        public bool SaveToolSettings { get; set; } = true;
        public bool AutoBackupOriginalFile { get; set; }
        public bool ShowTaskCompletedToast { get; set; }
        public Dictionary<string, WindowPositionConfig> ToolWindowPositions { get; set; } = new Dictionary<string, WindowPositionConfig>();
        public Dictionary<string, WindowPositionConfig> PopupWindowPositions { get; set; } = new Dictionary<string, WindowPositionConfig>();
        public Dictionary<string, Dictionary<string, string>> ToolSettings { get; set; } = new Dictionary<string, Dictionary<string, string>>();

        public void Normalize()
        {
            if (ToolWindowPositions == null)
            {
                ToolWindowPositions = new Dictionary<string, WindowPositionConfig>();
            }

            if (PopupWindowPositions == null)
            {
                PopupWindowPositions = new Dictionary<string, WindowPositionConfig>();
            }

            if (ToolSettings == null)
            {
                ToolSettings = new Dictionary<string, Dictionary<string, string>>();
            }
        }
    }

    public sealed class LauncherConfig
    {
        public string DisplayMode { get; set; } = "IconText";
        public bool RecentExpanded { get; set; }
        public string HotkeyModifiers { get; set; } = "Alt";
        public string HotkeyKey { get; set; } = "Space";
        public List<string> PinnedToolKeys { get; set; } = new List<string>();
        public List<string> RecentToolKeys { get; set; } = new List<string>();
        public List<string> ToolOrder { get; set; } = new List<string>();
        public List<string> FavoriteToolKeys { get; set; } = new List<string>();
        public List<string> RemovedToolKeys { get; set; } = new List<string>();
        public List<string> Groups { get; set; } = new List<string>();
        public Dictionary<string, List<string>> GroupTools { get; set; } = new Dictionary<string, List<string>>();

        public void Normalize()
        {
            DisplayMode = string.Equals(DisplayMode, "Icon", System.StringComparison.OrdinalIgnoreCase)
                ? "Icon"
                : "IconText";

            if (string.Equals(HotkeyModifiers, "Ctrl", System.StringComparison.OrdinalIgnoreCase))
            {
                HotkeyModifiers = "Ctrl";
            }
            else if (string.Equals(HotkeyModifiers, "CtrlAlt", System.StringComparison.OrdinalIgnoreCase)
                || string.Equals(HotkeyModifiers, "Ctrl+Alt", System.StringComparison.OrdinalIgnoreCase))
            {
                HotkeyModifiers = "CtrlAlt";
            }
            else
            {
                HotkeyModifiers = "Alt";
            }

            HotkeyKey = string.Equals(HotkeyKey, "L", System.StringComparison.OrdinalIgnoreCase)
                ? "L"
                : "Space";

            if (PinnedToolKeys == null)
            {
                PinnedToolKeys = new List<string>();
            }

            if (RecentToolKeys == null)
            {
                RecentToolKeys = new List<string>();
            }

            if (ToolOrder == null)
            {
                ToolOrder = new List<string>();
            }

            if (FavoriteToolKeys == null)
            {
                FavoriteToolKeys = new List<string>();
            }

            if (RemovedToolKeys == null)
            {
                RemovedToolKeys = new List<string>();
            }

            if (Groups == null)
            {
                Groups = new List<string>();
            }

            if (GroupTools == null)
            {
                GroupTools = new Dictionary<string, List<string>>();
            }
        }
    }

    public sealed class FontManagerConfig
    {
        private static readonly string[] DefaultFilterTags =
        {
            "全部",
            "方",
            "雅",
            "黑",
            "宋",
            "圆",
            "楷",
            "隶",
            "Arial",
            "手写",
            "标题"
        };

        public List<string> FavoriteFontFamilies { get; set; } = new List<string>();
        public List<string> RecentFontFamilies { get; set; } = new List<string>();
        public List<string> FilterTags { get; set; } = new List<string>(DefaultFilterTags);
        public string PreviewText { get; set; } = "字体助手 ABC 0123";

        public void Normalize()
        {
            if (FavoriteFontFamilies == null)
            {
                FavoriteFontFamilies = new List<string>();
            }

            if (RecentFontFamilies == null)
            {
                RecentFontFamilies = new List<string>();
            }

            if (FilterTags == null)
            {
                FilterTags = new List<string>();
            }

            if (FilterTags.Count == 0)
            {
                FilterTags.AddRange(DefaultFilterTags);
            }

            FilterTags = FilterTags
                .Where(item => !string.IsNullOrWhiteSpace(item))
                .Select(item => item.Trim())
                .Distinct(System.StringComparer.CurrentCultureIgnoreCase)
                .ToList();

            if (!FilterTags.Any(item => string.Equals(item, "全部", System.StringComparison.OrdinalIgnoreCase)))
            {
                FilterTags.Insert(0, "全部");
            }

            if (PreviewText != null
                && PreviewText.StartsWith("Moyu.Cdr ", System.StringComparison.Ordinal)
                && PreviewText.EndsWith(" 123 ABC", System.StringComparison.Ordinal)
                && PreviewText.IndexOf("字体", System.StringComparison.Ordinal) < 0)
            {
                PreviewText = "字体助手 ABC 0123";
            }

            var normalizedPreviewText = (PreviewText ?? string.Empty).Trim();
            if (string.Equals(normalizedPreviewText, "Moyu.Cdr 字体预览123 ABC", System.StringComparison.Ordinal)
                || string.Equals(normalizedPreviewText, "Moyu.Cdr 字体预览 123 ABC", System.StringComparison.Ordinal)
                || normalizedPreviewText.IndexOf("瀛椾綋", System.StringComparison.Ordinal) >= 0
                || normalizedPreviewText.IndexOf("棰勮", System.StringComparison.Ordinal) >= 0)
            {
                PreviewText = "字体助手 ABC 0123";
            }

            if (string.IsNullOrWhiteSpace(PreviewText))
            {
                PreviewText = "字体助手 ABC 0123";
            }
        }
    }

    public sealed class SmartTranslateConfig
    {
        private const int DefaultHistoryLimit = 12;

        public string Mode { get; set; } = "QuickTranslate";
        public string SourceLanguage { get; set; } = "auto";
        public string TargetLanguage { get; set; } = "en";
        public string Provider { get; set; } = "OpenAICompatible";
        public string Endpoint { get; set; } = "https://api.openai.com/v1/chat/completions";
        public string Model { get; set; } = string.Empty;
        public string ApiFormat { get; set; } = "OpenAI";
        public string ApiKeyProtected { get; set; } = string.Empty;
        public string VisionProvider { get; set; } = "Kimi (K2.6)";
        public string VisionEndpoint { get; set; } = "https://api.moonshot.cn/v1/chat/completions";
        public string VisionModel { get; set; } = "kimi-k2.6";
        public string VisionApiFormat { get; set; } = "OpenAI";
        public string VisionApiKeyProtected { get; set; } = string.Empty;
        public string SelectedOcrCustomModelId { get; set; } = string.Empty;
        public string SelectedTranslationCustomModelId { get; set; } = string.Empty;
        public string OcrEngine { get; set; } = OcrEngineOptions.AiVision;
        public string OcrInputMode { get; set; } = "selection";
        public string OcrWritebackMode { get; set; } = "artistic";
        public bool OcrAutoCorrect { get; set; } = true;
        public string OcrFontName { get; set; } = "Arial";
        public string OcrTextColor { get; set; } = "#191919";
        public int OcrOffsetX { get; set; }
        public int OcrOffsetY { get; set; }
        public bool OcrDeleteOriginal { get; set; }
        public bool AutoDetectLanguage { get; set; } = true;
        public bool PreserveLayoutFormat { get; set; } = true;
        public bool AutoTranslateAfterOcr { get; set; }
        public bool SmartCorrectionEnabled { get; set; } = true;
        public string CorrectionLevel { get; set; } = "standard";
        public string TranslationStyle { get; set; } = "natural";
        public string ThemePreference { get; set; } = "light";
        public int HistoryLimit { get; set; } = DefaultHistoryLimit;

        public void Normalize()
        {
            Mode = string.Equals(Mode, "Polish", StringComparison.OrdinalIgnoreCase) ? "Polish" : "QuickTranslate";
            SourceLanguage = string.IsNullOrWhiteSpace(SourceLanguage) ? "auto" : SourceLanguage.Trim();
            TargetLanguage = string.IsNullOrWhiteSpace(TargetLanguage) ? "en" : TargetLanguage.Trim();
            Provider = string.IsNullOrWhiteSpace(Provider) ? "OpenAICompatible" : Provider.Trim();
            Endpoint = string.IsNullOrWhiteSpace(Endpoint) ? "https://api.openai.com/v1/chat/completions" : Endpoint.Trim();
            Model = (Model ?? string.Empty).Trim();
            ApiFormat = NormalizeApiFormat(ApiFormat);
            ApiKeyProtected = (ApiKeyProtected ?? string.Empty).Trim();
            VisionProvider = string.IsNullOrWhiteSpace(VisionProvider) ? "Kimi (K2.6)" : VisionProvider.Trim();
            VisionEndpoint = string.IsNullOrWhiteSpace(VisionEndpoint) ? "https://api.moonshot.cn/v1/chat/completions" : VisionEndpoint.Trim();
            VisionModel = string.IsNullOrWhiteSpace(VisionModel) ? "kimi-k2.6" : VisionModel.Trim();
            VisionApiFormat = NormalizeApiFormat(VisionApiFormat);
            VisionApiKeyProtected = (VisionApiKeyProtected ?? string.Empty).Trim();
            SelectedOcrCustomModelId = (SelectedOcrCustomModelId ?? string.Empty).Trim();
            SelectedTranslationCustomModelId = (SelectedTranslationCustomModelId ?? string.Empty).Trim();
            OcrEngine = OcrEngineOptions.Normalize(OcrEngine);
            OcrInputMode = NormalizeChoice(OcrInputMode, "selection", "capture");
            OcrWritebackMode = NormalizeChoice(OcrWritebackMode, "artistic", "paragraph", "table");
            OcrFontName = string.IsNullOrWhiteSpace(OcrFontName) ? "Arial" : OcrFontName.Trim();
            OcrTextColor = NormalizeOcrTextColor(OcrTextColor);
            CorrectionLevel = NormalizeChoice(CorrectionLevel, "standard", "light", "strict");
            TranslationStyle = NormalizeChoice(TranslationStyle, "natural", "literal", "business", "concise");
            ThemePreference = NormalizeChoice(ThemePreference, "light", "dark", "system");
            if (HistoryLimit < 1 || HistoryLimit > 50)
            {
                HistoryLimit = DefaultHistoryLimit;
            }
        }

        private static string NormalizeChoice(string value, string defaultValue, params string[] otherValues)
        {
            var text = string.IsNullOrWhiteSpace(value) ? defaultValue : value.Trim();
            if (string.Equals(text, defaultValue, StringComparison.OrdinalIgnoreCase))
            {
                return defaultValue;
            }

            return otherValues.Any(item => string.Equals(item, text, StringComparison.OrdinalIgnoreCase))
                ? otherValues.First(item => string.Equals(item, text, StringComparison.OrdinalIgnoreCase))
                : defaultValue;
        }

        private static string NormalizeApiFormat(string value)
        {
            return "OpenAI";
        }

        private static string NormalizeOcrTextColor(string value)
        {
            var text = (value ?? string.Empty).Trim();
            if (text.Length == 7
                && text[0] == '#'
                && text.Skip(1).All(Uri.IsHexDigit))
            {
                return text.ToUpperInvariant();
            }

            return "#191919";
        }

        public string GetApiKey()
        {
            if (string.IsNullOrWhiteSpace(ApiKeyProtected))
            {
                return string.Empty;
            }

            try
            {
                var protectedBytes = Convert.FromBase64String(ApiKeyProtected);
                var bytes = ProtectedData.Unprotect(protectedBytes, null, DataProtectionScope.CurrentUser);
                return Encoding.UTF8.GetString(bytes);
            }
            catch
            {
                return string.Empty;
            }
        }

        public void SetApiKey(string apiKey)
        {
            if (string.IsNullOrWhiteSpace(apiKey))
            {
                ApiKeyProtected = string.Empty;
                return;
            }

            var bytes = Encoding.UTF8.GetBytes(apiKey.Trim());
            var protectedBytes = ProtectedData.Protect(bytes, null, DataProtectionScope.CurrentUser);
            ApiKeyProtected = Convert.ToBase64String(protectedBytes);
        }

        public string GetVisionApiKey()
        {
            if (!string.IsNullOrWhiteSpace(VisionApiKeyProtected))
            {
                try
                {
                    var protectedBytes = Convert.FromBase64String(VisionApiKeyProtected);
                    var bytes = ProtectedData.Unprotect(protectedBytes, null, DataProtectionScope.CurrentUser);
                    return Encoding.UTF8.GetString(bytes);
                }
                catch
                {
                    return string.Empty;
                }
            }

            if (string.Equals(VisionEndpoint, Endpoint, StringComparison.OrdinalIgnoreCase)
                || string.Equals(VisionProvider, Provider, StringComparison.OrdinalIgnoreCase))
            {
                return GetApiKey();
            }

            return string.Empty;
        }

        public void SetVisionApiKey(string apiKey)
        {
            if (string.IsNullOrWhiteSpace(apiKey))
            {
                VisionApiKeyProtected = string.Empty;
                return;
            }

            var bytes = Encoding.UTF8.GetBytes(apiKey.Trim());
            var protectedBytes = ProtectedData.Protect(bytes, null, DataProtectionScope.CurrentUser);
            VisionApiKeyProtected = Convert.ToBase64String(protectedBytes);
        }

        public string GetMaskedApiKey()
        {
            var apiKey = GetApiKey();
            if (apiKey.Length <= 8)
            {
                return string.IsNullOrWhiteSpace(apiKey) ? string.Empty : "********";
            }

            return apiKey.Substring(0, 3) + "..." + apiKey.Substring(apiKey.Length - 4);
        }
    }

    public static class OcrEngineOptions
    {
        public const string AiVision = "AiVision";
        public const string RapidOcr = "RapidOCR";

        public static string Normalize(string value)
        {
            return string.Equals(value, RapidOcr, StringComparison.OrdinalIgnoreCase)
                ? RapidOcr
                : AiVision;
        }
    }

    public sealed class AiModelsConfig
    {
        public const string CustomSource = "Custom";
        public const string OfficialSource = "Official";

        public List<CustomAiModelConfig> CustomModels { get; set; } = new List<CustomAiModelConfig>();
        public List<OfficialAiModelConfig> OfficialModels { get; set; } = new List<OfficialAiModelConfig>();
        public string DefaultModelSource { get; set; } = CustomSource;
        public string DefaultCustomModelId { get; set; } = string.Empty;
        public string DefaultOfficialModelId { get; set; } = "deepseek-v3.2";
        public int EnergyBalance { get; set; }

        public void Normalize(SmartTranslateConfig? legacySmartTranslate = null)
        {
            if (CustomModels == null)
            {
                CustomModels = new List<CustomAiModelConfig>();
            }

            if (OfficialModels == null)
            {
                OfficialModels = new List<OfficialAiModelConfig>();
            }

            if (CustomModels.Count == 0
                && legacySmartTranslate != null
                && !string.IsNullOrWhiteSpace(legacySmartTranslate.Model)
                && !string.IsNullOrWhiteSpace(legacySmartTranslate.GetApiKey()))
            {
                var migrated = CustomAiModelConfig.FromSmartTranslate(legacySmartTranslate);
                if (!string.IsNullOrWhiteSpace(migrated.ModelId) || !string.IsNullOrWhiteSpace(migrated.Endpoint))
                {
                    CustomModels.Add(migrated);
                }
            }

            if (legacySmartTranslate != null
                && !string.IsNullOrWhiteSpace(legacySmartTranslate.VisionModel)
                && !string.IsNullOrWhiteSpace(legacySmartTranslate.VisionEndpoint)
                && !string.IsNullOrWhiteSpace(legacySmartTranslate.GetVisionApiKey())
                && !CustomModels.Any(item =>
                    string.Equals(item.Endpoint, legacySmartTranslate.VisionEndpoint, StringComparison.OrdinalIgnoreCase)
                    && string.Equals(item.ModelId, legacySmartTranslate.VisionModel, StringComparison.OrdinalIgnoreCase)))
            {
                CustomModels.Add(CustomAiModelConfig.FromSmartTranslateVision(legacySmartTranslate));
            }

            foreach (var model in CustomModels)
            {
                model.Normalize();
            }

            CustomModels = CustomModels
                .Where(item => !string.IsNullOrWhiteSpace(item.Id))
                .GroupBy(item => item.Id, StringComparer.OrdinalIgnoreCase)
                .Select(group => group.First())
                .ToList();

            var officialById = CreateDefaultOfficialModels()
                .ToDictionary(item => item.Id, StringComparer.OrdinalIgnoreCase);
            foreach (var model in OfficialModels)
            {
                model.Normalize();
                if (!string.IsNullOrWhiteSpace(model.Id))
                {
                    officialById[model.Id] = model;
                }
            }

            OfficialModels = officialById.Values.OrderBy(item => item.SortOrder).ToList();

            DefaultModelSource = string.Equals(DefaultModelSource, OfficialSource, StringComparison.OrdinalIgnoreCase)
                ? OfficialSource
                : CustomSource;

            if (string.IsNullOrWhiteSpace(DefaultCustomModelId) && CustomModels.Count > 0)
            {
                DefaultCustomModelId = CustomModels[0].Id;
            }

            if (!CustomModels.Any(item => string.Equals(item.Id, DefaultCustomModelId, StringComparison.OrdinalIgnoreCase)) && CustomModels.Count > 0)
            {
                DefaultCustomModelId = CustomModels[0].Id;
            }

            if (legacySmartTranslate != null)
            {
                if (string.IsNullOrWhiteSpace(legacySmartTranslate.SelectedTranslationCustomModelId))
                {
                    legacySmartTranslate.SelectedTranslationCustomModelId = CustomModels.FirstOrDefault(item => item.HasCapability(AiModelCapabilities.TextTranslate))?.Id ?? string.Empty;
                }

                if (string.IsNullOrWhiteSpace(legacySmartTranslate.SelectedOcrCustomModelId))
                {
                    legacySmartTranslate.SelectedOcrCustomModelId = CustomModels.FirstOrDefault(item => item.HasCapability(AiModelCapabilities.VisionOcr))?.Id ?? string.Empty;
                }
            }

            if (string.IsNullOrWhiteSpace(DefaultOfficialModelId)
                || !OfficialModels.Any(item => string.Equals(item.Id, DefaultOfficialModelId, StringComparison.OrdinalIgnoreCase)))
            {
                DefaultOfficialModelId = OfficialModels.Count == 0 ? string.Empty : OfficialModels[0].Id;
            }

            if (EnergyBalance < 0)
            {
                EnergyBalance = 0;
            }
        }

        public CustomAiModelConfig? GetDefaultCustomModel()
        {
            return CustomModels.FirstOrDefault(item => item.Enabled && string.Equals(item.Id, DefaultCustomModelId, StringComparison.OrdinalIgnoreCase))
                ?? CustomModels.FirstOrDefault(item => item.Enabled);
        }

        public OfficialAiModelConfig? GetDefaultOfficialModel()
        {
            return OfficialModels.FirstOrDefault(item => item.Enabled && string.Equals(item.Id, DefaultOfficialModelId, StringComparison.OrdinalIgnoreCase))
                ?? OfficialModels.FirstOrDefault(item => item.Enabled);
        }

        public static List<OfficialAiModelConfig> CreateDefaultOfficialModels()
        {
            return new List<OfficialAiModelConfig>
            {
                new OfficialAiModelConfig("deepseek-v3.2", "DeepSeek", "DeepSeek-V3.2", "deepseek-v3.2", 1, 10),
                new OfficialAiModelConfig("deepseek-r1", "DeepSeek", "DeepSeek-R1", "deepseek-r1", 1, 20),
                new OfficialAiModelConfig("doubao-1.5", "豆包", "豆包 1.5", "doubao-1.5", 1, 30),
                new OfficialAiModelConfig("qwen3", "阿里云", "千问3", "qwen3", 1, 40),
                new OfficialAiModelConfig("glm-4.7", "智谱", "智谱 GLM4.7", "glm-4.7", 1, 50),
                new OfficialAiModelConfig("deepseek-v4-pro", "DeepSeek", "DeepSeek-V4-Pro", "deepseek-v4-pro", 3, 60),
                new OfficialAiModelConfig("deepseek-v4-flash", "DeepSeek", "DeepSeek-V4-Flash", "deepseek-v4-flash", 1, 70)
            };
        }
    }

    public sealed class CustomAiModelConfig
    {
        public string Id { get; set; } = Guid.NewGuid().ToString("N");
        public string Provider { get; set; } = "OpenAI";
        public string DisplayName { get; set; } = string.Empty;
        public string ModelId { get; set; } = string.Empty;
        public string Endpoint { get; set; } = string.Empty;
        public string ApiFormat { get; set; } = "OpenAI";
        public string ApiKeyProtected { get; set; } = string.Empty;
        public string HttpProxy { get; set; } = string.Empty;
        public List<string> Capabilities { get; set; } = new List<string> { AiModelCapabilities.TextTranslate };
        public List<AiModelMappingConfig> ModelMappings { get; set; } = new List<AiModelMappingConfig>();
        public bool Enabled { get; set; } = true;
        public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
        public DateTime UpdatedAtUtc { get; set; } = DateTime.UtcNow;

        public static CustomAiModelConfig FromSmartTranslate(SmartTranslateConfig config)
        {
            var model = new CustomAiModelConfig
            {
                Id = "smart-translate-default",
                Provider = string.IsNullOrWhiteSpace(config.Provider) ? "OpenAI" : config.Provider.Trim(),
                DisplayName = string.IsNullOrWhiteSpace(config.Model) ? "默认自定义模型" : config.Model.Trim(),
                ModelId = (config.Model ?? string.Empty).Trim(),
                Endpoint = (config.Endpoint ?? string.Empty).Trim(),
                ApiFormat = "OpenAI",
                Capabilities = new List<string> { AiModelCapabilities.TextTranslate },
                ModelMappings = CreateDefaultModelMappings(config.Model ?? string.Empty),
                Enabled = true,
                CreatedAtUtc = DateTime.UtcNow,
                UpdatedAtUtc = DateTime.UtcNow
            };
            model.SetApiKey(config.GetApiKey());
            return model;
        }

        public static CustomAiModelConfig FromSmartTranslateVision(SmartTranslateConfig config)
        {
            var model = new CustomAiModelConfig
            {
                Id = "smart-translate-vision",
                Provider = string.IsNullOrWhiteSpace(config.VisionProvider) ? "OpenAI" : config.VisionProvider.Trim(),
                DisplayName = string.IsNullOrWhiteSpace(config.VisionModel) ? "Vision OCR" : config.VisionModel.Trim(),
                ModelId = (config.VisionModel ?? string.Empty).Trim(),
                Endpoint = (config.VisionEndpoint ?? string.Empty).Trim(),
                ApiFormat = "OpenAI",
                Capabilities = new List<string> { AiModelCapabilities.VisionOcr },
                ModelMappings = CreateDefaultModelMappings(config.VisionModel ?? string.Empty),
                Enabled = true,
                CreatedAtUtc = DateTime.UtcNow,
                UpdatedAtUtc = DateTime.UtcNow
            };
            model.SetApiKey(config.GetVisionApiKey());
            return model;
        }

        public void Normalize()
        {
            Id = string.IsNullOrWhiteSpace(Id) ? Guid.NewGuid().ToString("N") : Id.Trim();
            Provider = string.IsNullOrWhiteSpace(Provider) ? "OpenAI" : Provider.Trim();
            ModelId = (ModelId ?? string.Empty).Trim();
            Endpoint = (Endpoint ?? string.Empty).Trim();
            ApiFormat = "OpenAI";
            ApiKeyProtected = (ApiKeyProtected ?? string.Empty).Trim();
            HttpProxy = (HttpProxy ?? string.Empty).Trim();
            Capabilities = NormalizeCapabilities(Capabilities);
            ModelMappings = NormalizeModelMappings(ModelMappings, ModelId);
            DisplayName = string.IsNullOrWhiteSpace(DisplayName)
                ? (string.IsNullOrWhiteSpace(ModelId) ? Provider : ModelId)
                : DisplayName.Trim();
            if (CreatedAtUtc == default(DateTime))
            {
                CreatedAtUtc = DateTime.UtcNow;
            }

            if (UpdatedAtUtc == default(DateTime))
            {
                UpdatedAtUtc = DateTime.UtcNow;
            }
        }

        public string GetApiKey()
        {
            return ProtectedConfigSecret.Unprotect(ApiKeyProtected);
        }

        public void SetApiKey(string apiKey)
        {
            ApiKeyProtected = ProtectedConfigSecret.Protect(apiKey);
            UpdatedAtUtc = DateTime.UtcNow;
        }

        public string GetMaskedApiKey()
        {
            var apiKey = GetApiKey();
            if (apiKey.Length <= 8)
            {
                return string.IsNullOrWhiteSpace(apiKey) ? string.Empty : "********";
            }

            return apiKey.Substring(0, 3) + "..." + apiKey.Substring(apiKey.Length - 4);
        }

        public bool HasCapability(string capability)
        {
            return Capabilities != null && Capabilities.Any(item => string.Equals(item, capability, StringComparison.OrdinalIgnoreCase));
        }

        private static List<string> NormalizeCapabilities(List<string>? capabilities)
        {
            var values = (capabilities ?? new List<string>())
                .Select(AiModelCapabilities.Normalize)
                .Where(item => !string.IsNullOrWhiteSpace(item))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();

            if (values.Count == 0)
            {
                values.Add(AiModelCapabilities.TextTranslate);
            }

            return values;
        }

        private static List<AiModelMappingConfig> CreateDefaultModelMappings(string modelId)
        {
            var text = (modelId ?? string.Empty).Trim();
            return string.IsNullOrWhiteSpace(text)
                ? new List<AiModelMappingConfig>()
                : new List<AiModelMappingConfig> { new AiModelMappingConfig(text, text, 0) };
        }

        private static List<AiModelMappingConfig> NormalizeModelMappings(List<AiModelMappingConfig>? mappings, string modelId)
        {
            var values = (mappings ?? new List<AiModelMappingConfig>())
                .Where(item => item != null)
                .Select(item =>
                {
                    item.Normalize();
                    return item;
                })
                .Where(item => !string.IsNullOrWhiteSpace(item.RequestModel))
                .GroupBy(item => item.RequestModel, StringComparer.OrdinalIgnoreCase)
                .Select(group => group.First())
                .ToList();

            var primaryModel = (modelId ?? string.Empty).Trim();
            if (!string.IsNullOrWhiteSpace(primaryModel)
                && !values.Any(item => string.Equals(item.RequestModel, primaryModel, StringComparison.OrdinalIgnoreCase)))
            {
                values.Insert(0, new AiModelMappingConfig(primaryModel, primaryModel, 0));
            }

            return values;
        }

        private static string NormalizeApiFormat(string value) => "OpenAI";
    }

    public sealed class AiModelMappingConfig
    {
        public AiModelMappingConfig()
        {
        }

        public AiModelMappingConfig(string displayName, string requestModel, int contextWindow)
        {
            DisplayName = displayName;
            RequestModel = requestModel;
            ContextWindow = contextWindow;
        }

        public string DisplayName { get; set; } = string.Empty;
        public string RequestModel { get; set; } = string.Empty;
        public int ContextWindow { get; set; }

        public void Normalize()
        {
            DisplayName = string.IsNullOrWhiteSpace(DisplayName) ? RequestModel : DisplayName.Trim();
            RequestModel = (RequestModel ?? string.Empty).Trim();
            if (ContextWindow < 0)
            {
                ContextWindow = 0;
            }
        }
    }

    public static class AiModelCapabilities
    {
        public const string TextTranslate = "TextTranslate";
        public const string VisionOcr = "VisionOcr";
        public const string TextToImage = "TextToImage";
        public const string ImageToImage = "ImageToImage";
        public const string ImageEdit = "ImageEdit";
        public const string BackgroundRemoval = "BackgroundRemoval";
        public const string ImageUpscale = "ImageUpscale";
        public const string Vectorize = "Vectorize";

        public static readonly string[] All =
        {
            TextTranslate,
            VisionOcr,
            TextToImage,
            ImageToImage,
            ImageEdit,
            BackgroundRemoval,
            ImageUpscale,
            Vectorize
        };

        public static string Normalize(string value)
        {
            var text = (value ?? string.Empty).Trim();
            if (string.Equals(text, "Translate", StringComparison.OrdinalIgnoreCase)
                || string.Equals(text, "Translation", StringComparison.OrdinalIgnoreCase)
                || string.Equals(text, "文字翻译", StringComparison.OrdinalIgnoreCase)
                || string.Equals(text, "文字翻译", StringComparison.OrdinalIgnoreCase))
            {
                return TextTranslate;
            }

            if (string.Equals(text, "OCR", StringComparison.OrdinalIgnoreCase)
                || string.Equals(text, "VisionOCR", StringComparison.OrdinalIgnoreCase)
                || string.Equals(text, "视觉 OCR", StringComparison.OrdinalIgnoreCase)
                || string.Equals(text, "视觉OCR", StringComparison.OrdinalIgnoreCase)
                || string.Equals(text, "视觉 OCR", StringComparison.OrdinalIgnoreCase))
            {
                return VisionOcr;
            }

            return All.FirstOrDefault(item => string.Equals(item, text, StringComparison.OrdinalIgnoreCase)) ?? string.Empty;
        }
    }

    public sealed class OfficialAiModelConfig
    {
        public OfficialAiModelConfig()
        {
        }

        public OfficialAiModelConfig(string id, string provider, string displayName, string modelId, int energyCost, int sortOrder)
        {
            Id = id;
            Provider = provider;
            DisplayName = displayName;
            ModelId = modelId;
            EnergyCost = energyCost;
            SortOrder = sortOrder;
            Enabled = true;
        }

        public string Id { get; set; } = string.Empty;
        public string Provider { get; set; } = string.Empty;
        public string DisplayName { get; set; } = string.Empty;
        public string ModelId { get; set; } = string.Empty;
        public int EnergyCost { get; set; } = 1;
        public bool Enabled { get; set; } = true;
        public int SortOrder { get; set; }

        public void Normalize()
        {
            Id = (Id ?? string.Empty).Trim();
            Provider = (Provider ?? string.Empty).Trim();
            DisplayName = string.IsNullOrWhiteSpace(DisplayName) ? ModelId : DisplayName.Trim();
            ModelId = (ModelId ?? string.Empty).Trim();
            if (EnergyCost < 1)
            {
                EnergyCost = 1;
            }
        }
    }

    internal static class ProtectedConfigSecret
    {
        public static string Unprotect(string protectedValue)
        {
            if (string.IsNullOrWhiteSpace(protectedValue))
            {
                return string.Empty;
            }

            try
            {
                var protectedBytes = Convert.FromBase64String(protectedValue);
                var bytes = ProtectedData.Unprotect(protectedBytes, null, DataProtectionScope.CurrentUser);
                return Encoding.UTF8.GetString(bytes);
            }
            catch
            {
                return string.Empty;
            }
        }

        public static string Protect(string value)
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                return string.Empty;
            }

            var bytes = Encoding.UTF8.GetBytes(value.Trim());
            var protectedBytes = ProtectedData.Protect(bytes, null, DataProtectionScope.CurrentUser);
            return Convert.ToBase64String(protectedBytes);
        }
    }

    public sealed class WindowPositionConfig
    {
        public double Left { get; set; }
        public double Top { get; set; }
    }
}
