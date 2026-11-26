using System;
using System.IO;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Moyu.Cdr.Tests
{
    [TestClass]
    public sealed class SmartTranslateUiContractTests
    {
        [TestMethod]
        public void SmartTranslateSettingsSelectsModelsFromAiModelCenter()
        {
            var source = ReadSource("src", "Host", "NativePanels", "Panels", "SmartTranslatePanel.cs");
            var executorSource = ReadSource("src", "Host", "NativePanels", "NativeToolCommandExecutor.cs");
            var windowSource = ReadSource("src", "Host", "NativePanels", "NativeToolWindow.cs");
            var statusSource = ReadSource("src", "Host", "NativePanels", "Components", "MoyuStatusPresenter.cs");
            var settingsStart = source.IndexOf("private UIElement CreateSettingsDrawerContentV2()", StringComparison.Ordinal);
            var settingsEnd = source.IndexOf("private UIElement CreateHistoryDrawerContentV2()", settingsStart, StringComparison.Ordinal);
            Assert.IsTrue(settingsStart >= 0 && settingsEnd > settingsStart, "Settings drawer boundary must be stable.");
            var settingsDrawer = source.Substring(settingsStart, settingsEnd - settingsStart);

            StringAssert.Contains(source, "INativeToolFooterPanel");
            StringAssert.Contains(source, "Content = CreateOcrOnlyPanelLayout();");
            StringAssert.Contains(source, "开始识别并原位生成");
            StringAssert.Contains(source, "开始区域识别");
            StringAssert.Contains(source, "CreateOcrWritebackModeControl()");
            StringAssert.Contains(source, "CreateOcrProgressOverlay()");
            StringAssert.Contains(source, "RunOcrAsync()");
            StringAssert.Contains(source, "CancelOcrAsync()");
            StringAssert.Contains(source, "LoadOcrFontsAsync()");
            StringAssert.Contains(source, "Actions.FontManagerReadAvailableFonts");
            StringAssert.Contains(source, "OcrInputMode");
            StringAssert.Contains(source, "OcrAutoCorrect");
            StringAssert.Contains(source, "[\"autoCorrect\"] = _config.SmartTranslate.OcrAutoCorrect");
            StringAssert.Contains(source, "CreateFooterActions(Action<string, UIElement> openDrawer)");
            StringAssert.Contains(source, "CreateSettingsDrawerContentV2()");
            StringAssert.Contains(source, "CreateOcrEngineCombo()");
            StringAssert.Contains(source, "SmartTranslateEngineOption.FromLocalOcr()");
            StringAssert.Contains(source, "OcrEngineOptions.RapidOcr");
            StringAssert.Contains(source, "ResolveInitialOcrEngineOption");
            StringAssert.Contains(source, "CreateSmartTranslateModelChoices(AiModelCapabilities.VisionOcr)");
            StringAssert.Contains(source, "SelectedOcrCustomModelId");
            StringAssert.Contains(source, "ApplySmartTranslateModelChoice(selectedOcrOption.Model, true)");
            StringAssert.Contains(source, "[\"fontName\"] = _typographyFontName");
            StringAssert.Contains(source, "[\"textColor\"] = _typographyColor");
            StringAssert.Contains(source, "recognitionMode");
            StringAssert.Contains(source, "alreadyText");
            StringAssert.Contains(source, "RequestStatus(string message, NativeToolStatusKind kind)");
            StringAssert.Contains(source, "StatusRequested?.Invoke(");

            StringAssert.Contains(windowSource, "content is INativeToolFooterPanel footerPanel");
            StringAssert.Contains(windowSource, "_statusPresenter.SetLeadingContent(_footerPanel.CreateFooterActions(ShowFooterDrawer));");
            StringAssert.Contains(windowSource, "CreateFooterDrawerHost()");
            StringAssert.Contains(windowSource, "ShowFooterDrawer(string title, UIElement content)");
            StringAssert.Contains(windowSource, "CloseFooterDrawer()");
            StringAssert.Contains(statusSource, "SetLeadingContent(UIElement content)");
            StringAssert.Contains(statusSource, "StatusLine.HorizontalAlignment = HorizontalAlignment.Right;");

            StringAssert.Contains(source, "CreateSmartTranslateModelChoices(string capability)");
            StringAssert.Contains(source, "_config.AiModels.CustomModels");
            StringAssert.Contains(source, "_config.SmartTranslate.ApiFormat = \"OpenAI\";");
            StringAssert.Contains(source, "_config.SmartTranslate.ApiKeyProtected = model.ApiKeyProtected;");
            StringAssert.Contains(source, "NativeToolCommandExecutor.UpdateSmartTranslateConfig(_config.SmartTranslate);");
            StringAssert.Contains(source, "[\"provider\"] = _config.SmartTranslate.Provider");
            StringAssert.Contains(source, "[\"endpoint\"] = _config.SmartTranslate.Endpoint");
            StringAssert.Contains(source, "[\"model\"] = _config.SmartTranslate.Model");
            StringAssert.Contains(source, "[\"apiFormat\"] = \"OpenAI\"");
            StringAssert.Contains(executorSource, "s_config.SmartTranslate.SelectedOcrCustomModelId = smartTranslate.SelectedOcrCustomModelId;");
            StringAssert.Contains(executorSource, "public static void UpdateAiModelsConfig(AiModelsConfig aiModels)");
            StringAssert.Contains(executorSource, "s_config.AiModels = aiModels;");
            StringAssert.Contains(executorSource, "s_config.SmartTranslate.ApiFormat = \"OpenAI\";");
            StringAssert.Contains(executorSource, "logPayload[property.Name] = \"<redacted>\";");

            StringAssert.Contains(source, "CreateTypographyCombo(");
            StringAssert.Contains(source, "CreateColorSwatch()");
            StringAssert.Contains(source, "MoyuInputStepper.Create(textBox, upButton, downButton, CompactControlHeight)");
            StringAssert.Contains(source, "CreatePointsCapsuleContent()");
            StringAssert.Contains(executorSource, "public static void UpdateSmartTranslateConfig(SmartTranslateConfig smartTranslate)");

            Assert.IsFalse(source.Contains("CreatePanelFooter()"), "Smart Translate footer controls must live in the native bottom status bar.");
            Assert.IsFalse(source.Contains("CreateOcrResultPanel()"), "OCR workbench must not render a text-result preview area.");
            Assert.IsFalse(source.Contains("_footerStatusText"), "Status text is owned by MoyuStatusPresenter.");
            Assert.IsFalse(source.Contains("_footerStatusDot"), "Status dot is owned by MoyuStatusPresenter.");
            Assert.IsFalse(source.Contains("sections.Children.Add(CreateModelConfigSection("), "Smart Translate settings should not host model access forms.");
            Assert.IsFalse(settingsDrawer.Contains("CreateDialogPasswordBox(_config.SmartTranslate.GetApiKey())"), "Smart Translate settings should not edit API keys.");
            Assert.IsFalse(settingsDrawer.Contains("CreateDialogPasswordBox(_config.SmartTranslate.GetVisionApiKey())"), "Smart Translate settings should not edit vision API keys.");
            Assert.IsFalse(source.Contains("PaddleOCR"), "Smart Translate settings must not expose local PaddleOCR.");
            Assert.IsFalse(source.Contains("glm-4-flash-250414"), "Smart Translate settings must not expose built-in official models yet.");
            Assert.IsFalse(source.Contains("text/chatcompletion_v2"), "MiniMax must use the OpenAI-compatible chat completions endpoint.");
            Assert.IsFalse(source.Contains("SelectMany(item => item.Models"), "Smart Translate settings should not flatten provider model lists.");
            Assert.IsFalse(settingsDrawer.Contains("CreateSmartTranslateSettingRow(\"OCR "), "Smart Translate settings should only expose engine choices, not device tuning.");
            Assert.IsFalse(source.Contains("CreateFooterNavButton(\"History\""), "OCR-only panel should not expose history from the footer.");
            Assert.IsFalse(settingsDrawer.Contains("ApplySmartTranslateModelChoice(selectedTranslationOption.Model, false)"), "OCR-only settings should not expose translation engine selection.");
        }
        [TestMethod]
        public void SmartTranslateSplitDividerDoesNotUseHoverShell()
        {
            var source = ReadSource("src", "Host", "NativePanels", "Panels", "SmartTranslatePanel.cs");
            var methodStart = source.IndexOf("private FrameworkElement CreateSplitDividerHalf", StringComparison.Ordinal);
            Assert.IsTrue(methodStart >= 0, "CreateSplitDividerHalf must exist.");

            var methodEnd = source.IndexOf("private UIElement CreateQuickSourceControls", methodStart, StringComparison.Ordinal);
            Assert.IsTrue(methodEnd > methodStart, "CreateSplitDividerHalf boundary must be stable.");

            var method = source.Substring(methodStart, methodEnd - methodStart);
            Assert.IsFalse(method.Contains("MouseEnter"), "Split collapse controls must not show a hover shell.");
            Assert.IsFalse(method.Contains("MoyuBgHover"), "Split collapse controls must not use hover background.");
        }

        [TestMethod]
        public void SmartTranslateFooterDrawersUsePlainSelectorAndPersistSettings()
        {
            var source = ReadSource("src", "Host", "NativePanels", "Panels", "SmartTranslatePanel.cs");
            var configSource = ReadSource("src", "Infrastructure", "Config", "PluginConfig.cs");

            var selectorStart = source.IndexOf("private FrameworkElement CreateDrawerPageSelector", StringComparison.Ordinal);
            Assert.IsTrue(selectorStart >= 0, "CreateDrawerPageSelector must exist.");
            var selectorEnd = source.IndexOf("private UIElement CreateSettingsDrawerPage", selectorStart, StringComparison.Ordinal);
            Assert.IsTrue(selectorEnd > selectorStart, "CreateDrawerPageSelector boundary must be stable.");
            var selector = source.Substring(selectorStart, selectorEnd - selectorStart);
            StringAssert.Contains(selector, "NativeIconPark.Create(\"Up\"");
            StringAssert.Contains(selector, "NativeIconPark.Create(\"Down\"");
            StringAssert.Contains(selector, "MoyuContextMenu");
            StringAssert.Contains(selector, "new Thickness(16, 0, 0, 0)");
            StringAssert.Contains(selector, "NativeIconPark.Create(\"Up\", 9");
            StringAssert.Contains(selector, "NativeIconPark.Create(\"Down\", 9");
            StringAssert.Contains(selector, "HorizontalAlignment = HorizontalAlignment.Left");
            StringAssert.Contains(selector, "menu.VerticalOffset = 2;");
            StringAssert.Contains(selector, "menu.MinWidth = Math.Max(owner.ActualWidth, owner.MinWidth);");
            Assert.IsFalse(selector.Contains("menu.Width = menu.MinWidth;"), "Plain dropdown menu should grow to fit longer text instead of forcing trigger width.");
            Assert.IsFalse(selector.Contains("MoyuComboBox"), "Footer drawer selector should be plain text plus arrows, not a combo box shell.");
            Assert.IsFalse(selector.Contains("BorderThickness"), "Footer drawer selector should not draw an outer border.");
            Assert.IsFalse(selector.Contains("BorderBrush"), "Footer drawer selector should not draw an outline.");

            StringAssert.Contains(source, "sections.Children.Add(CreateDrawerGroup(\"引擎配置\"");
            StringAssert.Contains(source, "sections.Children.Add(CreateDrawerGroup(\"识别设置\"");
            StringAssert.Contains(source, "sections.Children.Add(CreateDrawerGroup(\"翻译设置\"");
            StringAssert.Contains(source, "sections.Children.Add(CreateDrawerGroup(\"当前内容\"");
            StringAssert.Contains(source, "sections.Children.Add(CreateDrawerGroup(\"历史记录\"");

            StringAssert.Contains(source, "CreatePersistentSwitch(_config.SmartTranslate.AutoDetectLanguage");
            StringAssert.Contains(source, "CreatePersistentSwitch(_config.SmartTranslate.PreserveLayoutFormat");
            StringAssert.Contains(source, "CreatePersistentSwitch(_config.SmartTranslate.AutoTranslateAfterOcr");
            StringAssert.Contains(source, "choice => ApplySmartTranslateModelChoice(choice, false)");
            StringAssert.Contains(source, "_config.SmartTranslate.SelectedOcrCustomModelId = model.Id;");
            StringAssert.Contains(source, "_config.SmartTranslate.SelectedTranslationCustomModelId = model.Id;");
            StringAssert.Contains(source, "SaveConfig();");

            StringAssert.Contains(configSource, "public bool AutoDetectLanguage { get; set; }");
            StringAssert.Contains(configSource, "public bool PreserveLayoutFormat { get; set; }");
            StringAssert.Contains(configSource, "public bool AutoTranslateAfterOcr { get; set; }");
            StringAssert.Contains(configSource, "public bool SmartCorrectionEnabled { get; set; }");
            StringAssert.Contains(configSource, "public string CorrectionLevel { get; set; }");
            StringAssert.Contains(configSource, "public string TranslationStyle { get; set; }");
            StringAssert.Contains(configSource, "public string ThemePreference { get; set; }");
            StringAssert.Contains(source, "_configStore.Save(_config);");
            StringAssert.Contains(source, "NativeToolCommandExecutor.UpdateSmartTranslateConfig(_config.SmartTranslate);");
        }

        [TestMethod]
        public void SmartTranslateCompactControlsAvoidClippedButtonContent()
        {
            var source = ReadSource("src", "Host", "NativePanels", "Panels", "SmartTranslatePanel.cs");

            StringAssert.Contains(source, "private readonly Border _writebackTargetButton;");
            StringAssert.Contains(source, "CreateWritebackTargetButton()");
            StringAssert.Contains(source, "return CreatePlainTextDropdownSelector(");
            StringAssert.Contains(source, "out _writebackTargetLabel");

            var toolbarStart = source.IndexOf("private UIElement CreateToolbar", StringComparison.Ordinal);
            var toolbarEnd = source.IndexOf("public UIElement CreateFooterActions", toolbarStart, StringComparison.Ordinal);
            Assert.IsTrue(toolbarStart >= 0 && toolbarEnd > toolbarStart, "CreateToolbar boundary must be stable.");
            var toolbar = source.Substring(toolbarStart, toolbarEnd - toolbarStart);
            StringAssert.Contains(toolbar, "new MoyuSegmentControl(");
            StringAssert.Contains(toolbar, "Height = CompactControlHeight");
            StringAssert.Contains(toolbar, "UseShellBorder = true");
            StringAssert.Contains(toolbar, "ButtonPadding = new Thickness(10, 0, 10, 0)");
            StringAssert.Contains(toolbar, "_captureSegment.View.Height = 32;");

            var miniStart = source.IndexOf("private Button CreateMiniActionButton", StringComparison.Ordinal);
            var miniEnd = source.IndexOf("private Button CreateLanguageButton", miniStart, StringComparison.Ordinal);
            Assert.IsTrue(miniStart >= 0 && miniEnd > miniStart, "CreateMiniActionButton boundary must be stable.");
            var mini = source.Substring(miniStart, miniEnd - miniStart);
            StringAssert.Contains(mini, "Height = 28");
            StringAssert.Contains(mini, "MinHeight = 28");

            var languageStart = source.IndexOf("private Button CreateLanguageButton", StringComparison.Ordinal);
            var languageEnd = source.IndexOf("private Button CreateInlineIconButton", languageStart, StringComparison.Ordinal);
            Assert.IsTrue(languageStart >= 0 && languageEnd > languageStart, "CreateLanguageButton boundary must be stable.");
            var language = source.Substring(languageStart, languageEnd - languageStart);
            StringAssert.Contains(language, "Height = CompactControlHeight");
            StringAssert.Contains(language, "MinHeight = CompactControlHeight");

            StringAssert.Contains(source, "root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(36) });");
            StringAssert.Contains(source, "Height = 32");
            StringAssert.Contains(source, "_targetLanguageButton.Height = 28;");
            StringAssert.Contains(source, "_targetLanguageButton.MinHeight = 28;");
        }

        [TestMethod]
        public void SmartTranslateUsesSystemScrollCaretAndStepperControls()
        {
            var source = ReadSource("src", "Host", "NativePanels", "Panels", "SmartTranslatePanel.cs");
            var formStyles = ReadSource("src", "Host", "NativePanels", "Styles", "NativeFormStyles.xaml");

            StringAssert.Contains(formStyles, "x:Key=\"MoyuTextArea\"");
            StringAssert.Contains(formStyles, "Style=\"{StaticResource MoyuOverlayScrollViewer}\"");
            StringAssert.Contains(formStyles, "<ScrollViewer MaxHeight=\"180\"");
            StringAssert.Contains(formStyles, "CaretBrush\" Value=\"{DynamicResource MoyuInputCaret}\"");

            StringAssert.Contains(source, "box.SetResourceReference(StyleProperty, \"MoyuTextArea\");");
            StringAssert.Contains(source, "box.SetResourceReference(TextBox.CaretBrushProperty, \"MoyuInputCaret\");");
            StringAssert.Contains(source, "MoyuRoundedCaret.SetIsEnabled(box, true);");
            StringAssert.Contains(source, "private readonly TextBox _offsetXTextBox;");
            StringAssert.Contains(source, "private readonly TextBox _offsetYTextBox;");
            StringAssert.Contains(source, "MoyuInputStepper.Create(textBox, upButton, downButton, CompactControlHeight)");
            StringAssert.Contains(source, "MoyuInputStepper.CreateStepButton(increase, action)");
            StringAssert.Contains(source, "StepOffsetValue(_offsetXTextBox");
            StringAssert.Contains(source, "StepOffsetValue(_offsetYTextBox");
            Assert.IsFalse(source.Contains("private Button CreateOffsetButton("), "X/Y offset controls must use MoyuInputStepper instead of custom plus/minus buttons.");
        }

        private static string ReadSource(params string[] relativeParts)
        {
            var root = AppDomain.CurrentDomain.BaseDirectory;
            for (var i = 0; i < 10; i++)
            {
                var candidate = Path.Combine(root, Path.Combine(relativeParts));
                if (File.Exists(candidate))
                {
                    return File.ReadAllText(candidate);
                }

                root = Path.GetFullPath(Path.Combine(root, ".."));
            }

            Assert.Fail("Unable to locate source file: " + Path.Combine(relativeParts));
            return string.Empty;
        }
    }
}
