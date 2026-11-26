using System;
using System.IO;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Moyu.Cdr.Tests
{
    [TestClass]
    public sealed class AddonHostWindowBoundaryContractTests
    {
        [TestMethod]
        public void BrandAiModelDialogUsesTwoColumnProviderCardsAndBackNavigation()
        {
            var source = ReadAddonDockPanelHostSource();
            var showEditor = ExtractMethod(source, "private void ShowBrandAiModelEditor(CustomAiModelConfig? existing)");
            var ensureDialog = ExtractMethod(source, "private Window EnsureBrandAiModelDialogWindow()");
            var refreshDialog = ExtractMethod(source, "private void RefreshBrandAiModelDialogContent()");
            var homePage = ExtractMethod(source, "private UIElement CreateBrandAiModelAddDrawer()");
            var customTile = ExtractMethod(source, "private UIElement CreateBrandAiCustomModelTile(");
            var providerGrid = ExtractMethod(source, "private UIElement CreateBrandAiProviderGrid(");
            var providerTile = ExtractMethod(source, "private UIElement CreateBrandAiProviderTile(BrandAiProviderTemplate provider)");
            var entryTile = ExtractMethod(source, "private Button CreateBrandAiEntryTile(");
            var detailPage = ExtractMethod(source, "private UIElement CreateBrandAiModelEditDrawer(CustomAiModelConfig? existing, BrandAiProviderTemplate? entryProvider)");
            var providerLogo = ExtractMethod(source, "private FrameworkElement CreateBrandAiProviderLogo(");
            var tileLogo = ExtractMethod(source, "private Border CreateBrandAiTileLogo(");
            var accentColor = ExtractMethod(source, "private Color GetBrandAiProviderAccentColor(");
            var drawerShell = ExtractMethod(source, "private UIElement CreateBrandAiDrawerShell(string title, UIElement content, UIElement? footer, bool showBack = false, Action? onBack = null)");
            var closeDrawer = ExtractMethod(source, "private void CloseBrandAiModelDrawer()");
            var saveConfig = ExtractMethod(source, "private void SaveConfig()");

            StringAssert.Contains(showEditor, "EnsureBrandAiModelDialogWindow()");
            StringAssert.Contains(showEditor, "ShowDialog()");
            StringAssert.Contains(showEditor, "BrandAiModelDialogPage.Home");
            StringAssert.Contains(showEditor, "BrandAiModelDialogPage.Detail");

            StringAssert.Contains(ensureDialog, "Width = BrandAiModelDialogWidth");
            StringAssert.Contains(ensureDialog, "SizeToContent = SizeToContent.Height");
            StringAssert.Contains(ensureDialog, "AllowsTransparency = true");
            StringAssert.Contains(ensureDialog, "dialog.Content = CreateBrandAiModelEditorDrawer()");

            StringAssert.Contains(refreshDialog, "dialog.Content = CreateBrandAiModelEditorDrawer()");
            StringAssert.Contains(refreshDialog, "MaxHeight = Math.Max(480, SystemParameters.WorkArea.Height - 48)");

            StringAssert.Contains(homePage, "new StackPanel");
            StringAssert.Contains(homePage, "CreateBrandAiCustomModelTile(providerItems)");
            StringAssert.Contains(homePage, "CreateBrandAiProviderGrid(providerItems)");
            Assert.IsFalse(homePage.Contains("CreateBrandAiProviderCollapsedRow"), "The popup home page must not use the old inline drawer accordion layout.");

            StringAssert.Contains(customTile, "CreateBrandAiTileLogo(\"LayoutFour\"");
            StringAssert.Contains(customTile, "ShowBrandAiModelCustomDetail()");
            StringAssert.Contains(customTile, "40,");

            StringAssert.Contains(providerGrid, "index += 2");
            StringAssert.Contains(providerGrid, "new GridLength(8)");
            StringAssert.Contains(providerGrid, "CreateBrandAiProviderTile(providerItems[index])");

            StringAssert.Contains(providerTile, "ShowBrandAiModelProviderDetail(provider.Provider)");
            StringAssert.Contains(providerTile, "40,");
            StringAssert.Contains(providerTile, "CreateBrandAiEntryTile(");
            StringAssert.Contains(providerTile, "CreateBrandAiProviderLogo(provider)");
            Assert.IsFalse(providerTile.Contains("provider.ModelId"), "Popup home provider cards should show provider only, not the default model.");

            StringAssert.Contains(entryTile, "Height = height");
            StringAssert.Contains(entryTile, "new GridLength(28)");
            StringAssert.Contains(entryTile, "CreateBrandChevron()");
            StringAssert.Contains(entryTile, "CornerRadius = new CornerRadius(4)");
            StringAssert.Contains(entryTile, "BorderThickness = new Thickness(0)");
            StringAssert.Contains(entryTile, "frame.BorderBrush = Brushes.Transparent");
            Assert.IsFalse(entryTile.Contains("BrandTitleSelectorMenuBorder"), "Provider cards should not show a border on hover.");

            StringAssert.Contains(detailPage, "CreateBrandAiDrawerShell(");
            StringAssert.Contains(detailPage, "customMode");
            StringAssert.Contains(detailPage, "CreateBrandAiEndpointField(");
            StringAssert.Contains(source, "_brandAiModelDialogEntryProvider = selected");
            StringAssert.Contains(detailPage, "entryProvider?.Provider ?? providerItems.FirstOrDefault()?.Provider ?? \"OpenAI\"");
            StringAssert.Contains(detailPage, "existing == null && entryProvider != null");
            StringAssert.Contains(detailPage, "applyingProviderTemplate");
            StringAssert.Contains(detailPage, "模型 ID");
            StringAssert.Contains(detailPage, "remoteModels");
            StringAssert.Contains(detailPage, "CreateBrandAiDefaultMappings");
            StringAssert.Contains(detailPage, "true, () =>");
            StringAssert.Contains(detailPage, "CreateBrandAiEditDrawerFooter(");
            StringAssert.Contains(detailPage, "TestBrandAiModelConnectionAsync");
            StringAssert.Contains(detailPage, "连接失败");
            StringAssert.Contains(detailPage, "连接成功");
            StringAssert.Contains(detailPage, "配置已保存");
            StringAssert.Contains(detailPage, "CreateBrandAiAdvancedSection(");
            StringAssert.Contains(detailPage, "CreateBrandAiCapabilitySelector(capabilityChecks)");
            StringAssert.Contains(detailPage, "Capabilities = ReadBrandAiCapabilitySelections(capabilityChecks)");
            StringAssert.Contains(detailPage, "ModelMappings = ReadBrandAiModelMappings(mappings, modelId)");
            StringAssert.Contains(detailPage, "CreateBrandAiEndpointField(endpointBox, fullUrlSwitch");
            StringAssert.Contains(detailPage, "CreateBrandAiModelIdField(modelIdBox");
            StringAssert.Contains(detailPage, "FetchBrandAiModelsAsync");
            StringAssert.Contains(detailPage, "ProbeBrandAiEndpointAsync");
            StringAssert.Contains(detailPage, "fullUrlSwitch.IsChecked = IsBrandAiFullUrlEndpoint");
            StringAssert.Contains(source, "ShowBrandAiModelPicker");
            StringAssert.Contains(source, "云端获取");
            StringAssert.Contains(source, "映射模型");
            StringAssert.Contains(source, "获取模型列表");
            StringAssert.Contains(source, "CreateBrandAiCapabilityChip");
            StringAssert.Contains(source, "TryDragWindow(_brandAiModelDialogWindow)");
            StringAssert.Contains(detailPage, "CreateBrandAiModelComboBox");
            StringAssert.Contains(detailPage, "CreateBrandAiModelApiKeyField");
            Assert.IsFalse(detailPage.Contains("temperatureBox"), "Advanced settings should only keep HTTP proxy and model mappings.");
            Assert.IsFalse(detailPage.Contains("maxOutputBox"), "Advanced settings should only keep HTTP proxy and model mappings.");
            Assert.IsFalse(detailPage.Contains("timeoutBox"), "Advanced settings should only keep HTTP proxy and model mappings.");

            StringAssert.Contains(providerLogo, "GetBrandAiProviderIconName(provider.Provider)");
            StringAssert.Contains(providerLogo, "CreateBrandAiTileLogo(");
            StringAssert.Contains(providerLogo, "GetBrandAiProviderAccentColor(provider.Provider)");
            StringAssert.Contains(tileLogo, "CreateIconParkIcon");
            StringAssert.Contains(tileLogo, "Width = 24");
            StringAssert.Contains(tileLogo, "Background = new SolidColorBrush(DockPalette.PopupBackground(_isLightTheme))");
            StringAssert.Contains(accentColor, "DeepSeek");
            StringAssert.Contains(source, "new BrandAiProviderTemplate(\"MiniMax\", \"MiniMax\", \"MiniMax-M3\"");
            StringAssert.Contains(source, "Add(\"deepseek-v4-pro\")");
            StringAssert.Contains(source, "Add(\"deepseek-v4-flash\")");
            StringAssert.Contains(source, "https://api.moonshot.ai/v1/chat/completions");
            Assert.IsFalse(source.Contains("Add(\"DeepSeek-V4-Pro\")"), "DeepSeek model menu must use provider API model ids, not display names.");
            Assert.IsFalse(source.Contains("Add(\"DeepSeek-V4-Flash\")"), "DeepSeek model menu must use provider API model ids, not display names.");
            Assert.IsFalse(source.Contains("https://api.moonshot.cn/v1/chat/completions"), "Kimi provider template should use the current Moonshot API host.");
            Assert.IsFalse(providerLogo.Contains("Substring"), "AI provider cards should use icons, not letter blocks.");
            Assert.IsFalse(providerLogo.Contains("new TextBlock"), "AI provider cards should not fall back to text icons.");
            StringAssert.Contains(closeDrawer, "_brandAiModelDialogPage = BrandAiModelDialogPage.Home");
            StringAssert.Contains(closeDrawer, "_brandAiModelDialogCustomMode = false");
            StringAssert.Contains(closeDrawer, "_brandAiModelDialogWindow.Close()");
            StringAssert.Contains(saveConfig, "NativeToolCommandExecutor.UpdateAiModelsConfig(_config.AiModels)");
        }

        private static string ReadAddonDockPanelHostSource()
        {
            var directory = new DirectoryInfo(AppDomain.CurrentDomain.BaseDirectory);
            while (directory != null)
            {
                var candidate = Path.Combine(directory.FullName, "src", "Host", "Addons", "AddonDockPanelHost.cs");
                if (File.Exists(candidate))
                {
                    return File.ReadAllText(candidate);
                }

                directory = directory.Parent;
            }

            Assert.Fail("Cannot locate src/Host/Addons/AddonDockPanelHost.cs from test output directory.");
            return string.Empty;
        }

        private static string ExtractMethod(string source, string signature)
        {
            var start = source.IndexOf(signature, StringComparison.Ordinal);
            Assert.IsTrue(start >= 0, "Missing signature: " + signature);
            var brace = source.IndexOf('{', start);
            Assert.IsTrue(brace > start, "Missing method body for: " + signature);
            var depth = 0;
            for (var i = brace; i < source.Length; i++)
            {
                if (source[i] == '{')
                {
                    depth++;
                }
                else if (source[i] == '}')
                {
                    depth--;
                    if (depth == 0)
                    {
                        return source.Substring(start, i - start + 1);
                    }
                }
            }

            Assert.Fail("Unbalanced braces for: " + signature);
            return string.Empty;
        }
    }
}



