using System;
using System.IO;
using System.Linq;
using System.Reflection;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Moyu.Cdr.Tests
{
    [TestClass]
    public sealed class FontManagerUiContractTests
    {
        [TestMethod]
        public void NativeToolWindowManagerRegistersFontManagementPanel()
        {
            var source = ReadSource("src", "Host", "NativePanels", "NativeToolWindowManager.cs");

            StringAssert.Contains(source, "public const string FontManagement = \"fontManagement\";");
            StringAssert.Contains(source, "case FontManagement:");
            StringAssert.Contains(source, "return new FontManagerPanel();");

            var windowSource = ReadSource("src", "Host", "NativePanels", "NativeToolWindow.cs");
            StringAssert.Contains(windowSource, "NativeToolWindowManager.FontManagement");
            StringAssert.Contains(windowSource, "return 420;");
            StringAssert.Contains(source, "public const string BatchReplaceFont = \"batchReplaceFont\";");
            StringAssert.Contains(source, "case BatchReplaceFont:");
            StringAssert.Contains(source, "return new BatchReplaceFontPanel();");
        }

        [TestMethod]
        public void LauncherExposesFontManagementWithoutPermanentDockButton()
        {
            var source = ReadSource("src", "Host", "Addons", "AddonDockPanelHost.cs");

            StringAssert.Contains(source, "new LauncherTool(NativeToolWindowManager.FontManagement, \"字体助手\", NativeToolWindowManager.FontManagement");
            StringAssert.Contains(source, "new LauncherTool(NativeToolWindowManager.BatchReplaceFont, \"批量替换字体\", NativeToolWindowManager.BatchReplaceFont");
            Assert.IsFalse(source.Contains("CreateDockButton(\"字体助手\""), "Font assistant must not be added as a permanent Dock button.");
            Assert.IsFalse(source.Contains("CreateDockButton(\"批量替换字体\""), "Batch replace font must not be added as a permanent Dock button.");
            StringAssert.Contains(source, "FontManagement");
            StringAssert.Contains(source, "BatchReplaceFont");
        }

        [TestMethod]
        public void FontManagerPanelUsesSharedNativeComponentsAndIconPark()
        {
            var source = ReadSource("src", "Host", "NativePanels", "Panels", "FontManagerPanel.cs");

            StringAssert.Contains(source, "CreateSourceSegmentSwitch()");
            StringAssert.Contains(source, "CreateSourceSegmentButton(\"本机\", 0)");
            StringAssert.Contains(source, "CreateSourceSegmentButton(\"收藏\", 1)");
            StringAssert.Contains(source, "CreateSourceSegmentButton(\"最近\", 2)");
            StringAssert.Contains(source, "CreateSourceSegmentButton(\"文档\", 3)");
            Assert.IsFalse(source.Contains("MoyuStatusPresenter"), "字体管理面板状态只能走 NativeToolWindow 页脚，不能再内嵌状态条。");
            StringAssert.Contains(source, "NativeIconPark.Create");
            StringAssert.Contains(source, "VirtualizingStackPanel.IsVirtualizingProperty");
            StringAssert.Contains(source, "MoyuOverlayListBox");
            StringAssert.Contains(source, "FilterTags");
            Assert.IsFalse(source.Contains("ShowCloudSyncPlaceholder"), "Font manager should not show the cloud sync control in the shortcut filter header.");
            StringAssert.Contains(source, "ShowAddFilterDialog");
            StringAssert.Contains(source, "NativeInputDialog.TryShow");
            StringAssert.Contains(source, "FontManagerReadAvailableFonts");
            StringAssert.Contains(source, "FontManagerReadDocumentFonts");
            StringAssert.Contains(source, "FontManagerReadSelectionText");
            StringAssert.Contains(source, "FontManagerApplyFont");
            StringAssert.Contains(source, "private const double PanelHeight = 700;");
            StringAssert.Contains(source, "Height = PanelHeight");
            StringAssert.Contains(source, "TextChanged += (sender, args) => OnSearchTextChanged()");
            StringAssert.Contains(source, "DispatcherTimer");
            StringAssert.Contains(source, "_searchRefreshTimer");
            StringAssert.Contains(source, "ScheduleFontListRefresh()");
            StringAssert.Contains(source, "Dispatcher.BeginInvoke");
            StringAssert.Contains(source, "ApplyFilterTagToSearch(tag)");
            StringAssert.Contains(source, "_searchTextBox.Text = searchText");
            StringAssert.Contains(source, "Text = \"搜索\"");
            Assert.IsFalse(source.Contains("Text = \"搜索字体\""), "搜索框占位文本应缩减为“搜索”。");
            StringAssert.Contains(source, "private const double CompactControlSize = 28;");
            StringAssert.Contains(source, "Height = CompactControlSize");
            StringAssert.Contains(source, "Width = CompactControlSize");
            StringAssert.Contains(source, "_searchClearButton");
            StringAssert.Contains(source, "ClearSearch");
            StringAssert.Contains(source, "_searchClearButton.Visibility = hasSearch ? Visibility.Visible : Visibility.Collapsed");
            StringAssert.Contains(source, "var shouldShowPlaceholder = !hasSearch && !_searchTextBox.IsKeyboardFocusWithin;");
            StringAssert.Contains(source, "placeholder.Visibility = shouldShowPlaceholder ? Visibility.Visible : Visibility.Collapsed;");
            StringAssert.Contains(source, "_searchTextBox.GotKeyboardFocus += (sender, args) => RefreshSearchPlaceholder();");
            StringAssert.Contains(source, "_searchTextBox.LostKeyboardFocus += (sender, args) => RefreshSearchPlaceholder();");
            StringAssert.Contains(source, "frame.MouseLeftButtonDown += (sender, args) =>");
            StringAssert.Contains(source, "Keyboard.Focus(_searchTextBox);");
            StringAssert.Contains(source, "Grid.SetColumn(_searchClearButton, 2)");
            Assert.IsFalse(source.Contains("CreateBareIconActionButton(\"搜索字体\", \"Search\""));
            StringAssert.Contains(source, "Grid.SetColumn(sourceSwitch, 1)");
            StringAssert.Contains(source, "CreateToolbarIconActionButton(\"刷新字体\", \"Refresh\", RefreshCurrentFontSource)");
            StringAssert.Contains(source, "CreateBareIconActionButton(\"取选中对象\", \"TablerArrowsMove\", ReadSelectionTextOnce, true)");
            StringAssert.Contains(source, "CreateBareIconActionButton(\"编辑预览文本\", \"Repair\", TogglePreviewEditMode)");
            StringAssert.Contains(source, "CreateBareIconActionButton(\"删除快捷筛选\", \"TablerBookmarkMinus\", ToggleDeleteFilterMode)");
            StringAssert.Contains(source, "CreateBareIconActionButton(\"添加快捷筛选\", \"TablerBookmarkPlus\", ShowAddFilterDialog)");
            StringAssert.Contains(source, "TextBox.CaretBrushProperty, \"MoyuInputCaret\"");
            StringAssert.Contains(source, "MoyuRoundedCaret.SetIsEnabled(textBox, true)");
            StringAssert.Contains(source, "MoyuRoundedCaret.SetWidth(textBox, 2)");
            StringAssert.Contains(source, "MoyuRoundedCaret.SetIsEnabled(editor, true)");
            StringAssert.Contains(source, "MoyuRoundedCaret.SetWidth(editor, 2)");
            Assert.IsFalse(source.Contains("TextBox.CaretBrushProperty, \"MoyuAccentPrimary\""), "字体助手局部输入框光标不能使用品牌色。");
            Assert.IsFalse(source.Contains("CreateBareIconActionButton(\"取选中对象\", \"Clipboard\""), "取选中对象必须使用 Tabler arrows-move。");
            Assert.IsFalse(source.Contains("CreateBareIconActionButton(\"编辑预览文本\", \"Text\""), "编辑预览文本必须使用 IconPark repair。");
            Assert.IsFalse(source.Contains("CreateBareIconActionButton(\"删除快捷筛选\", \"Delete\""), "删除快捷筛选必须使用 Tabler bookmark-minus。");
            Assert.IsFalse(source.Contains("CreateBareIconActionButton(\"添加快捷筛选\", \"Plus\""), "添加快捷筛选必须使用 Tabler bookmark-plus。");
            StringAssert.Contains(source, "private void RefreshCurrentFontSource()");
            StringAssert.Contains(source, "AnimateRefreshButton()");
            StringAssert.Contains(source, "private void AnimateRefreshButton()");
            StringAssert.Contains(source, "new RotateTransform(0)");
            StringAssert.Contains(source, "To = 360");
            StringAssert.Contains(source, "TimeSpan.FromMilliseconds(520)");
            StringAssert.Contains(source, "EasingMode = EasingMode.EaseInOut");
            StringAssert.Contains(source, "_ = ReadAvailableFontsAsync(true)");
            StringAssert.Contains(source, "private void SetSourceIndex(int index)");
            StringAssert.Contains(source, "private void RefreshSourceSegmentButtons()");
            StringAssert.Contains(source, "private static void ApplySourceSegmentButtonState");
            StringAssert.Contains(source, "button.Width = 40;");
            StringAssert.Contains(source, "active ? \"MoyuBgElevated\" : \"MoyuTransparentBrush\"");
            StringAssert.Contains(source, "frame.SetResourceReference(Border.BackgroundProperty, \"MoyuControlBg\")");
            StringAssert.Contains(source, "frame.SetResourceReference(Border.BorderBrushProperty, \"MoyuControlBorder\")");
            Assert.IsFalse(ExtractMethod(source, "private static void ApplySourceSegmentButtonState").Contains("MoyuAccentPrimary"), "字体来源切换控件不能使用品牌色作为激活底。");
            StringAssert.Contains(source, "MoyuTransparentBrush");
            StringAssert.Contains(source, "CreateInspectorContentSection()");
            StringAssert.Contains(source, "CreateFontListSection()");
            StringAssert.Contains(source, "CreateInspectorHeader(\"快捷筛选\", null)");
            StringAssert.Contains(source, "CreateInspectorHeader(\"字体预览\", null)");
            StringAssert.Contains(source, "CreateInspectorHeader(\"字体列表\", null)");
            Assert.IsFalse(source.Contains("CreateInspectorHeader(\"快捷筛选\", \"Text\")"), "快捷筛选标题前方不再显示图标。");
            Assert.IsFalse(source.Contains("CreateInspectorHeader(\"字体预览\", \"Text\")"), "字体预览标题前方不再显示图标。");
            Assert.IsFalse(source.Contains("CreateInspectorHeader(\"字体列表\", \"Text\")"), "字体列表标题前方不再显示图标。");
            Assert.IsFalse(source.Contains("CreateTitleContent(\"快捷筛选\", \"Text\")"), "旧筛选标题入口也不能继续显示前置图标。");
            StringAssert.Contains(source, "CreateInspectorSurface(root");
            StringAssert.Contains(source, "CreateInspectorDivider()");
            StringAssert.Contains(source, "MoyuBorderDefault");
            StringAssert.Contains(source, "Grid.SetRow(filterHeader, 0)");
            StringAssert.Contains(source, "Grid.SetRow(_filterChipPanel, 1)");
            StringAssert.Contains(source, "Grid.SetRow(previewHeader, 3)");
            StringAssert.Contains(source, "Grid.SetRow(listSection, 7)");
            StringAssert.Contains(source, "var footer = CreateFontListFooter();");
            StringAssert.Contains(source, "Grid.SetRow(footer, 1)");
            StringAssert.Contains(source, "Grid.SetRow(_fontListBox, 2)");
            StringAssert.Contains(source, "Grid.SetColumn(_refreshFontButton, 2)");
            StringAssert.Contains(source, "private static Button CreateToolbarIconActionButton");
            StringAssert.Contains(source, "button.Style = CreateToolbarIconButtonStyle()");
            StringAssert.Contains(source, "private static Style CreateToolbarIconButtonStyle()");
            StringAssert.Contains(source, "private static ControlTemplate CreateToolbarIconButtonTemplate()");
            StringAssert.Contains(source, "new DynamicResourceExtension(\"MoyuControlBg\")");
            StringAssert.Contains(source, "new DynamicResourceExtension(\"MoyuControlBorder\")");
            StringAssert.Contains(source, "new DynamicResourceExtension(\"MoyuInputBorderFocus\")");
            StringAssert.Contains(source, "Border.BorderBrushProperty, new TemplateBindingExtension(Control.BorderBrushProperty)");
            Assert.IsFalse(ExtractMethod(source, "private static Button CreateToolbarIconActionButton").Contains("SetResourceReference(Control.BackgroundProperty"), "刷新字体按钮不能设置本地背景，否则 hover/pressed trigger 会被压住。");
            StringAssert.Contains(source, "searchRow.Margin = new Thickness(0, 6, 0, 0)");
            Assert.IsFalse(source.Contains("Grid.SetColumn(refresh, 2)"), "Refresh should live in the search row, not a separate text button.");
            Assert.IsFalse(source.Contains("RefreshAllFonts"), "Font manager no longer exposes a manual refresh button; available fonts load once on panel startup.");
            Assert.IsFalse(source.Contains("CreateTextIconButton(\"鍒锋柊瀛椾綋\""), "Refresh font must stay as the compact toolbar icon, not an external text button.");
            StringAssert.Contains(source, "ReadAvailableFontsAsync");
            StringAssert.Contains(source, "styleName");
            StringAssert.Contains(source, "BuildPinyinSearchParts");
            StringAssert.Contains(source, "GetCommonPinyin");
            Assert.IsFalse(source.Contains("Fonts.SystemFontFamilies"), "字体管理列表来源必须来自 CorelDRAW FontList，不能再直接扫描 Windows/WPF 系统字体。");
            Assert.IsFalse(source.Contains("GetTypefaces()"), "字重/样式应来自 CorelDRAW FontList 返回的真实字体项，不能由 WPF GetTypefaces 合成。");
            Assert.IsFalse(source.Contains("TryGetGlyphTypeface"), "字体管理不能再依赖 WPF GlyphTypeface 作为 CDR 可用字体来源。");
            StringAssert.Contains(source, "if (!string.IsNullOrWhiteSpace(query))");
            StringAssert.Contains(source, "public string Key { get; }");
            StringAssert.Contains(source, "var selectedKey = _selectedFont?.Key;");
            StringAssert.Contains(source, "SelectFontByKey(selectedKey)");
            Assert.IsFalse(source.Contains("SelectFont(font.Family)"), "搜索展开后的同字体族条目必须按具体字体 Key 选择，不能按 Family 回落到第一个条目。");
            StringAssert.Contains(source, "MatchesFontQuery");
            StringAssert.Contains(source, "BuildFontSearchText");
            StringAssert.Contains(source, "GetChineseFontAliases");
            StringAssert.Contains(source, "BuildChineseCharacterSearchParts");
            StringAssert.Contains(source, "IsChineseCharacter");
            StringAssert.Contains(source, "RefreshDocumentSourceList()");
            Assert.IsFalse(source.Contains("MatchesDocumentFontQuery"), "文档分段只展示当前 CDR 文档已用字体，不参与搜索框和快捷筛选过滤。");
            StringAssert.Contains(source, "FontListRow");
            StringAssert.Contains(source, "DocumentFontRow");
            StringAssert.Contains(source, "ItemsSource = materialized");
            StringAssert.Contains(source, "list.MouseMove += OnFontListMouseMove");
            StringAssert.Contains(source, "_hoverPreviewFont");
            StringAssert.Contains(source, "_hoverPreviewDocumentFont");
            StringAssert.Contains(source, "SetHoverPreview(ResolveFontItemOrNull(documentFont.Family), documentFont)");
            StringAssert.Contains(source, "DisplayFamily = ToDisplayFontName(family)");
            StringAssert.Contains(source, ".OrderBy(item => item.DisplayFamily, StringComparer.CurrentCultureIgnoreCase)");
            StringAssert.Contains(source, "_fontMetaText.Text = previewDocumentFont == null");
            StringAssert.Contains(source, ": previewDocumentFont.DisplayFamily");
            StringAssert.Contains(source, ".Select(item => item.DisplayFamily)");
            StringAssert.Contains(source, "_familyText.Text = item.DisplayFamily;");
            StringAssert.Contains(source, "private static string ToDisplayFontName(string family)");
            StringAssert.Contains(source, "value.StartsWith(\"@\", StringComparison.Ordinal)");
            StringAssert.Contains(source, "private async Task ApplyFontItemToSelectionAsync(FontItem font)");
            StringAssert.Contains(source, "_ = ApplyFontItemToSelectionAsync(font)");
            StringAssert.Contains(source, "CreateDocumentFontContextMenu(documentFont)");
            StringAssert.Contains(source, "private ContextMenu CreateDocumentFontContextMenu(DocumentFontItem font)");
            StringAssert.Contains(source, "CopyDocumentFontNames(font)");
            StringAssert.Contains(source, "GetDocumentFontMenuSelection(font)");
            StringAssert.Contains(source, "_metaText.Text = item.Count.ToString(CultureInfo.InvariantCulture) + \"处\";");
            Assert.IsFalse(source.Contains("+ \"处 P\""), "文档字体列表只能显示出现次数，不能继续显示 P1/P2 页码辅助。");
            Assert.IsFalse(source.Contains("文档已用字体"), "字体预览底部辅助文本不能继续显示“文档已使用字体”类标签。");
            StringAssert.Contains(source, "CreateFontListFooter()");
            StringAssert.Contains(source, "_plainFontListModeButton");
            StringAssert.Contains(source, "_styledFontListModeButton");
            StringAssert.Contains(source, "CreateListModeSegmentButton(\"仅显示字体名称\", \"TitleLevel\", () => SetFontListStyleMode(false))");
            StringAssert.Contains(source, "CreateListModeSegmentButton(\"显示字型样式\", \"TextStyleOne\", () => SetFontListStyleMode(true))");
            Assert.IsFalse(source.Contains("CreateListModeSegmentButton(\"仅显示字体名称\", \"Text\""), "仅显示字体名称必须使用 IconPark title-level。");
            Assert.IsFalse(source.Contains("CreateListModeSegmentButton(\"显示字型样式\", \"Magic\""), "显示字形样式必须使用 IconPark text-style-one。");
            StringAssert.Contains(source, "private static Button CreateListModeSegmentButton");
            StringAssert.Contains(source, "button.SetResourceReference(StyleProperty, \"MoyuSegmentTabButton\")");
            StringAssert.Contains(source, "_plainFontListModeButton.Width = 32;");
            StringAssert.Contains(source, "_plainFontListModeButton.Height = 20;");
            StringAssert.Contains(source, "_styledFontListModeButton.Width = 32;");
            StringAssert.Contains(source, "_styledFontListModeButton.Height = 20;");
            StringAssert.Contains(source, "Height = 24");
            StringAssert.Contains(source, "NativeIconPark.CreateBound(iconName, 14)");
            StringAssert.Contains(source, "Margin = new Thickness(2, 5, 0, 5)");
            StringAssert.Contains(source, "SnapsToDevicePixels = true");
            StringAssert.Contains(source, "modeSwitchFrame.SetResourceReference(Border.BackgroundProperty, \"MoyuControlBg\")");
            StringAssert.Contains(source, "modeSwitchFrame.SetResourceReference(Border.BorderBrushProperty, \"MoyuControlBorder\")");
            StringAssert.Contains(source, "ApplyFontListStyleModeButtonState");
            StringAssert.Contains(source, "active ? \"MoyuTextPrimary\" : \"MoyuTextTertiary\"");
            StringAssert.Contains(source, "active ? \"MoyuBgElevated\" : \"MoyuTransparentBrush\"");
            StringAssert.Contains(source, "MinHeight = 0");
            Assert.IsFalse(ExtractMethod(source, "private static void ApplyFontListStyleModeButtonState").Contains("MoyuAccentPrimary"), "字体列表显示模式切换不能使用品牌色作为激活底。");
            StringAssert.Contains(source, "private bool UseFontPreviewStyle => _useFontPreviewStyle;");
            StringAssert.Contains(source, "FontListStyleModeChanged?.Invoke()");
            StringAssert.Contains(source, "_panel.FontListStyleModeChanged += Refresh");
            StringAssert.Contains(source, "_panel.FontListStyleModeChanged -= Refresh");
            StringAssert.Contains(source, "SearchTokens");
            StringAssert.Contains(source, "ParseAvailableFonts(response.Payload[\"fonts\"])");
            StringAssert.Contains(source, "CreatePreviewHost()");
            StringAssert.Contains(source, "TextWrapping = TextWrapping.NoWrap");
            StringAssert.Contains(source, "TextTrimming = TextTrimming.CharacterEllipsis");
            StringAssert.Contains(source, "PreviewVisualTextLimit");
            StringAssert.Contains(source, "private const double PreviewAreaHeight = 80;");
            StringAssert.Contains(source, "private const double PreviewFontSizeMin = 16;");
            StringAssert.Contains(source, "private const double PreviewFontSizeMax = 64;");
            StringAssert.Contains(source, "private const double PreviewFontSizeDefault = 32;");
            StringAssert.Contains(source, "private const int PreviewFontSizeDefaultStep = 4;");
            StringAssert.Contains(source, "private const double PreviewEditorFontSize = 16;");
            StringAssert.Contains(source, "private static readonly double[] PreviewFontSizeSteps = { 16, 18.6666666667, 21.3333333333, 24, 32, 48, 64 };");
            StringAssert.Contains(source, "INativeToolResettablePanel");
            Assert.IsFalse(source.Contains("private bool _isSelectionPreviewEnabled"), "取选中对象不再是默认开启的自动模式。");
            StringAssert.Contains(source, "_previewFontSizeSlider");
            StringAssert.Contains(source, "CreatePreviewFontSizeSlider()");
            StringAssert.Contains(source, "CreatePreviewMetaRow()");
            StringAssert.Contains(source, "CreateFontSizeEndpointLabel(\"A-\")");
            StringAssert.Contains(source, "CreateFontSizeEndpointLabel(\"A+\")");
            StringAssert.Contains(source, "FontWeight = FontWeights.Normal");
            StringAssert.Contains(source, "label.Inlines.Add(new Run(\"A\") { FontSize = 13 })");
            StringAssert.Contains(source, "label.Inlines.Add(new Run(\"+\") { FontSize = 11 })");
            StringAssert.Contains(source, "IsSnapToTickEnabled = true");
            StringAssert.Contains(source, "TickFrequency = 1");
            StringAssert.Contains(source, "ApplyPreviewFontSizeStep(args.NewValue)");
            StringAssert.Contains(source, "DoubleAnimation");
            StringAssert.Contains(source, "TimeSpan.FromMilliseconds(120)");
            StringAssert.Contains(source, "TextAlignment = TextAlignment.Center");
            StringAssert.Contains(source, "HorizontalContentAlignment = HorizontalAlignment.Center");
            Assert.IsFalse(source.Contains("CreateBareIconActionButton(\"收藏字体\""), "字体预览区不再保留收藏按钮，收藏仍由列表行和右键菜单负责。");
            Assert.IsFalse(source.Contains("previewHeader.Children.Add(_favoriteButton)"), "字体预览区 header 不能再添加收藏按钮。");
            StringAssert.Contains(source, "DefaultPreviewText");
            StringAssert.Contains(source, "private const string DefaultPreviewText = \"字体助手 ABC 0123\";");
            StringAssert.Contains(source, "string.Equals(text, \"Moyu.Cdr 字体预览123 ABC\", StringComparison.Ordinal)");
            StringAssert.Contains(source, "_selectionPreviewText");
            StringAssert.Contains(source, "ReadSelectionTextOnce");
            StringAssert.Contains(source, "_ = ReadSelectionTextAsync()");
            Assert.IsFalse(source.Contains("_selectionPreviewTimer"), "取选中对象应为单次读取，不再使用定时器实时获取。");
            Assert.IsFalse(source.Contains("StartSelectionPreviewTimer"), "取选中对象应为单次读取，不再启动轮询。");
            Assert.IsFalse(source.Contains("StopSelectionPreviewTimer"), "取选中对象应为单次读取，不再需要停止轮询。");
            Assert.IsFalse(source.Contains("HostEventPublished"), "取选中对象应为单次读取，不再订阅宿主选区变化事件。");
            Assert.IsFalse(source.Contains("ReadSelectionTextAsync(true)"), "取选中对象应由用户点击显式触发，不再静默自动读取。");
            StringAssert.Contains(source, "public void ResetSettings()");
            Assert.IsFalse(source.Contains("_isSelectionPreviewEnabled"), "取选中对象不再是开关模式。");
            StringAssert.Contains(source, "_manualPreviewText = DefaultPreviewText;");
            StringAssert.Contains(source, "_previewFontSizeSlider.Value = PreviewFontSizeDefaultStep;");
            StringAssert.Contains(source, "[\"previewText\"] = NormalizeManualPreviewText(_manualPreviewText)");
            StringAssert.Contains(source, "_isReadingSelectionPreview");
            StringAssert.Contains(source, "NormalizeManualPreviewText");
            StringAssert.Contains(source, "NativeIconPark.Create(\"Close\", 10");
            StringAssert.Contains(source, "Height = PreviewAreaHeight");
            StringAssert.Contains(source, "new Rectangle");
            StringAssert.Contains(source, "StrokeDashArray = new DoubleCollection { 3, 3 }");
            StringAssert.Contains(source, "RadiusX = 8");
            StringAssert.Contains(source, "outline.SetResourceReference(Shape.StrokeProperty, \"MoyuBorderDefault\")");
            StringAssert.Contains(source, "FontSize = PreviewEditorFontSize");
            StringAssert.Contains(source, "BorderThickness = new Thickness(0)");
            Assert.IsFalse(source.Contains("AnimateDouble(_previewTextBox"), "字号滑块只能影响预览展示文本，不能改变编辑预览文本输入框字号。");
            Assert.IsFalse(source.Contains("outline.SetResourceReference(Shape.StrokeProperty, \"MoyuBorderFocus\")"), "预览虚线框必须使用分割线同色，不能使用品牌绿色 focus 色。");
            Assert.IsFalse(source.Contains("_fontListBox.Items.Add(CreateFontListBoxItem"), "Font list refresh must not rebuild every ListBoxItem on each tab/search refresh.");
            Assert.IsFalse(source.Contains("_fontListBox.Items.Add(CreateDocumentListBoxItem"), "Document font refresh must not rebuild every ListBoxItem on each tab/search refresh.");
            var readDocumentFontsStart = source.IndexOf("private async Task ReadDocumentFontsAsync()", StringComparison.Ordinal);
            var readSelectionTextStart = source.IndexOf("private async Task ReadSelectionTextAsync", readDocumentFontsStart, StringComparison.Ordinal);
            var readDocumentFontsSection = source.Substring(readDocumentFontsStart, readSelectionTextStart - readDocumentFontsStart);
            Assert.IsFalse(readDocumentFontsSection.Contains("_sourceIndex = 0;"), "Document tab must not auto-switch back to local fonts when document font read fails or returns empty.");
            Assert.IsFalse(source.Contains("AddFilterFromSearch"), "添加快捷筛选必须走独立输入弹窗，不能继续复用搜索框文本作为入口。");
            Assert.IsFalse(source.Contains("MatchesFontQuery(item, _activeFilterTag)"), "快捷筛选标签只能写入搜索框，不能再作为第二套独立过滤条件叠加。");
            Assert.IsFalse(source.Contains("new GridLength(58)"), "字体预览区需要压缩，避免继续抢占字体列表高度。");
            Assert.IsFalse(source.Contains("CreateReplacementSection()"), "字体管理不能再使用独立替换区，替换入口应收进文档分段列表。");
            Assert.IsFalse(source.Contains("_replaceSourceCombo"), "来源字体不能再使用独立替换区 ComboBox。");
            Assert.IsFalse(source.Contains("_replaceTargetCombo"), "目标字体不能再使用独立替换区 ComboBox。");
            Assert.IsFalse(source.Contains("RefreshReplacementCombos()"), "字体管理不能再刷新旧替换区 ComboBox。");
            Assert.IsFalse(source.Contains("CreateDocumentBatchActionBar()"), "批量替换入口已拆分到批量替换字体功能，字体管理不能再保留批量替换操作条。");
            Assert.IsFalse(source.Contains("_documentBatchTargetCombo"), "批量替换目标字体选择不能继续留在字体管理面板。");
            Assert.IsFalse(source.Contains("CreateInlineDocumentTargetPicker(item)"), "文档字体行内替换入口已拆分到批量替换字体功能。");
            Assert.IsFalse(source.Contains("CreateDocumentFontContextMenu(item)"), "字体管理文档字体列表不再提供替换右键入口。");
            Assert.IsFalse(source.Contains("ExecuteDocumentReplacementAsync"), "字体管理不再执行全文档字体替换。");
            StringAssert.Contains(source, "Math.Min(2, index)");
            Assert.IsFalse(source.Contains("CreatePreviewSection()"), "旧版预览工具栏不应再出现在字体管理面板中。");
            Assert.IsFalse(source.Contains("CreateTextIconButton(\"取选中对象\""), "字体预览下方旧的取选中对象按钮已经移除。");
            Assert.IsFalse(source.Contains("CreateMenuItem(\"加入快捷筛选\""), "字体右键菜单不能再提供添加到筛选入口。");
            Assert.IsFalse(source.Contains("_documentFontListBox"), "文档字体不再使用独立底部列表，应并入“文档”分段主列表。");
            Assert.IsFalse(source.Contains("CreateDocumentSection"), "当前文档字体卡片已移入“文档”分段，不能再占底部固定空间。");
            StringAssert.Contains(source, "MoyuTextSecondary");
            Assert.IsFalse(source.Contains("CreateStatusOverlay"), "当前文档字体模块不能再内嵌状态条，状态统一走窗口页脚。");
            StringAssert.Contains(source, "CreateBareIconActionButton");
            StringAssert.Contains(source, "button.Style = CreateBareIconButtonStyle(accentHover)");
            StringAssert.Contains(source, "private static Style CreateBareIconButtonStyle(bool accentHover)");
            StringAssert.Contains(source, "CreateBareIconButtonTemplate()");
            Assert.IsFalse(source.Contains("CreateBareIconButtonTemplate(bool accentHover)"), "hover / pressed 状态应放在 Button Style trigger，模板只负责稳定渲染。");
            StringAssert.Contains(source, "style.Setters.Add(new Setter(Control.BackgroundProperty, Brushes.Transparent))");
            StringAssert.Contains(source, "style.Setters.Add(new Setter(Control.ForegroundProperty, new DynamicResourceExtension(\"MoyuTextTertiary\")))");
            StringAssert.Contains(source, "style.Setters.Add(new Setter(Control.TemplateProperty, CreateBareIconButtonTemplate()))");
            StringAssert.Contains(source, "new TemplateBindingExtension(Control.BackgroundProperty)");
            StringAssert.Contains(source, "new DynamicResourceExtension(\"MoyuBgHover\")");
            StringAssert.Contains(source, "new DynamicResourceExtension(accentHover ? \"MoyuAccentPrimarySoft\" : \"MoyuBgHover\")");
            StringAssert.Contains(source, "new DynamicResourceExtension(\"MoyuAccentPrimary\")");
            StringAssert.Contains(source, "Property = UIElement.IsMouseOverProperty");
            StringAssert.Contains(source, "Property = ButtonBase.IsPressedProperty");
            StringAssert.Contains(source, "Border.CornerRadiusProperty, new CornerRadius(4)");
            Assert.IsFalse(source.Contains("FrameworkElement.NameProperty, \"Root\""), "字体助手图标按钮模板不能再使用 TargetName Root，真实宿主会在 SealTemplate 阶段闪退。");
            Assert.IsFalse(source.Contains("\"Root\"));"), "字体助手图标按钮模板 trigger 不能用 TargetName 设置模板内部元素。");
            Assert.IsFalse(source.Contains("new DynamicResourceExtension(accentHover ? \"MoyuAccentPrimary\" : \"MoyuTextPrimary\")"), "图标按钮 hover 不应提亮图标，只允许背景出现。");
            Assert.IsFalse(ExtractMethod(source, "private static Button CreateBareIconActionButton").Contains("Background = Brushes.Transparent"), "字体助手图标按钮不能设置本地 Background，否则会压住 hover / pressed trigger。");
            StringAssert.Contains(source, "_previewSelectionButton.ClearValue(Control.BackgroundProperty)");
            StringAssert.Contains(source, "_previewSelectionButton.ClearValue(Control.ForegroundProperty)");

            var iconSource = ReadSource("src", "Host", "NativePanels", "NativeIconPark.cs");
            StringAssert.Contains(iconSource, "private static void AddTablerPath");
            StringAssert.Contains(iconSource, "case \"TablerArrowsMove\":");
            StringAssert.Contains(iconSource, "case \"TablerBookmarkMinus\":");
            StringAssert.Contains(iconSource, "case \"TablerBookmarkPlus\":");
            StringAssert.Contains(iconSource, "case \"Repair\":");
            StringAssert.Contains(iconSource, "case \"TitleLevel\":");
            StringAssert.Contains(iconSource, "case \"TextStyleOne\":");

            var packageJson = ReadSource("web", "package.json");
            StringAssert.Contains(packageJson, "\"@tabler/icons\"");
            Assert.IsFalse(source.Contains("root.SetValue(Border.BackgroundProperty, Brushes.Transparent)"), "字体助手图标按钮模板背景必须通过 TemplateBinding 绑定 Button.Background，不能写死模板内部背景。");
            StringAssert.Contains(source, "root.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(Control.BackgroundProperty))");
            StringAssert.Contains(source, "root.AppendChild(presenter)");
            StringAssert.Contains(source, "_isApplyingFilterTag");
            Assert.IsFalse(source.Contains("Grid.SetRow(actions, 6)"), "字体管理底部主按钮已移除，空间应让给字体列表。");

            var typedAdapter = ReadSource("src", "Host", "Environment", "TypedCorelDocumentAdapter.cs");
            var dynamicAdapter = ReadSource("src", "Host", "Environment", "DynamicCorelDocumentAdapter.cs");
            var nativeFormStyles = ReadSource("src", "Host", "NativePanels", "Styles", "NativeFormStyles.xaml");
            StringAssert.Contains(nativeFormStyles, "MoyuCompactSlider");
            StringAssert.Contains(nativeFormStyles, "PART_Track");
            StringAssert.Contains(nativeFormStyles, "TickBar");
            StringAssert.Contains(nativeFormStyles, "MoyuInputCaret");
            StringAssert.Contains(nativeFormStyles, "MoyuInputBorderFocus");
            StringAssert.Contains(nativeFormStyles, "xmlns:components=\"clr-namespace:Moyu.Cdr.Host.NativePanels.Components\"");
            StringAssert.Contains(nativeFormStyles, "components:MoyuRoundedCaret.IsEnabled");
            StringAssert.Contains(nativeFormStyles, "components:MoyuRoundedCaret.Width");
            Assert.IsFalse(nativeFormStyles.Contains("CaretBrush\" Value=\"{DynamicResource MoyuAccentPrimary}"), "文本输入框光标不能使用品牌色。");
            Assert.IsFalse(nativeFormStyles.Contains("CaretBrush=\"{DynamicResource MoyuAccentPrimary}\""), "可编辑下拉输入框光标不能使用品牌色。");
            var roundedCaretSource = ReadSource("src", "Host", "NativePanels", "Components", "MoyuRoundedCaret.cs");
            StringAssert.Contains(roundedCaretSource, "internal static class MoyuRoundedCaret");
            StringAssert.Contains(roundedCaretSource, "new PropertyMetadata(2.0)");
            StringAssert.Contains(roundedCaretSource, "_textBox.CaretBrush = Brushes.Transparent");
            StringAssert.Contains(roundedCaretSource, "DrawRoundedRectangle");
            StringAssert.Contains(roundedCaretSource, "var radius = _width / 2");
            StringAssert.Contains(roundedCaretSource, "AdornedElement.RenderSize.Width");
            StringAssert.Contains(roundedCaretSource, "AdornedElement.RenderSize.Height");
            StringAssert.Contains(roundedCaretSource, "Math.Min(_caretRect.X, maxX)");
            StringAssert.Contains(roundedCaretSource, "drawingContext.PushClip");
            StringAssert.Contains(roundedCaretSource, "new RectangleGeometry(new Rect(0, 0, boundsWidth, boundsHeight))");
            StringAssert.Contains(roundedCaretSource, "new Rect(x, y, width, height)");
            StringAssert.Contains(roundedCaretSource, "drawingContext.Pop()");
            StringAssert.Contains(typedAdapter, "ResolveFontManagerSelectionRange");
            StringAssert.Contains(dynamicAdapter, "ResolveFontManagerTarget");
            StringAssert.Contains(typedAdapter, "falling back to current ActiveSelectionRange");
            StringAssert.Contains(dynamicAdapter, "falling back to current ActiveSelectionRange");
        }

        [TestMethod]
        public void FontManagerSearchMatchesTokenContainsForNamesAndChineseParts()
        {
            var panelType = typeof(Moyu.Cdr.Host.NativePanels.Panels.NativeToolPanelBase)
                .Assembly
                .GetType("Moyu.Cdr.Host.NativePanels.Panels.FontManagerPanel", throwOnError: true)!;
            var buildSearchText = panelType.GetMethod("BuildFontSearchText", BindingFlags.NonPublic | BindingFlags.Static)!;
            var matchesSearchText = panelType.GetMethod("MatchesSearchText", BindingFlags.NonPublic | BindingFlags.Static)!;
            var searchText = (string)buildSearchText.Invoke(null, new object[] { "HarmonyOS Sans", "HarmonyOS Sans", string.Empty })!;

            Assert.IsTrue((bool)matchesSearchText.Invoke(null, new object[] { searchText, "har" })!);
            Assert.IsTrue((bool)matchesSearchText.Invoke(null, new object[] { searchText, "mony" })!);
            Assert.IsTrue((bool)matchesSearchText.Invoke(null, new object[] { searchText, "os" })!);

            var handwrittenSearchText = (string)buildSearchText.Invoke(null, new object[] { "Aa飞岩手书", "Aa飞岩手书", string.Empty })!;
            Assert.IsTrue((bool)matchesSearchText.Invoke(null, new object[] { handwrittenSearchText, "Aa" })!);
            Assert.IsTrue((bool)matchesSearchText.Invoke(null, new object[] { handwrittenSearchText, "飞" })!);
            Assert.IsTrue((bool)matchesSearchText.Invoke(null, new object[] { handwrittenSearchText, "岩" })!);
            Assert.IsTrue((bool)matchesSearchText.Invoke(null, new object[] { handwrittenSearchText, "手" })!);
            Assert.IsTrue((bool)matchesSearchText.Invoke(null, new object[] { handwrittenSearchText, "书" })!);
            Assert.IsTrue((bool)matchesSearchText.Invoke(null, new object[] { handwrittenSearchText, "fei" })!);
            Assert.IsTrue((bool)matchesSearchText.Invoke(null, new object[] { handwrittenSearchText, "yan" })!);
            Assert.IsTrue((bool)matchesSearchText.Invoke(null, new object[] { handwrittenSearchText, "shou" })!);
            Assert.IsTrue((bool)matchesSearchText.Invoke(null, new object[] { handwrittenSearchText, "shu" })!);

            var realChineseHandwrittenText = (string)buildSearchText.Invoke(null, new object[] { "小熊手写体", "小熊手写体", string.Empty })!;
            Assert.IsTrue((bool)matchesSearchText.Invoke(null, new object[] { realChineseHandwrittenText, "手写" })!);
            Assert.IsTrue((bool)matchesSearchText.Invoke(null, new object[] { realChineseHandwrittenText, "shouxie" })!);
            Assert.IsTrue((bool)matchesSearchText.Invoke(null, new object[] { realChineseHandwrittenText, "sx" })!);

            var englishScriptSearchText = (string)buildSearchText.Invoke(null, new object[] { "Berty Script", "Berty Script", string.Empty })!;
            Assert.IsTrue((bool)matchesSearchText.Invoke(null, new object[] { englishScriptSearchText, "script" })!);
            Assert.IsFalse((bool)matchesSearchText.Invoke(null, new object[] { englishScriptSearchText, "手写" })!);

            var gothicSearchText = (string)buildSearchText.Invoke(null, new object[] { "Dela Gothic One", "Dela Gothic One", string.Empty })!;
            Assert.IsTrue((bool)matchesSearchText.Invoke(null, new object[] { gothicSearchText, "gothic" })!);
            Assert.IsFalse((bool)matchesSearchText.Invoke(null, new object[] { gothicSearchText, "黑" })!);
            Assert.IsFalse((bool)matchesSearchText.Invoke(null, new object[] { gothicSearchText, "雅" })!);
            Assert.IsFalse((bool)matchesSearchText.Invoke(null, new object[] { gothicSearchText, "hei" })!);

            var yaheiSearchText = (string)buildSearchText.Invoke(null, new object[] { "Microsoft YaHei", "Microsoft YaHei", string.Empty })!;
            Assert.IsTrue((bool)matchesSearchText.Invoke(null, new object[] { yaheiSearchText, "ya" })!);
            Assert.IsTrue((bool)matchesSearchText.Invoke(null, new object[] { yaheiSearchText, "hei" })!);
            Assert.IsFalse((bool)matchesSearchText.Invoke(null, new object[] { yaheiSearchText, "雅" })!);
            Assert.IsFalse((bool)matchesSearchText.Invoke(null, new object[] { yaheiSearchText, "黑" })!);

            var chineseYaheiSearchText = (string)buildSearchText.Invoke(null, new object[] { "微软雅黑", "微软雅黑", string.Empty })!;
            Assert.IsTrue((bool)matchesSearchText.Invoke(null, new object[] { chineseYaheiSearchText, "雅" })!);
            Assert.IsTrue((bool)matchesSearchText.Invoke(null, new object[] { chineseYaheiSearchText, "黑" })!);
            Assert.IsTrue((bool)matchesSearchText.Invoke(null, new object[] { chineseYaheiSearchText, "ya" })!);
            Assert.IsTrue((bool)matchesSearchText.Invoke(null, new object[] { chineseYaheiSearchText, "hei" })!);
        }

        [TestMethod]
        public void FontManagerContextMenuReusesMoyuContextMenuAndCopiesFontNameSilently()
        {
            var source = ReadSource("src", "Host", "NativePanels", "Panels", "FontManagerPanel.cs");
            var component = ReadSource("src", "Host", "NativePanels", "Components", "MoyuContextMenu.cs");

            StringAssert.Contains(source, "MoyuContextMenu.Create()");
            StringAssert.Contains(source, "MoyuContextMenu.CreateMenuItem");
            StringAssert.Contains(source, "复制字体名称");
            StringAssert.Contains(source, "CopyFontNames(font)");
            StringAssert.Contains(source, "Clipboard.SetText");
            StringAssert.Contains(source, "GetFontMenuSelection(font)");
            StringAssert.Contains(source, "System.Environment.NewLine");
            Assert.IsFalse(source.Contains("MoyuContextMenu.CreateSeparator()"), "Font manager context menu should not show separators.");
            StringAssert.Contains(source, "selectedFonts.Count <= 1");
            Assert.IsFalse(ExtractMethod(source, "private static void CopyFontName(FontItem font)").Contains("SetStatus"));
            StringAssert.Contains(source, "private void ToggleFavorite(IReadOnlyList<FontItem> fonts)");
            StringAssert.Contains(source, "PreviewMouseRightButtonDown");
            Assert.IsFalse(ExtractMethod(source, "private void CopyFontNames(FontItem font)").Contains("SetStatus"));

            StringAssert.Contains(component, "internal static class MoyuContextMenu");
            StringAssert.Contains(component, "new CornerRadius(4)");
            StringAssert.Contains(component, "NativePanelResourceLoader.RefreshThemeTree(menu, NativePanelResourceLoader.CurrentTheme)");
            StringAssert.Contains(component, "MoyuMenuSeparator");

            var darkTheme = ReadSource("src", "Host", "NativePanels", "Themes", "NativeDarkTheme.xaml");
            var lightTheme = ReadSource("src", "Host", "NativePanels", "Themes", "NativeLightTheme.xaml");
            StringAssert.Contains(darkTheme, "MoyuMenuSeparator");
            StringAssert.Contains(lightTheme, "MoyuMenuSeparator");
            StringAssert.Contains(component, "CreateSeparator");
            StringAssert.Contains(component, "NativeIconPark.Create");
        }

        [TestMethod]
        public void NativeInputDialogUsesRoundedNativeShellForShortcutFilter()
        {
            var source = ReadSource("src", "Host", "NativePanels", "NativeInputDialog.cs");

            StringAssert.Contains(source, "internal sealed class NativeInputDialog : Window");
            StringAssert.Contains(source, "public static bool TryShow");
            StringAssert.Contains(source, "WindowStyle.None");
            StringAssert.Contains(source, "NativePanelResourceLoader.MergeInto(this)");
            StringAssert.Contains(source, "ClipToBounds = true");
            StringAssert.Contains(source, "ApplyShellClip");
            StringAssert.Contains(source, "RectangleGeometry");
            StringAssert.Contains(source, "NativeIconPark.Create(\"TablerBookmarkPlus\", 16, \"MoyuTextPrimary\"");
            StringAssert.Contains(source, "titleText.SetResourceReference(TextBlock.ForegroundProperty, \"MoyuTextPrimary\")");
            Assert.IsFalse(source.Contains("NativeIconPark.Create(\"Plus\", 16, \"MoyuAccentPrimary\""), "添加快捷筛选弹窗标题图标必须使用中性色 Tabler bookmark-plus。");
            StringAssert.Contains(source, "MoyuTextBox");
            StringAssert.Contains(source, "TextBox.CaretBrushProperty, \"MoyuInputCaret\"");
            StringAssert.Contains(source, "MoyuPrimaryButton");
            StringAssert.Contains(source, "CreateDialogNeutralButtonStyle");
            StringAssert.Contains(source, "new DynamicResourceExtension(\"MoyuBgHover\")");
            StringAssert.Contains(source, "new DynamicResourceExtension(\"MoyuBgInset\")");
            StringAssert.Contains(source, "new DynamicResourceExtension(\"MoyuTextPrimary\")");
            StringAssert.Contains(source, "Content = \"取消\"");
            StringAssert.Contains(source, "Content = \"确定\"");
            Assert.IsFalse(source.Contains("MoyuSecondaryButton"), "新增快捷筛选弹窗取消按钮不能继续使用通用 secondary 边框按钮。");
            Assert.IsFalse(source.Contains("TextBox.CaretBrushProperty, \"MoyuAccentPrimary\""), "新增快捷筛选弹窗输入光标不能使用品牌色。");
        }

        [TestMethod]
        public void BatchReplaceFontPanelOwnsDocumentReplacementWorkflow()
        {
            var source = ReadSource("src", "Host", "NativePanels", "Panels", "BatchReplaceFontPanel.cs");

            StringAssert.Contains(source, "internal sealed class BatchReplaceFontPanel");
            StringAssert.Contains(source, "Actions.FontManagerReadAvailableFonts");
            StringAssert.Contains(source, "Actions.FontManagerReadDocumentFonts");
            StringAssert.Contains(source, "Actions.FontManagerApplyFont");
            StringAssert.Contains(source, "PanelHeight = 492");
            StringAssert.Contains(source, "PickerWidth = 290");
            StringAssert.Contains(source, "PickerHeight = 350");
            StringAssert.Contains(source, "PickerVerticalGap = 6");
            StringAssert.Contains(source, "JsonPluginConfigStore");
            StringAssert.Contains(source, "PluginConfig");
            StringAssert.Contains(source, "FavoriteFontFamilies");
            StringAssert.Contains(source, "combo.DropDownOpened += (sender, args) => ApplyComboPopupGap(combo)");
            StringAssert.Contains(source, "ApplyComboPopupGap");
            StringAssert.Contains(source, "PART_Popup");
            StringAssert.Contains(source, "popup.VerticalOffset = PickerVerticalGap");
            StringAssert.Contains(source, "SourceBoxWidth = 116");
            StringAssert.Contains(source, "ArrowColumnWidth = 28");
            StringAssert.Contains(source, "MappingStyleRowGap = 8");
            StringAssert.Contains(source, "MappingFamilyBottomGap = 14");
            StringAssert.Contains(source, "MappingListOuterRightOffset = 12");
            StringAssert.Contains(source, "new Thickness(0, 0, -MappingListOuterRightOffset, 0)");
            StringAssert.Contains(source, "new Thickness(0, 0, MappingListOuterRightOffset, MappingFamilyBottomGap)");
            StringAssert.Contains(source, "header.Margin = new Thickness(0, 24, 0, 8)");
            StringAssert.Contains(source, "CreateMappingGroups");
            StringAssert.Contains(source, "MappingFamilyGroup");
            StringAssert.Contains(source, "CreateMappingStyleRow");
            StringAssert.Contains(source, "ResolveSourceFamilyName");
            StringAssert.Contains(source, "private static string ToDisplayFontName(string family)");
            StringAssert.Contains(source, "? ToDisplayFontName(source)");
            StringAssert.Contains(source, ": ToDisplayFontName(match.Family)");
            StringAssert.Contains(source, "var displaySource = ToDisplayFontName(source)");
            StringAssert.Contains(source, "value.StartsWith(\"@\", StringComparison.Ordinal)");
            StringAssert.Contains(source, "GetStyleSortIndex");
            StringAssert.Contains(source, "替换范围");
            StringAssert.Contains(source, "源字体");
            StringAssert.Contains(source, "替换为");
            StringAssert.Contains(source, "选择字体");
            Assert.IsFalse(source.Contains("不替换"), "目标字体下拉列表不再显示“不替换”项。");
            StringAssert.Contains(source, "NativeIconPark.Create(\"Right\"");
            StringAssert.Contains(source, "CreateTargetInput");
            StringAssert.Contains(source, "TargetTextBlock");
            StringAssert.Contains(source, "Cursor = Cursors.Hand");
            StringAssert.Contains(source, "frame.PreviewMouseLeftButtonUp += (sender, args) =>");
            Assert.IsFalse(source.Contains("frame.MouseLeftButtonDown += (sender, args) =>"), "目标字体框不能在 MouseDown 阶段打开 popup，否则 StaysOpen=false 会在同一次点击中关闭浮层。");
            StringAssert.Contains(source, "placementTarget.ActualWidth - PickerWidth");
            StringAssert.Contains(source, "_fontPickerPopup.VerticalOffset = PickerVerticalGap");
            Assert.IsFalse(source.Contains("TargetTextBox"), "批量替换字体目标字体框只能下拉选择，不能保留可编辑 TextBox 状态。");
            StringAssert.Contains(source, "CreatePickerClearButton");
            StringAssert.Contains(source, "Content = NativeIconPark.CreateBound(\"Close\", 11)");
            StringAssert.Contains(source, "Text = \"搜索\"");
            StringAssert.Contains(source, "CreatePickerFilterCombo");
            StringAssert.Contains(source, "CreateCombo(\"全部字体\", \"已使用\", \"收藏\")");
            StringAssert.Contains(source, "PickerFilterWidth = 112");
            StringAssert.Contains(source, "combo.Width = PickerFilterWidth");
            StringAssert.Contains(source, "combo.MinWidth = PickerFilterWidth");
            StringAssert.Contains(source, "CreateFontPickerFooter");
            StringAssert.Contains(source, "Grid.SetRow(footer, 2)");
            StringAssert.Contains(source, "Grid.SetColumn(_fontPickerFilterCombo, 0)");
            StringAssert.Contains(source, "CreatePickerListModeSegmentButton(\"仅显示字体名称\", \"TitleLevel\", () => SetFontPickerListStyleMode(false))");
            StringAssert.Contains(source, "CreatePickerListModeSegmentButton(\"显示字型样式\", \"TextStyleOne\", () => SetFontPickerListStyleMode(true))");
            StringAssert.Contains(source, "ApplyFontPickerListStyleModeButtonState");
            StringAssert.Contains(source, "MatchesPickerFilter");
            StringAssert.Contains(source, "ToggleFavoriteFont");
            StringAssert.Contains(source, "CreatePickerFavoriteButton");
            StringAssert.Contains(source, "NativeIconPark.CreateBound(\"Favorite\", 12)");
            StringAssert.Contains(source, "SaveFavoriteFonts");
            Assert.IsFalse(source.Contains("CreateFontPickerItem(null, \"不替换\", true)"), "字体选择列表不再显示“不替换”项。");
            StringAssert.Contains(source, "ResolveSourceStyleName");
            StringAssert.Contains(source, "CreateMappingListBoxItemStyle");
            StringAssert.Contains(source, "ReadAvailableFontsAsync");
            StringAssert.Contains(source, "_targetFontBySource");
            StringAssert.Contains(source, "GetSelectedRange().ToString()");
            StringAssert.Contains(source, "MoyuRoundedCaret.SetIsEnabled");
            Assert.IsFalse(source.Contains("Fonts.SystemFontFamilies"), "Batch replace font target list must use CorelDRAW FontList instead of Windows/WPF system fonts.");
            StringAssert.Contains(source, "MoyuOverlayListBox");
            StringAssert.Contains(source, "NativeIconPark.CreateBound");
            StringAssert.Contains(source, "替换字体");

            var windowSource = ReadSource("src", "Host", "NativePanels", "NativeToolWindow.cs");
            StringAssert.Contains(windowSource, "return 360;");

            var iconSource = ReadSource("src", "Host", "NativePanels", "NativeIconPark.cs");
            StringAssert.Contains(iconSource, "case \"Right\":");
        }

        [TestMethod]
        public void DocumentFontListOutputHidesCorelVerticalFontMarkerForDisplayOnly()
        {
            var dynamicSource = ReadSource("src", "Host", "Environment", "DynamicCorelDocumentAdapter.cs");
            var typedSource = ReadSource("src", "Host", "Environment", "TypedCorelDocumentAdapter.cs");

            foreach (var source in new[] { dynamicSource, typedSource })
            {
                StringAssert.Contains(source, "private static string BuildDocumentFontListText(IReadOnlyList<FontManagerDocumentFont> fonts)");
                StringAssert.Contains(source, "ToDisplayFontName(font.Family)");
                StringAssert.Contains(source, "private static string ToDisplayFontName(string family)");
                StringAssert.Contains(source, "value.StartsWith(\"@\", StringComparison.Ordinal)");
            }
        }

        [TestMethod]
        public void FontManagerSelectionApplyUsesForcedTextRangeOverrideWithoutDocumentReplacementBleed()
        {
            var dynamicSource = ReadSource("src", "Host", "Environment", "DynamicCorelDocumentAdapter.cs");
            var typedSource = ReadSource("src", "Host", "Environment", "TypedCorelDocumentAdapter.cs");

            foreach (var source in new[] { dynamicSource, typedSource })
            {
                StringAssert.Contains(source, "forceTextRangeOverride");
                StringAssert.Contains(source, "options.Range == ToolRange.Selection && string.IsNullOrWhiteSpace(options.SourceFont)");
                StringAssert.Contains(source, "TryApplyFontToTextScope");
                StringAssert.Contains(source, "TryApplyOwnedTextRange");
                StringAssert.Contains(source, "TryApplyTextRangeMethod");
                StringAssert.Contains(source, "TryApplyCharacterCollection");
                StringAssert.Contains(source, "TryApplyFontToRangeObject");
            }
        }

        private static string ReadSource(params string[] parts)
        {
            var current = AppContext.BaseDirectory;
            while (!string.IsNullOrEmpty(current))
            {
                var candidate = Path.Combine(new[] { current }.Concat(parts).ToArray());
                if (File.Exists(candidate))
                {
                    return File.ReadAllText(candidate);
                }

                current = Directory.GetParent(current)?.FullName ?? string.Empty;
            }

            Assert.Fail("Source file not found: " + string.Join("/", parts));
            return string.Empty;
        }

        private static string ExtractMethod(string source, string signature)
        {
            var start = source.IndexOf(signature, StringComparison.Ordinal);
            Assert.IsTrue(start >= 0, "Method not found: " + signature);

            var brace = source.IndexOf('{', start);
            Assert.IsTrue(brace >= 0, "Method body not found: " + signature);

            var depth = 0;
            for (var index = brace; index < source.Length; index++)
            {
                if (source[index] == '{')
                {
                    depth++;
                }
                else if (source[index] == '}')
                {
                    depth--;
                    if (depth == 0)
                    {
                        return source.Substring(start, index - start + 1);
                    }
                }
            }

            Assert.Fail("Method body not closed: " + signature);
            return string.Empty;
        }
    }
}

