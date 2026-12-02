using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Newtonsoft.Json.Linq;
using Moyu.Cdr.Host.NativePanels;
using Moyu.Cdr.Host.NativePanels.Components;
using Moyu.Cdr.Shared;
using Forms = System.Windows.Forms;

namespace Moyu.Cdr.Host.NativePanels.Panels
{
    internal sealed class BatchExportPanel : NativeToolPanelBase, INativeToolSettingsPanel, INativeToolResettablePanel, INativeToolCommandPanel
    {
        private const double CardGap = 4;
        private const double CardPadding = 8;
        private const double HeaderGap = 8;
        private const double ControlHeight = 28;
        private const double SmallControlHeight = 24;
        private const double BodyFontSize = 12;
        private const double TitleFontSize = 13;
        private const double MetaFontSize = 11;

        private readonly ComboBox _rangeCombo;
        private readonly ComboBox _subModeCombo;
        private readonly TextBox _pageFromTextBox;
        private readonly TextBox _pageToTextBox;
        private readonly TextBox _outputFolderTextBox;
        private readonly ComboBox _formatCombo;
        private readonly ComboBox _colorModeCombo;
        private readonly ComboBox _dpiCombo;
        private readonly TextBox _scaleTextBox;
        private readonly Button _scaleStepDownButton;
        private readonly Button _scaleStepUpButton;
        private readonly Button _scaleUnitXButton;
        private readonly Button _scaleUnitPercentButton;
        private readonly CheckBox _openFolderCheckBox;
        private readonly CheckBox _separatePagesCheckBox;
        private readonly CheckBox _transparentCheckBox;
        private readonly CheckBox _iccProfileCheckBox;
        private readonly CheckBox _overprintBlackCheckBox;
        private readonly CheckBox _lzwCompressionCheckBox;
        private readonly CheckBox _smoothEdgesCheckBox;
        private readonly TextBox _customerTextBox;
        private readonly ComboBox _craftCombo;
        private readonly TextBox _specTextBox;
        private readonly TextBox _qtyTextBox;
        private readonly Button _qtyStepDownButton;
        private readonly Button _qtyStepUpButton;
        private readonly ComboBox _unitCombo;
        private readonly ComboBox _joinerCombo;
        private readonly ComboBox _qtyUnitCombo;
        private readonly List<MoyuTokenSorter.TokenState> _namingTokens = new List<MoyuTokenSorter.TokenState>();
        private readonly List<Button> _rangeSegmentButtons = new List<Button>();
        private readonly List<Button> _subModeSegmentButtons = new List<Button>();
        private MoyuSegmentControl? _rangeSegmentControl;
        private MoyuSegmentControl? _subModeSegmentControl;
        private MoyuTokenSorter? _namingTokenSorter;
        private TextBlock? _previewFileNameTextBlock;
        private TextBlock? _previewMetaTextBlock;
        private UIElement? _pageRangeRow;
        private UIElement? _settingsPane;
        private UIElement? _optionsPane;
        private Button? _settingsTabButton;
        private Button? _optionsTabButton;
        private string _scaleUnit = "x";
        private bool _showOptionsTab;

        public BatchExportPanel()
        {
            var root = CreateRoot(string.Empty);

            _rangeCombo = CreateCombo("选中模式", "页面模式");
            _subModeCombo = CreateCombo("整体", "群组", "所有");
            _pageFromTextBox = CreateTextBox("1");
            _pageToTextBox = CreateTextBox("1");
            _outputFolderTextBox = CreateTextBox(GetDefaultOutputFolder());
            _formatCombo = CreateCombo("PNG", "JPG", "TIF", "PSD", "PDF", "SVG");
            _colorModeCombo = CreateCombo("自动", "CMYK", "RGB", "灰度");
            _dpiCombo = CreateCombo("自动", "72", "96", "150", "300");
            _scaleTextBox = CreateTextBox("1");
            _scaleStepDownButton = CreateScaleStepButton(false);
            _scaleStepUpButton = CreateScaleStepButton(true);
            _scaleUnitXButton = CreateScaleUnitButton("x");
            _scaleUnitPercentButton = CreateScaleUnitButton("%");
            _openFolderCheckBox = CreateSwitch(true);
            _separatePagesCheckBox = CreateSwitch(false);
            _transparentCheckBox = CreateSwitch(true);
            _iccProfileCheckBox = CreateSwitch(false);
            _overprintBlackCheckBox = CreateSwitch(false);
            _lzwCompressionCheckBox = CreateSwitch(false);
            _smoothEdgesCheckBox = CreateSwitch(false);
            _customerTextBox = CreateTextBox(string.Empty);
            _craftCombo = CreateCombo("UV印刷", "丝网印刷", "数码印刷", "热转印");
            _craftCombo.Text = "UV印刷";
            _specTextBox = CreateTextBox(string.Empty);
            _qtyTextBox = CreateTextBox("1");
            _qtyStepDownButton = CreateNumericStepButton(false, () => StepQuantityValue(-1));
            _qtyStepUpButton = CreateNumericStepButton(true, () => StepQuantityValue(1));
            _unitCombo = CreateCombo("mm", "cm", "m", "px");
            _joinerCombo = CreateCombo("_", "-", "空格");
            _qtyUnitCombo = CreateCombo("张", "套", "件");
            InitializeNamingTokens();

            ApplyCompactSizing();
            AttachPreviewRefreshHandlers();

            root.Children.Add(CreateCard(CreateModePathCard()));
            root.Children.Add(CreateCard(CreateExportSettingsCard()));
            root.Children.Add(CreateCard(CreateNamingCard()));
            root.Children.Add(CreateCard(CreatePreviewCard()));
            RefreshNamingPreview();

            var executeButton = CreateCenteredPrimaryAction("一键导出");
            executeButton.Height = 40;
            executeButton.Margin = new Thickness(0);
            root.Children.Add(executeButton);

            Content = root;
        }

        public string Action => Actions.BatchExport;

        public void ApplySettings(IReadOnlyDictionary<string, string> settings)
        {
            ApplyComboIndex(_rangeCombo, settings, "rangeIndex");
            ApplyComboIndex(_subModeCombo, settings, "subModeIndex");
            ApplyTextBox(_pageFromTextBox, settings, "pageFrom");
            ApplyTextBox(_pageToTextBox, settings, "pageTo");
            ApplyTextBox(_outputFolderTextBox, settings, "outputFolder");
            ApplyComboIndex(_formatCombo, settings, "formatIndex");
            ApplyComboIndex(_colorModeCombo, settings, "colorModeIndex");
            ApplyComboIndex(_dpiCombo, settings, "dpiIndex");
            ApplyEditableComboText(_dpiCombo, settings, "dpiText");
            ApplyTextBox(_scaleTextBox, settings, "scaleText");
            ApplyScaleUnit(settings);
            ApplyCheckBox(_openFolderCheckBox, settings, "openFolderAfterExport");
            ApplyCheckBox(_separatePagesCheckBox, settings, "separatePages");
            ApplyCheckBox(_transparentCheckBox, settings, "transparentBackground");
            ApplyCheckBox(_iccProfileCheckBox, settings, "iccProfile");
            ApplyCheckBox(_overprintBlackCheckBox, settings, "overprintBlack");
            ApplyCheckBox(_lzwCompressionCheckBox, settings, "lzwCompression");
            ApplyCheckBox(_smoothEdgesCheckBox, settings, "smoothEdges");
            ApplyTextBox(_customerTextBox, settings, "customer");
            ApplyEditableComboText(_craftCombo, settings, "craft");
            ApplyTextBox(_specTextBox, settings, "spec");
            ApplyTextBox(_qtyTextBox, settings, "qty");
            ApplyComboIndex(_unitCombo, settings, "unitIndex");
            ApplyComboIndex(_joinerCombo, settings, "joinerIndex");
            ApplyComboIndex(_qtyUnitCombo, settings, "qtyUnitIndex");
            ApplyNamingOrder(settings);
            RefreshModeLayout();
            RefreshModeSegmentButtons(_rangeSegmentButtons, _rangeCombo.SelectedIndex);
            RefreshSubModeSegmentButtons(_subModeSegmentButtons, _subModeCombo.SelectedIndex);
            RefreshTabLayout();
            RefreshNamingPreview();
        }

        public Dictionary<string, string> CaptureSettings()
        {
            return new Dictionary<string, string>
            {
                ["rangeIndex"] = _rangeCombo.SelectedIndex.ToString(CultureInfo.InvariantCulture),
                ["subModeIndex"] = _subModeCombo.SelectedIndex.ToString(CultureInfo.InvariantCulture),
                ["pageFrom"] = _pageFromTextBox.Text,
                ["pageTo"] = _pageToTextBox.Text,
                ["outputFolder"] = _outputFolderTextBox.Text,
                ["formatIndex"] = _formatCombo.SelectedIndex.ToString(CultureInfo.InvariantCulture),
                ["colorModeIndex"] = _colorModeCombo.SelectedIndex.ToString(CultureInfo.InvariantCulture),
                ["dpiIndex"] = _dpiCombo.SelectedIndex.ToString(CultureInfo.InvariantCulture),
                ["dpiText"] = GetEditableComboText(_dpiCombo),
                ["scaleText"] = _scaleTextBox.Text,
                ["scaleUnit"] = _scaleUnit,
                ["openFolderAfterExport"] = (_openFolderCheckBox.IsChecked == true).ToString(),
                ["separatePages"] = (_separatePagesCheckBox.IsChecked == true).ToString(),
                ["transparentBackground"] = (_transparentCheckBox.IsChecked == true).ToString(),
                ["iccProfile"] = (_iccProfileCheckBox.IsChecked == true).ToString(),
                ["overprintBlack"] = (_overprintBlackCheckBox.IsChecked == true).ToString(),
                ["lzwCompression"] = (_lzwCompressionCheckBox.IsChecked == true).ToString(),
                ["smoothEdges"] = (_smoothEdgesCheckBox.IsChecked == true).ToString(),
                ["customer"] = _customerTextBox.Text,
                ["craft"] = GetEditableComboText(_craftCombo),
                ["spec"] = _specTextBox.Text,
                ["qty"] = _qtyTextBox.Text,
                ["unitIndex"] = _unitCombo.SelectedIndex.ToString(CultureInfo.InvariantCulture),
                ["joinerIndex"] = _joinerCombo.SelectedIndex.ToString(CultureInfo.InvariantCulture),
                ["qtyUnitIndex"] = _qtyUnitCombo.SelectedIndex.ToString(CultureInfo.InvariantCulture),
                ["namingOrder"] = string.Join(",", _namingTokens.Select(token => token.Key))
            };
        }

        public void ResetSettings()
        {
            _rangeCombo.SelectedIndex = 0;
            _subModeCombo.SelectedIndex = 0;
            _pageFromTextBox.Text = "1";
            _pageToTextBox.Text = "1";
            _outputFolderTextBox.Text = GetDefaultOutputFolder();
            _formatCombo.SelectedIndex = 0;
            _colorModeCombo.SelectedIndex = 0;
            _dpiCombo.SelectedIndex = 0;
            SyncEditableComboText(_dpiCombo);
            _scaleUnit = "x";
            _scaleTextBox.Text = "1";
            _openFolderCheckBox.IsChecked = true;
            _separatePagesCheckBox.IsChecked = false;
            _transparentCheckBox.IsChecked = true;
            _iccProfileCheckBox.IsChecked = false;
            _overprintBlackCheckBox.IsChecked = false;
            _lzwCompressionCheckBox.IsChecked = false;
            _smoothEdgesCheckBox.IsChecked = false;
            _customerTextBox.Text = string.Empty;
            _craftCombo.SelectedIndex = 0;
            SyncEditableComboText(_craftCombo);
            _specTextBox.Text = string.Empty;
            _qtyTextBox.Text = "1";
            _unitCombo.SelectedIndex = 0;
            _joinerCombo.SelectedIndex = 0;
            _qtyUnitCombo.SelectedIndex = 0;
            _showOptionsTab = false;
            InitializeNamingTokens();
            RebuildNamingTokenPanel();
            RefreshModeLayout();
            RefreshModeSegmentButtons(_rangeSegmentButtons, _rangeCombo.SelectedIndex);
            RefreshSubModeSegmentButtons(_subModeSegmentButtons, _subModeCombo.SelectedIndex);
            RefreshTabLayout();
            RefreshScaleUnitButtons();
            RefreshNamingPreview();
        }

        public JObject CreatePayload()
        {
            var payload = new JObject
            {
                ["mode"] = _rangeCombo.SelectedIndex == 0 ? "selection" : "page",
                ["subMode"] = GetSubModeValue(),
                ["range"] = GetRangeValue(),
                ["format"] = GetSelectedString(_formatCombo, "PNG"),
                ["outputFolder"] = _outputFolderTextBox.Text,
                ["colorMode"] = GetColorModeValue(),
                ["scale"] = _scaleTextBox.Text,
                ["scaleUnit"] = _scaleUnit,
                ["transparentBackground"] = _transparentCheckBox.IsChecked == true,
                ["openFolderAfterExport"] = _openFolderCheckBox.IsChecked == true,
                ["separatePages"] = _separatePagesCheckBox.IsChecked == true,
                ["iccProfile"] = _iccProfileCheckBox.IsChecked == true,
                ["overprintBlack"] = _overprintBlackCheckBox.IsChecked == true,
                ["lzwCompression"] = _lzwCompressionCheckBox.IsChecked == true,
                ["smoothEdges"] = _smoothEdgesCheckBox.IsChecked == true,
                ["customer"] = _customerTextBox.Text,
                ["craft"] = GetEditableComboText(_craftCombo),
                ["spec"] = _specTextBox.Text,
                ["unit"] = GetSelectedString(_unitCombo, "mm"),
                ["quantity"] = _qtyTextBox.Text,
                ["quantityUnit"] = GetSelectedString(_qtyUnitCombo, string.Empty),
                ["namingParts"] = new JArray(GetSelectedNamingParts()),
                ["joiner"] = GetJoinerValue()
            };

            AddOptionalInt(payload, "pageFrom", _pageFromTextBox.Text);
            AddOptionalInt(payload, "pageTo", _pageToTextBox.Text);
            AddDpi(payload);
            return payload;
        }

        private void ApplyCompactSizing()
        {
            SetCompactCombo(_rangeCombo);
            SetCompactCombo(_subModeCombo);
            SetCompactTextBox(_pageFromTextBox, 56);
            SetCompactTextBox(_pageToTextBox, 56);
            ConfigurePageNumberTextBox(_pageFromTextBox);
            ConfigurePageNumberTextBox(_pageToTextBox);
            SetCompactTextBox(_outputFolderTextBox);
            _outputFolderTextBox.IsReadOnly = false;
            _outputFolderTextBox.ToolTip = _outputFolderTextBox.Text;
            SetCompactCombo(_formatCombo);
            SetCompactCombo(_colorModeCombo);
            SetCompactCombo(_dpiCombo);
            _dpiCombo.IsEditable = true;
            _dpiCombo.IsTextSearchEnabled = false;
            _dpiCombo.SelectionChanged += (sender, args) =>
            {
                SyncEditableComboText(_dpiCombo);
                RefreshNamingPreview();
            };
            _dpiCombo.AddHandler(System.Windows.Controls.Primitives.TextBoxBase.TextChangedEvent, new TextChangedEventHandler((sender, args) => RefreshNamingPreview()));
            ConfigureDpiComboBox(_dpiCombo);
            SetCompactTextBox(_scaleTextBox);
            ConfigureScaleTextBox(_scaleTextBox);
            _scaleTextBox.TextChanged += (sender, args) => RefreshNamingPreview();
            RefreshScaleUnitButtons();
            SetCompactTextBox(_customerTextBox);
            SetCompactCombo(_craftCombo);
            _craftCombo.IsEditable = true;
            _craftCombo.IsTextSearchEnabled = false;
            _craftCombo.SelectionChanged += (sender, args) =>
            {
                SyncEditableComboText(_craftCombo);
                RefreshNamingPreview();
            };
            _craftCombo.AddHandler(System.Windows.Controls.Primitives.TextBoxBase.TextChangedEvent, new TextChangedEventHandler((sender, args) => RefreshNamingPreview()));
            ConfigureCraftComboBox(_craftCombo);
            SetCompactTextBox(_specTextBox);
            SetCompactTextBox(_qtyTextBox);
            ConfigureQuantityTextBox(_qtyTextBox);
            SetCompactCombo(_unitCombo);
            SetCompactCombo(_joinerCombo);
            SetCompactCombo(_qtyUnitCombo);
        }

        private void AttachPreviewRefreshHandlers()
        {
            _formatCombo.SelectionChanged += (sender, args) => RefreshNamingPreview();
            _scaleTextBox.TextChanged += (sender, args) => RefreshNamingPreview();
            _customerTextBox.TextChanged += (sender, args) => RefreshNamingPreview();
            _specTextBox.TextChanged += (sender, args) => RefreshNamingPreview();
            _qtyTextBox.TextChanged += (sender, args) => RefreshNamingPreview();
            _unitCombo.SelectionChanged += (sender, args) => RefreshNamingPreview();
            _joinerCombo.SelectionChanged += (sender, args) => RefreshNamingPreview();
            _qtyUnitCombo.SelectionChanged += (sender, args) => RefreshNamingPreview();
        }

        private static void SetCompactTextBox(TextBox textBox, double width = double.NaN)
        {
            textBox.Height = ControlHeight;
            textBox.FontSize = BodyFontSize;
            if (!double.IsNaN(width))
            {
                textBox.Width = width;
            }
        }

        private static void SetCompactCombo(ComboBox comboBox, double width = double.NaN)
        {
            comboBox.Height = ControlHeight;
            comboBox.FontSize = BodyFontSize;
            if (!double.IsNaN(width))
            {
                comboBox.Width = width;
            }
        }

        private void ApplyScaleUnit(IReadOnlyDictionary<string, string> settings)
        {
            if (settings.TryGetValue("scaleUnit", out var value) && value == "%")
            {
                _scaleUnit = "%";
            }
            else if (settings.TryGetValue("scaleUnitIndex", out var indexValue)
                && int.TryParse(indexValue, NumberStyles.Integer, CultureInfo.InvariantCulture, out var index)
                && index == 1)
            {
                _scaleUnit = "%";
            }
            else
            {
                _scaleUnit = "x";
            }

            RefreshScaleUnitButtons();
        }

        private void ResetScaleDefaultForUnit()
        {
            _scaleTextBox.Text = _scaleUnit == "%" ? "100" : "1";
        }

        private void StepScaleValue(int direction)
        {
            var current = ReadScaleValueOrDefault();
            var step = _scaleUnit == "%" ? 5d : 0.5d;
            var min = _scaleUnit == "%" ? 5d : 0.5d;
            var next = System.Math.Max(min, current + (direction * step));
            _scaleTextBox.Text = FormatScaleValue(next);
        }

        private void StepQuantityValue(int direction)
        {
            var current = ReadQuantityValueOrDefault();
            var next = System.Math.Max(1, current + direction);
            _qtyTextBox.Text = next.ToString(CultureInfo.InvariantCulture);
        }

        private int ReadQuantityValueOrDefault()
        {
            if (int.TryParse((_qtyTextBox.Text ?? string.Empty).Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var value)
                && value > 0)
            {
                return value;
            }

            return 1;
        }

        private double ReadScaleValueOrDefault()
        {
            if (double.TryParse((_scaleTextBox.Text ?? string.Empty).Trim(), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var value)
                && value > 0)
            {
                return value;
            }

            return _scaleUnit == "%" ? 100d : 1d;
        }

        private static string FormatScaleValue(double value)
        {
            return value.ToString(value % 1 == 0 ? "0" : "0.##", CultureInfo.InvariantCulture);
        }

        private static void ConfigureScaleTextBox(TextBox textBox)
        {
            textBox.MaxLength = 6;
            textBox.PreviewTextInput += (sender, args) =>
            {
                args.Handled = !IsScaleTextAllowed(InsertTextAtSelection(textBox, args.Text));
            };
            DataObject.AddPastingHandler(textBox, (sender, args) =>
            {
                if (!args.DataObject.GetDataPresent(DataFormats.Text))
                {
                    args.CancelCommand();
                    return;
                }

                var text = args.DataObject.GetData(DataFormats.Text) as string ?? string.Empty;
                if (!IsScaleTextAllowed(InsertTextAtSelection(textBox, text)))
                {
                    args.CancelCommand();
                }
            });
            textBox.TextChanged += (sender, args) =>
            {
                var sanitized = SanitizeScaleText(textBox.Text);
                if (textBox.Text == sanitized)
                {
                    return;
                }

                var caretIndex = textBox.CaretIndex;
                textBox.Text = sanitized;
                textBox.CaretIndex = System.Math.Min(sanitized.Length, caretIndex);
            };
        }

        private static void ConfigureQuantityTextBox(TextBox textBox)
        {
            textBox.MaxLength = 5;
            textBox.PreviewTextInput += (sender, args) =>
            {
                args.Handled = args.Text.Any(ch => ch < '0' || ch > '9');
            };
            DataObject.AddPastingHandler(textBox, (sender, args) =>
            {
                if (!args.DataObject.GetDataPresent(DataFormats.Text))
                {
                    args.CancelCommand();
                    return;
                }

                var text = args.DataObject.GetData(DataFormats.Text) as string ?? string.Empty;
                if (text.Any(ch => ch < '0' || ch > '9'))
                {
                    args.CancelCommand();
                }
            });
            textBox.TextChanged += (sender, args) =>
            {
                var sanitized = new string((textBox.Text ?? string.Empty).Where(ch => ch >= '0' && ch <= '9').Take(5).ToArray());
                if (textBox.Text == sanitized)
                {
                    return;
                }

                var caretIndex = textBox.CaretIndex;
                textBox.Text = sanitized;
                textBox.CaretIndex = System.Math.Min(sanitized.Length, caretIndex);
            };
        }

        private static bool IsScaleTextAllowed(string value)
        {
            return SanitizeScaleText(value) == value;
        }

        private static string SanitizeScaleText(string value)
        {
            var source = value ?? string.Empty;
            var result = new List<char>(source.Length);
            var hasDot = false;
            foreach (var ch in source)
            {
                if (ch >= '0' && ch <= '9')
                {
                    result.Add(ch);
                    continue;
                }

                if (ch == '.' && !hasDot)
                {
                    hasDot = true;
                    result.Add(ch);
                }
            }

            var text = new string(result.ToArray());
            return text.Length > 6 ? text.Substring(0, 6) : text;
        }

        private static void ConfigurePageNumberTextBox(TextBox textBox)
        {
            textBox.MaxLength = 3;
            textBox.PreviewTextInput += (sender, args) =>
            {
                args.Handled = args.Text.Any(ch => ch < '0' || ch > '9');
            };
            DataObject.AddPastingHandler(textBox, (sender, args) =>
            {
                if (!args.DataObject.GetDataPresent(DataFormats.Text))
                {
                    args.CancelCommand();
                    return;
                }

                var text = args.DataObject.GetData(DataFormats.Text) as string ?? string.Empty;
                if (text.Any(ch => ch < '0' || ch > '9'))
                {
                    args.CancelCommand();
                }
            });
            textBox.TextChanged += (sender, args) =>
            {
                var sanitized = SanitizePageNumberText(textBox.Text);
                if (textBox.Text == sanitized)
                {
                    return;
                }

                var caretIndex = textBox.CaretIndex;
                textBox.Text = sanitized;
                textBox.CaretIndex = System.Math.Min(sanitized.Length, caretIndex);
            };
        }

        private static string SanitizePageNumberText(string value)
        {
            if (string.IsNullOrEmpty(value))
            {
                return string.Empty;
            }

            return new string(value.Where(ch => ch >= '0' && ch <= '9').Take(3).ToArray());
        }

        private static void ConfigureDpiComboBox(ComboBox comboBox)
        {
            comboBox.MaxDropDownHeight = 160;
            ConfigurePositiveIntegerComboBox(comboBox, 5, allowAuto: true);
        }

        private static void ConfigurePositiveIntegerComboBox(ComboBox comboBox, int maxLength, bool allowAuto = false)
        {
            comboBox.Loaded += (sender, args) =>
            {
                if (comboBox.Template.FindName("PART_EditableTextBox", comboBox) is TextBox textBox)
                {
                    textBox.MaxLength = maxLength;
                    textBox.PreviewTextInput += (textSender, textArgs) =>
                    {
                        var nextText = InsertTextAtSelection(textBox, textArgs.Text);
                        textArgs.Handled = !IsPositiveIntegerTextAllowed(nextText, maxLength, allowAuto);
                    };
                    DataObject.AddPastingHandler(textBox, (pasteSender, pasteArgs) =>
                    {
                        if (!pasteArgs.DataObject.GetDataPresent(DataFormats.Text))
                        {
                            pasteArgs.CancelCommand();
                            return;
                        }

                        var pasteText = pasteArgs.DataObject.GetData(DataFormats.Text) as string ?? string.Empty;
                        if (!IsPositiveIntegerTextAllowed(InsertTextAtSelection(textBox, pasteText), maxLength, allowAuto))
                        {
                            pasteArgs.CancelCommand();
                        }
                    });
                    textBox.TextChanged += (textSender, textArgs) =>
                    {
                        var sanitized = SanitizePositiveIntegerText(textBox.Text, maxLength, allowAuto);
                        if (textBox.Text == sanitized)
                        {
                            return;
                        }

                        var caretIndex = textBox.CaretIndex;
                        textBox.Text = sanitized;
                        textBox.CaretIndex = System.Math.Min(sanitized.Length, caretIndex);
                    };
                }
            };
        }

        private static void ConfigureCraftComboBox(ComboBox comboBox)
        {
            comboBox.Loaded += (sender, args) =>
            {
                if (comboBox.Template.FindName("PART_EditableTextBox", comboBox) is TextBox textBox)
                {
                    textBox.MaxLength = 32;
                    textBox.PreviewTextInput += (textSender, textArgs) =>
                    {
                        textArgs.Handled = textArgs.Text.Any(IsInvalidNamingChar);
                    };
                    DataObject.AddPastingHandler(textBox, (pasteSender, pasteArgs) =>
                    {
                        if (!pasteArgs.DataObject.GetDataPresent(DataFormats.Text))
                        {
                            pasteArgs.CancelCommand();
                            return;
                        }

                        var pasteText = pasteArgs.DataObject.GetData(DataFormats.Text) as string ?? string.Empty;
                        if (pasteText.Any(IsInvalidNamingChar))
                        {
                            pasteArgs.CancelCommand();
                        }
                    });
                    textBox.TextChanged += (textSender, textArgs) =>
                    {
                        var sanitized = SanitizeNamingText(textBox.Text, 32);
                        if (textBox.Text == sanitized)
                        {
                            return;
                        }

                        var caretIndex = textBox.CaretIndex;
                        textBox.Text = sanitized;
                        textBox.CaretIndex = System.Math.Min(sanitized.Length, caretIndex);
                    };
                }
            };
        }

        private static string InsertTextAtSelection(TextBox textBox, string text)
        {
            var source = textBox.Text ?? string.Empty;
            var start = System.Math.Max(0, textBox.SelectionStart);
            var length = System.Math.Max(0, textBox.SelectionLength);
            if (start > source.Length)
            {
                start = source.Length;
            }

            if (start + length > source.Length)
            {
                length = source.Length - start;
            }

            return source.Remove(start, length).Insert(start, text);
        }

        private static bool IsPositiveIntegerTextAllowed(string value, int maxLength, bool allowAuto)
        {
            if (string.IsNullOrEmpty(value))
            {
                return true;
            }

            if (allowAuto
                && (string.Equals(value, "自动", System.StringComparison.OrdinalIgnoreCase)
                    || string.Equals(value, "Auto", System.StringComparison.OrdinalIgnoreCase)))
            {
                return true;
            }

            return value.Length <= maxLength && value.All(ch => ch >= '0' && ch <= '9');
        }

        private static string SanitizePositiveIntegerText(string value, int maxLength, bool allowAuto)
        {
            if (allowAuto
                && (string.Equals(value, "自动", System.StringComparison.OrdinalIgnoreCase)
                    || string.Equals(value, "Auto", System.StringComparison.OrdinalIgnoreCase)))
            {
                return value;
            }

            return new string((value ?? string.Empty).Where(ch => ch >= '0' && ch <= '9').Take(maxLength).ToArray());
        }

        private static string SanitizeNamingText(string value, int maxLength)
        {
            var text = new string((value ?? string.Empty).Where(ch => !IsInvalidNamingChar(ch)).ToArray()).Trim();
            return text.Length <= maxLength ? text : text.Substring(0, maxLength);
        }

        private static bool IsInvalidNamingChar(char ch)
        {
            return char.IsControl(ch) || Path.GetInvalidFileNameChars().Contains(ch);
        }

        private CheckBox CreateSwitch(bool isChecked)
        {
            var checkBox = new CheckBox
            {
                IsChecked = isChecked,
                Margin = new Thickness(0)
            };
            checkBox.SetResourceReference(StyleProperty, "MoyuSwitch");
            return checkBox;
        }

        private static Border CreateCard(UIElement content)
        {
            return CreateCard(content, new Thickness(CardPadding));
        }

        private static Border CreateCard(UIElement content, Thickness padding)
        {
            var card = new Border
            {
                Margin = new Thickness(0, 0, 0, CardGap),
                Padding = padding,
                Child = content
            };
            card.SetResourceReference(StyleProperty, "MoyuPanelCard");
            return card;
        }

        private UIElement CreateModePathCard()
        {
            var stack = new StackPanel();
            stack.Children.Add(CreateModeSegmentControl(
                _rangeCombo,
                _rangeSegmentButtons,
                new[] { "选中模式", "页面模式" }));
            stack.Children.Add(CreateSubModeSegmentControl(
                _subModeCombo,
                _subModeSegmentButtons,
                new[] { "整体", "群组", "所有" }));
            _pageRangeRow = CreatePageRangeRow();
            stack.Children.Add(_pageRangeRow);
            stack.Children.Add(CreateDirectoryRow());
            RefreshModeLayout();
            return stack;
        }

        private UIElement CreateExportSettingsCard()
        {
            var stack = new StackPanel();
            stack.Children.Add(CreateTabHeader());

            _settingsPane = new StackPanel
            {
                Children =
                {
                    CreateTwoColumnFields(
                CreateCompactField("格式", _formatCombo),
                        CreateCompactField("颜色", _colorModeCombo)),
                    CreateTwoColumnFields(
                CreateCompactField("DPI", _dpiCombo),
                        CreateCompactField("倍数", CreateScaleEditor()))
                }
            };

            _optionsPane = CreateSwitchGrid();
            stack.Children.Add(_settingsPane);
            stack.Children.Add(_optionsPane);
            RefreshTabLayout();
            return stack;
        }

        private UIElement CreateNamingCard()
        {
            var stack = new StackPanel();
            stack.Children.Add(CreateCardHeader("文件命名"));
            stack.Children.Add(CreateNamingTokenPool());
            stack.Children.Add(CreateCustomerCraftRow());
            stack.Children.Add(CreateUnitQuantityRow());
            return stack;
        }

        private UIElement CreatePreviewCard()
        {
            var stack = new StackPanel();
            var header = new Grid { Margin = new Thickness(0, 0, 0, HeaderGap) };
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var title = CreateCardTitle("数据预览");
            header.Children.Add(title);

            var tag = CreateNeutralTag("命名预览");
            Grid.SetColumn(tag, 1);
            header.Children.Add(tag);
            stack.Children.Add(header);

            _previewFileNameTextBlock = new TextBlock
            {
                Text = string.Empty,
                Margin = new Thickness(0, 0, 0, 4),
                TextWrapping = TextWrapping.Wrap,
                HorizontalAlignment = HorizontalAlignment.Left,
                VerticalAlignment = VerticalAlignment.Center
            };
            _previewFileNameTextBlock.SetResourceReference(TextBlock.ForegroundProperty, "MoyuTextPrimary");

            _previewMetaTextBlock = new TextBlock
            {
                Text = string.Empty,
                Margin = new Thickness(0),
                TextWrapping = TextWrapping.Wrap,
                HorizontalAlignment = HorizontalAlignment.Left,
                VerticalAlignment = VerticalAlignment.Center
            };
            _previewMetaTextBlock.SetResourceReference(StyleProperty, "MoyuDescriptionText");

            var previewStack = new StackPanel();
            previewStack.Children.Add(_previewFileNameTextBlock);
            previewStack.Children.Add(_previewMetaTextBlock);
            var emptyShell = new Border
            {
                MinHeight = 56,
                Padding = new Thickness(8, 8, 8, 8),
                BorderThickness = new Thickness(0, 1, 0, 0),
                Child = previewStack
            };
            emptyShell.SetResourceReference(BorderBrushProperty, "MoyuBorderDefault");
            stack.Children.Add(emptyShell);
            return stack;
        }

        private UIElement CreateModeSegmentControl(ComboBox source, List<Button> buttons, string[] labels)
        {
            var items = labels
                .Select((label, index) => new MoyuSegmentItem(label, GetModeSegmentIconName(index)))
                .ToArray();
            _rangeSegmentControl = new MoyuSegmentControl(
                items,
                source.SelectedIndex,
                index =>
                {
                    source.SelectedIndex = index;
                    RefreshModeLayout();
                },
                new MoyuSegmentControlOptions
                {
                    ButtonStyleKey = "MoyuModeSegmentButton",
                    Height = 32,
                    IconSize = 13,
                    ButtonPadding = new Thickness(12, 0, 12, 0),
                    UseModeCornerRadius = true,
                    InactiveBackgroundKey = "MoyuBgHover"
                });
            buttons.Clear();
            buttons.AddRange(_rangeSegmentControl.Buttons);
            source.SelectionChanged += (sender, args) =>
            {
                RefreshModeLayout();
                _rangeSegmentControl.Refresh(source.SelectedIndex);
            };
            return _rangeSegmentControl.View;
        }

        private static void RefreshModeSegmentButtons(IReadOnlyList<Button> buttons, int selectedIndex)
        {
            for (var index = 0; index < buttons.Count; index++)
            {
                var button = buttons[index];
                button.SetResourceReference(BackgroundProperty, index == selectedIndex ? "MoyuAccentPrimary" : "MoyuBgHover");
                button.SetResourceReference(ForegroundProperty, index == selectedIndex ? "MoyuTextOnAccent" : "MoyuTextTertiary");
                button.BorderThickness = new Thickness(0);
            }
        }

        private static string[] GetComboLabels(ComboBox comboBox)
        {
            var labels = new string[comboBox.Items.Count];
            for (var index = 0; index < comboBox.Items.Count; index++)
            {
                labels[index] = comboBox.Items[index]?.ToString() ?? string.Empty;
            }

            return labels;
        }

        private UIElement CreateSubModeSegmentControl(ComboBox source, List<Button> buttons, string[] labels)
        {
            var items = labels
                .Select((label, index) => new MoyuSegmentItem(label, GetSubModeSegmentIconName(index)))
                .ToArray();
            _subModeSegmentControl = new MoyuSegmentControl(
                items,
                source.SelectedIndex,
                index =>
                {
                    source.SelectedIndex = index;
                    RefreshModeLayout();
                },
                new MoyuSegmentControlOptions
                {
                    ButtonStyleKey = "MoyuSegmentTabButton",
                    Height = 28,
                    IconSize = 12,
                    ButtonPadding = new Thickness(8, 0, 8, 0),
                    ShellPadding = new Thickness(4),
                    UseShellBorder = true,
                    InactiveBackgroundKey = "MoyuBgSurface"
                });
            buttons.Clear();
            buttons.AddRange(_subModeSegmentControl.Buttons);
            source.SelectionChanged += (sender, args) =>
            {
                RefreshModeLayout();
                _subModeSegmentControl.Refresh(source.SelectedIndex);
            };
            return _subModeSegmentControl.View;
        }

        private static string GetModeSegmentIconName(int index)
        {
            return index == 0 ? "Copy" : "Page";
        }

        private static string GetSubModeSegmentIconName(int index)
        {
            if (index == 0)
            {
                return "LayoutFour";
            }

            return index == 1 ? "Group" : "AllApplication";
        }

        private static void RefreshSubModeSegmentButtons(IReadOnlyList<Button> buttons, int selectedIndex)
        {
            for (var index = 0; index < buttons.Count; index++)
            {
                var button = buttons[index];
                button.SetResourceReference(BackgroundProperty, index == selectedIndex ? "MoyuAccentPrimary" : "MoyuBgSurface");
                button.SetResourceReference(ForegroundProperty, index == selectedIndex ? "MoyuTextOnAccent" : "MoyuTextTertiary");
                button.BorderThickness = new Thickness(0);
            }
        }

        private UIElement CreatePageRangeRow()
        {
            var row = new Grid { Margin = new Thickness(0, 0, 0, 12) };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(32) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(4) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(56) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(4) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(12) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(4) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(56) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(4) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(20) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(8) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(48) });

            var label = CreateInlineLabel("页面");
            Grid.SetColumn(label, 0);
            row.Children.Add(label);

            Grid.SetColumn(_pageFromTextBox, 2);
            row.Children.Add(_pageFromTextBox);

            var separator = CreateInlineLabel("-");
            separator.HorizontalAlignment = HorizontalAlignment.Center;
            Grid.SetColumn(separator, 4);
            row.Children.Add(separator);

            Grid.SetColumn(_pageToTextBox, 6);
            row.Children.Add(_pageToTextBox);

            var unit = CreateInlineLabel("页");
            Grid.SetColumn(unit, 8);
            row.Children.Add(unit);

            var all = CreateSmallActionButton("全部");
            all.Click += async (sender, args) => await ReadDocumentPageRangeAsync();
            Grid.SetColumn(all, 10);
            row.Children.Add(all);
            return row;
        }

        private void RefreshModeLayout()
        {
            if (_pageRangeRow != null)
            {
                _pageRangeRow.Visibility = _rangeCombo.SelectedIndex == 1 ? Visibility.Visible : Visibility.Collapsed;
            }
        }

        private UIElement CreateTabHeader()
        {
            var row = new Grid { Margin = new Thickness(0, 0, 0, HeaderGap) };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(12) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var title = CreateCardTitle("导出参数");
            Grid.SetColumn(title, 0);
            row.Children.Add(title);

            var tabs = CreateTabSegment();
            Grid.SetColumn(tabs, 2);
            row.Children.Add(tabs);

            var aiTag = CreateNeutralTag("AI 推荐");
            Grid.SetColumn(aiTag, 4);
            row.Children.Add(aiTag);
            return row;
        }

        private UIElement CreateTabSegment()
        {
            var segment = new Grid();
            segment.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(72) });
            segment.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(4) });
            segment.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(72) });

            _settingsTabButton = CreateTabButton("导出设置");
            _settingsTabButton.Click += (sender, args) =>
            {
                _showOptionsTab = false;
                RefreshTabLayout();
            };
            Grid.SetColumn(_settingsTabButton, 0);
            segment.Children.Add(_settingsTabButton);

            _optionsTabButton = CreateTabButton("其他选项");
            _optionsTabButton.Click += (sender, args) =>
            {
                _showOptionsTab = true;
                RefreshTabLayout();
            };
            Grid.SetColumn(_optionsTabButton, 2);
            segment.Children.Add(_optionsTabButton);

            var shell = new Border
            {
                Padding = new Thickness(0),
                Child = segment
            };
            return shell;
        }

        private static Button CreateTabButton(string text)
        {
            var button = new Button
            {
                Content = text,
                Height = SmallControlHeight,
                Padding = new Thickness(10, 0, 10, 0),
                FontSize = BodyFontSize,
                FontWeight = FontWeights.Normal,
                Focusable = false
            };
            button.SetResourceReference(StyleProperty, "MoyuSegmentTabButton");
            return button;
        }

        private void RefreshTabLayout()
        {
            if (_settingsPane != null)
            {
                _settingsPane.Visibility = _showOptionsTab ? Visibility.Collapsed : Visibility.Visible;
            }

            if (_optionsPane != null)
            {
                _optionsPane.Visibility = _showOptionsTab ? Visibility.Visible : Visibility.Collapsed;
            }

            if (_settingsTabButton != null)
            {
                ApplyTabButtonState(_settingsTabButton, !_showOptionsTab);
            }

            if (_optionsTabButton != null)
            {
                ApplyTabButtonState(_optionsTabButton, _showOptionsTab);
            }
        }

        private static void ApplyTabButtonState(Button button, bool active)
        {
            button.SetResourceReference(BackgroundProperty, active ? "MoyuAccentPrimary" : "MoyuBgHover");
            button.SetResourceReference(ForegroundProperty, active ? "MoyuTextOnAccent" : "MoyuTextTertiary");
            button.BorderThickness = new Thickness(0);
        }

        private static Border CreateTag(string text)
        {
            var label = new TextBlock
            {
                Text = text,
                FontSize = MetaFontSize,
                FontWeight = FontWeights.Normal,
                VerticalAlignment = VerticalAlignment.Center
            };
            label.SetResourceReference(TextBlock.ForegroundProperty, "MoyuAccentPrimary");

            var tag = new Border
            {
                Height = 24,
                Padding = new Thickness(8, 0, 8, 0),
                Child = label
            };
            tag.SetResourceReference(StyleProperty, "MoyuStatusTag");
            return tag;
        }

        private static Border CreateNeutralTag(string text)
        {
            var label = new TextBlock
            {
                Text = text,
                FontSize = MetaFontSize,
                FontWeight = FontWeights.Normal,
                VerticalAlignment = VerticalAlignment.Center
            };
            label.SetResourceReference(TextBlock.ForegroundProperty, "MoyuTextTertiary");

            var tag = new Border
            {
                Height = 24,
                Padding = new Thickness(8, 0, 8, 0),
                CornerRadius = new CornerRadius(4),
                Child = label
            };
            tag.SetResourceReference(BackgroundProperty, "MoyuBgHover");
            return tag;
        }

        private static UIElement CreateCardHeader(string title)
        {
            var content = CreateCardTitle(title);
            content.Margin = new Thickness(0, 0, 0, HeaderGap);
            return content;
        }

        private static FrameworkElement CreateCardTitle(string title)
        {
            var content = new Grid
            {
                Height = 18,
                VerticalAlignment = VerticalAlignment.Center,
                SnapsToDevicePixels = true,
                UseLayoutRounding = true
            };
            content.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(18) });
            content.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var icon = CreateCardTitleIcon(title);
            Grid.SetColumn(icon, 0);
            content.Children.Add(icon);

            var text = new TextBlock
            {
                Text = title,
                FontSize = TitleFontSize,
                FontWeight = FontWeights.Normal,
                LineHeight = 18,
                LineStackingStrategy = LineStackingStrategy.BlockLineHeight,
                Margin = new Thickness(0),
                VerticalAlignment = VerticalAlignment.Center
            };
            text.SetResourceReference(StyleProperty, "MoyuFieldLabel");
            text.SetResourceReference(TextBlock.ForegroundProperty, "MoyuTextPrimary");
            Grid.SetColumn(text, 1);
            content.Children.Add(text);
            return content;
        }

        private static UIElement CreateCardTitleIcon(string title)
        {
            var icon = NativeIconPark.Create(GetCardTitleIconName(title), 14, "MoyuTextPrimary");
            icon.HorizontalAlignment = HorizontalAlignment.Left;
            icon.VerticalAlignment = VerticalAlignment.Center;
            icon.SnapsToDevicePixels = true;
            icon.UseLayoutRounding = true;
            return icon;
        }

        private static string GetCardTitleIconName(string title)
        {
            switch (title)
            {
                case "文件命名":
                    return "Text";
                case "数据预览":
                    return "Table";
                default:
                    return "SettingConfig";
            }
        }

        private static Grid CreateTwoColumnFields(UIElement first, UIElement second)
        {
            var grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(20) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            Grid.SetColumn(first, 0);
            Grid.SetColumn(second, 2);
            grid.Children.Add(first);
            grid.Children.Add(second);
            return grid;
        }

        private static Grid CreateCompactField(string label, UIElement editor, double bottom = 8)
        {
            var grid = new Grid { Margin = new Thickness(0, 0, 0, bottom) };
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(48) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(4) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            var labelBlock = new TextBlock
            {
                Text = label,
                Margin = new Thickness(0),
                VerticalAlignment = VerticalAlignment.Center,
                TextWrapping = TextWrapping.NoWrap
            };
            labelBlock.SetResourceReference(StyleProperty, "MoyuFieldLabel");
            Grid.SetColumn(labelBlock, 0);
            grid.Children.Add(labelBlock);

            Grid.SetColumn(editor, 2);
            grid.Children.Add(editor);
            return grid;
        }

        private UIElement CreateScaleEditor()
        {
            var grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(4) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(68) });

            var inputStepper = CreateScaleInputStepper();
            Grid.SetColumn(inputStepper, 0);
            grid.Children.Add(inputStepper);
            var unitSegment = CreateScaleUnitSegment();
            Grid.SetColumn(unitSegment, 2);
            grid.Children.Add(unitSegment);
            return grid;
        }

        private UIElement CreateScaleInputStepper()
        {
            return MoyuInputStepper.Create(_scaleTextBox, _scaleStepUpButton, _scaleStepDownButton, ControlHeight);
        }

        private UIElement CreateQuantityInputStepper()
        {
            return MoyuInputStepper.Create(_qtyTextBox, _qtyStepUpButton, _qtyStepDownButton, ControlHeight);
        }

        private UIElement CreateScaleStepper()
        {
            return MoyuInputStepper.CreateStepper(_scaleStepUpButton, _scaleStepDownButton);
        }

        private Button CreateScaleStepButton(bool increase)
        {
            return CreateNumericStepButton(increase, () => StepScaleValue(increase ? 1 : -1));
        }

        private Button CreateNumericStepButton(bool increase, Action onClick)
        {
            return MoyuInputStepper.CreateStepButton(increase, onClick);
        }

        private UIElement CreateScaleUnitSegment()
        {
            var grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            Grid.SetColumn(_scaleUnitXButton, 0);
            grid.Children.Add(_scaleUnitXButton);
            Grid.SetColumn(_scaleUnitPercentButton, 1);
            grid.Children.Add(_scaleUnitPercentButton);
            return grid;
        }

        private Button CreateScaleUnitButton(string text)
        {
            var button = new Button
            {
                Content = text,
                Height = ControlHeight,
                MinWidth = 0,
                Padding = new Thickness(0),
                FontSize = BodyFontSize,
                Focusable = false
            };
            button.SetResourceReference(StyleProperty, "MoyuSegmentTabButton");
            button.Click += (sender, args) =>
            {
                _scaleUnit = text == "%" ? "%" : "x";
                ResetScaleDefaultForUnit();
                RefreshScaleUnitButtons();
                RefreshNamingPreview();
            };
            return button;
        }

        private void RefreshScaleUnitButtons()
        {
            RefreshScaleUnitButton(_scaleUnitXButton, _scaleUnit == "x", true);
            RefreshScaleUnitButton(_scaleUnitPercentButton, _scaleUnit == "%", false);
        }

        private static void RefreshScaleUnitButton(Button button, bool active, bool first)
        {
            button.SetResourceReference(BackgroundProperty, active ? "MoyuAccentPrimary" : "MoyuBgSurface");
            button.SetResourceReference(ForegroundProperty, active ? "MoyuTextOnAccent" : "MoyuTextTertiary");
            button.BorderThickness = new Thickness(0);
            button.Tag = first ? new CornerRadius(4, 0, 0, 4) : new CornerRadius(0, 4, 4, 0);
        }

        private UIElement CreateSwitchGrid()
        {
            var grid = new Grid { Margin = new Thickness(0, 0, 0, 0) };
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(12) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(12) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(12) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            AddSwitchRow(grid, 0, 0, "导出打开", _openFolderCheckBox);
            AddSwitchRow(grid, 0, 2, "ICC 配置", _iccProfileCheckBox);
            AddSwitchRow(grid, 0, 4, "叠印黑", _overprintBlackCheckBox);
            AddSwitchRow(grid, 0, 6, "透明背景", _transparentCheckBox);
            AddSwitchRow(grid, 1, 0, "LZW 压缩", _lzwCompressionCheckBox);
            AddSwitchRow(grid, 1, 2, "光滑边缘", _smoothEdgesCheckBox);
            return grid;
        }

        private static TextBlock CreateInlineLabel(string text)
        {
            var label = new TextBlock
            {
                Text = text,
                VerticalAlignment = VerticalAlignment.Center
            };
            label.SetResourceReference(StyleProperty, "MoyuFieldLabel");
            label.Margin = new Thickness(0);
            return label;
        }

        private static Button CreateSmallActionButton(string text)
        {
            var button = new Button
            {
                Content = text,
                Height = ControlHeight,
                MinHeight = 0,
                MinWidth = 48,
                Padding = new Thickness(8, 0, 8, 0),
                FontSize = BodyFontSize,
                FontWeight = FontWeights.Normal,
                VerticalAlignment = VerticalAlignment.Center
            };
            button.SetResourceReference(StyleProperty, "MoyuSecondaryButton");
            return button;
        }

        private UIElement CreateCustomerCraftRow()
        {
            var row = new Grid { Margin = new Thickness(0, 8, 0, 0) };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(20) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            var customerValueButton = CreateSmallActionButton("取值");
            customerValueButton.Click += async (sender, args) => await ReadDocumentInfoToCustomerAsync();
            var customer = CreateInlineNamingField("客户", _customerTextBox, customerValueButton);
            Grid.SetColumn(customer, 0);
            row.Children.Add(customer);

            var craft = CreateNamingRow("工艺", _craftCombo);
            Grid.SetColumn(craft, 2);
            row.Children.Add(craft);
            return row;
        }

        private static UIElement CreateInlineNamingField(string label, UIElement primary, UIElement secondary)
        {
            var row = new Grid();
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(32) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(4) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(4) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(48) });

            var labelBlock = CreateInlineLabel(label);
            Grid.SetColumn(labelBlock, 0);
            row.Children.Add(labelBlock);

            Grid.SetColumn(primary, 2);
            row.Children.Add(primary);

            Grid.SetColumn(secondary, 4);
            row.Children.Add(secondary);
            return row;
        }

        private static UIElement CreateNamingRow(string label, UIElement primary, UIElement? secondary = null)
        {
            var row = new Grid { Margin = new Thickness(0, 8, 0, 0) };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(32) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(4) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            if (secondary != null)
            {
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(4) });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            }

            var labelBlock = CreateInlineLabel(label);
            Grid.SetColumn(labelBlock, 0);
            row.Children.Add(labelBlock);

            Grid.SetColumn(primary, 2);
            row.Children.Add(primary);

            if (secondary != null)
            {
                Grid.SetColumn(secondary, 4);
                row.Children.Add(secondary);
            }

            return row;
        }

        private UIElement CreateUnitQuantityRow()
        {
            var row = new Grid { Margin = new Thickness(0, 8, 0, 0) };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(32) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(4) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(20) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(32) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(4) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(4) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(20) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(32) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(4) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            var unitLabel = CreateInlineLabel("单位");
            Grid.SetColumn(unitLabel, 0);
            row.Children.Add(unitLabel);

            Grid.SetColumn(_unitCombo, 2);
            row.Children.Add(_unitCombo);

            var quantityLabel = CreateInlineLabel("数量");
            Grid.SetColumn(quantityLabel, 4);
            row.Children.Add(quantityLabel);

            var quantityEditor = CreateQuantityInputStepper();
            Grid.SetColumn(quantityEditor, 6);
            row.Children.Add(quantityEditor);

            Grid.SetColumn(_qtyUnitCombo, 8);
            row.Children.Add(_qtyUnitCombo);

            var joinLabel = CreateInlineLabel("连接");
            Grid.SetColumn(joinLabel, 10);
            row.Children.Add(joinLabel);

            Grid.SetColumn(_joinerCombo, 12);
            row.Children.Add(_joinerCombo);

            return row;
        }

        private static void AddSwitchRow(Grid grid, int row, int column, string label, CheckBox switchBox)
        {
            while (grid.RowDefinitions.Count <= row)
            {
                grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            }

            var item = new Grid
            {
                Margin = new Thickness(0, 0, 0, row == 1 ? 0 : 8),
                HorizontalAlignment = HorizontalAlignment.Left
            };
            item.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            item.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(4) });
            item.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var text = new TextBlock
            {
                Text = label,
                VerticalAlignment = VerticalAlignment.Center
            };
            text.SetResourceReference(StyleProperty, "MoyuFieldLabel");
            text.Margin = new Thickness(0);
            item.Children.Add(text);

            Grid.SetColumn(switchBox, 2);
            item.Children.Add(switchBox);

            Grid.SetRow(item, row);
            Grid.SetColumn(item, column);
            grid.Children.Add(item);
        }

        private UIElement CreateNamingTokenPool()
        {
            _namingTokenSorter = new MoyuTokenSorter(_namingTokens, RefreshNamingPreview, BodyFontSize);
            return _namingTokenSorter.View;
        }

        private void InitializeNamingTokens()
        {
            _namingTokens.Clear();
            _namingTokens.Add(new MoyuTokenSorter.TokenState("客户", "customer", false));
            _namingTokens.Add(new MoyuTokenSorter.TokenState("工艺", "craft", false));
            _namingTokens.Add(new MoyuTokenSorter.TokenState("规格", "spec", false));
            _namingTokens.Add(new MoyuTokenSorter.TokenState("数量", "quantity", false));
            _namingTokens.Add(new MoyuTokenSorter.TokenState("日期", "date", false));
            _namingTokens.Add(new MoyuTokenSorter.TokenState("序号", "sequence", true));
        }

        private void RebuildNamingTokenPanel()
        {
            _namingTokenSorter?.Rebuild();
        }

        private Grid CreateDirectoryRow()
        {
            const double labelWidth = 32;
            const double buttonWidth = 48;

            var grid = new Grid
            {
                Margin = new Thickness(0, 0, 0, 0),
                HorizontalAlignment = HorizontalAlignment.Stretch
            };
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(labelWidth) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(4) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(8) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(buttonWidth) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(8) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(buttonWidth) });

            var labelBlock = new TextBlock
            {
                Text = "路径",
                VerticalAlignment = VerticalAlignment.Center
            };
            labelBlock.SetResourceReference(StyleProperty, "MoyuFieldLabel");
            labelBlock.Margin = new Thickness(0);
            Grid.SetColumn(labelBlock, 0);
            grid.Children.Add(labelBlock);

            Grid.SetColumn(_outputFolderTextBox, 2);
            grid.Children.Add(_outputFolderTextBox);

            var browseButton = CreatePathButton("浏览");
            browseButton.Click += (sender, args) => BrowseOutputFolder();
            Grid.SetColumn(browseButton, 4);
            grid.Children.Add(browseButton);

            var resetButton = CreatePathButton("获取");
            resetButton.Click += async (sender, args) => await ReadDocumentInfoToOutputFolderAsync();
            Grid.SetColumn(resetButton, 6);
            grid.Children.Add(resetButton);

            return grid;
        }

        private static Button CreatePathButton(string text)
        {
            var button = new Button
            {
                Content = text,
                Height = ControlHeight,
                MinHeight = 0,
                Width = 48,
                Padding = new Thickness(0),
                FontSize = BodyFontSize,
                FontWeight = FontWeights.Normal,
                VerticalAlignment = VerticalAlignment.Center
            };
            button.SetResourceReference(StyleProperty, "MoyuSecondaryButton");
            return button;
        }

        private void SetOutputFolder(string path)
        {
            _outputFolderTextBox.Text = path;
            _outputFolderTextBox.ToolTip = path;
        }

        private async System.Threading.Tasks.Task ReadDocumentInfoToOutputFolderAsync()
        {
            var info = await ReadDocumentInfoAsync();
            if (info != null && !string.IsNullOrWhiteSpace(info.Value.Directory))
            {
                SetOutputFolder(info.Value.Directory);
            }
        }

        private async System.Threading.Tasks.Task ReadDocumentInfoToCustomerAsync()
        {
            var info = await ReadDocumentInfoAsync();
            if (info != null && !string.IsNullOrWhiteSpace(info.Value.NameWithoutExtension))
            {
                _customerTextBox.Text = info.Value.NameWithoutExtension;
            }
        }

        private async System.Threading.Tasks.Task ReadDocumentPageRangeAsync()
        {
            var info = await ReadDocumentInfoAsync();
            _pageFromTextBox.Text = "1";
            _pageToTextBox.Text = info != null && info.Value.PageCount > 0
                ? info.Value.PageCount.ToString(CultureInfo.InvariantCulture)
                : "1";
        }

        private async System.Threading.Tasks.Task<(string Directory, string NameWithoutExtension, int PageCount)?> ReadDocumentInfoAsync()
        {
            try
            {
                var response = await NativeToolCommandExecutor
                    .ExecuteAsync(Actions.BatchExportReadDocumentInfo, new JObject(), System.Threading.CancellationToken.None)
                    .ConfigureAwait(true);
                if (!response.Success)
                {
                    return null;
                }

                return (
                    response.Payload.Value<string>("documentDirectory") ?? string.Empty,
                    response.Payload.Value<string>("documentNameWithoutExtension") ?? string.Empty,
                    response.Payload.Value<int?>("pageCount") ?? 0);
            }
            catch
            {
                return null;
            }
        }

        private void BrowseOutputFolder()
        {
            using (var dialog = new Forms.FolderBrowserDialog())
            {
                dialog.Description = "选择导出目录";
                dialog.ShowNewFolderButton = true;
                if (Directory.Exists(_outputFolderTextBox.Text))
                {
                    dialog.SelectedPath = _outputFolderTextBox.Text;
                }

                if (dialog.ShowDialog() == Forms.DialogResult.OK && !string.IsNullOrWhiteSpace(dialog.SelectedPath))
                {
                    SetOutputFolder(dialog.SelectedPath);
                }
            }
        }

        private string GetRangeValue()
        {
            switch (_rangeCombo.SelectedIndex)
            {
                case 1:
                    return ToolRange.Document.ToString();
                default:
                    return ToolRange.Selection.ToString();
            }
        }

        private string GetSubModeValue()
        {
            switch (_subModeCombo.SelectedIndex)
            {
                case 1:
                    return "group";
                case 2:
                    return "all";
                default:
                    return "whole";
            }
        }

        private string GetColorModeValue()
        {
            switch (_colorModeCombo.SelectedIndex)
            {
                case 1:
                    return "CMYK";
                case 2:
                    return "RGB";
                case 3:
                    return "Gray";
                default:
                    return "Auto";
            }
        }

        private string GetJoinerValue()
        {
            switch (_joinerCombo.SelectedIndex)
            {
                case 1:
                    return "-";
                case 2:
                    return " ";
                default:
                    return "_";
            }
        }

        private IEnumerable<string> GetSelectedNamingParts()
        {
            return _namingTokens
                .Where(token => token.IsChecked)
                .Select(token => token.Key)
                .ToArray();
        }

        private void ApplyNamingOrder(IReadOnlyDictionary<string, string> settings)
        {
            if (!settings.TryGetValue("namingOrder", out var orderValue) || string.IsNullOrWhiteSpace(orderValue))
            {
                return;
            }

            var orderedKeys = orderValue
                .Split(new[] { ',' }, System.StringSplitOptions.RemoveEmptyEntries)
                .Select(value => value.Trim())
                .Where(value => value.Length > 0)
                .ToList();
            if (orderedKeys.Count == 0)
            {
                return;
            }

            if (_namingTokenSorter != null)
            {
                _namingTokenSorter.ApplyOrder(orderedKeys);
                return;
            }

            var next = new List<MoyuTokenSorter.TokenState>();
            foreach (var key in orderedKeys)
            {
                var token = _namingTokens.FirstOrDefault(item => string.Equals(item.Key, key, StringComparison.OrdinalIgnoreCase));
                if (token != null && !next.Contains(token))
                {
                    next.Add(token);
                }
            }

            foreach (var token in _namingTokens)
            {
                if (!next.Contains(token))
                {
                    next.Add(token);
                }
            }

            _namingTokens.Clear();
            _namingTokens.AddRange(next);
        }

        private void RefreshNamingPreview()
        {
            if (_previewFileNameTextBlock == null || _previewMetaTextBlock == null)
            {
                return;
            }

            var baseName = CreatePreviewBaseName();
            var extension = GetPreviewExtension(GetSelectedString(_formatCombo, "PNG"));
            _previewFileNameTextBlock.Text = baseName + "." + extension;
            _previewMetaTextBlock.Text = "未勾选序号时会自动补序号，避免文件覆盖";
        }

        private string CreatePreviewBaseName()
        {
            var parts = new List<string>();
            var selectedTokens = _namingTokens.Where(item => item.IsChecked).ToArray();
            var hasExplicitSequence = selectedTokens.Any(item => string.Equals(item.Key, "sequence", StringComparison.OrdinalIgnoreCase));
            foreach (var token in selectedTokens)
            {
                var value = ResolvePreviewNamingPart(token.Key);
                if (!string.IsNullOrWhiteSpace(value))
                {
                    parts.Add(value.Trim());
                }
            }

            if (!hasExplicitSequence)
            {
                parts.Add("001");
            }

            return SanitizeFileName(string.Join(GetJoinerValue(), parts));
        }

        private string ResolvePreviewNamingPart(string key)
        {
            switch ((key ?? string.Empty).Trim().ToLowerInvariant())
            {
                case "customer":
                    return _customerTextBox.Text;
                case "craft":
                    return GetEditableComboText(_craftCombo);
                case "spec":
                    return "对象尺寸";
                case "quantity":
                    return (_qtyTextBox.Text + GetSelectedString(_qtyUnitCombo, string.Empty)).Trim();
                case "date":
                    return DateTime.Now.ToString("yyyyMMdd", CultureInfo.InvariantCulture);
                case "sequence":
                    return "001";
                default:
                    return string.Empty;
            }
        }

        private static string SanitizeFileName(string value)
        {
            var result = new string((value ?? string.Empty)
                .Select(ch => Path.GetInvalidFileNameChars().Contains(ch) ? '_' : ch)
                .ToArray())
                .Trim();
            return string.IsNullOrWhiteSpace(result) ? "001" : result;
        }

        private static string GetPreviewExtension(string format)
        {
            switch ((format ?? string.Empty).Trim().ToUpperInvariant())
            {
                case "JPG":
                case "JPEG":
                    return "jpg";
                case "TIF":
                case "TIFF":
                    return "tif";
                case "PSD":
                    return "psd";
                case "PDF":
                    return "pdf";
                case "SVG":
                    return "svg";
                case "PNG":
                default:
                    return "png";
            }
        }

        private void AddDpi(JObject payload)
        {
            var dpi = GetEditableComboText(_dpiCombo);
            if (string.Equals(dpi, "自动", System.StringComparison.OrdinalIgnoreCase)
                || string.Equals(dpi, "Auto", System.StringComparison.OrdinalIgnoreCase))
            {
                return;
            }

            if (!string.IsNullOrWhiteSpace(dpi))
            {
                payload["dpi"] = dpi.Trim();
            }
        }

        private static void AddOptionalInt(JObject payload, string key, string rawValue)
        {
            if (int.TryParse(rawValue, NumberStyles.Integer, CultureInfo.InvariantCulture, out var value) && value > 0)
            {
                payload[key] = value;
            }
        }

        private static string GetSelectedString(ComboBox comboBox, string fallback)
        {
            return comboBox.SelectedItem as string ?? fallback;
        }

        private static string GetEditableComboText(ComboBox comboBox)
        {
            if (comboBox.IsEditable)
            {
                return comboBox.Text ?? string.Empty;
            }

            return comboBox.SelectedItem as string ?? string.Empty;
        }

        private static void SyncEditableComboText(ComboBox comboBox)
        {
            if (comboBox.IsEditable && comboBox.SelectedItem is string value)
            {
                comboBox.Text = value;
            }
        }

        private static void ApplyEditableComboText(ComboBox comboBox, IReadOnlyDictionary<string, string> settings, string key)
        {
            if (settings.TryGetValue(key, out var value))
            {
                comboBox.Text = value;
            }
        }

        private static string GetDefaultOutputFolder()
        {
            return System.Environment.GetFolderPath(System.Environment.SpecialFolder.DesktopDirectory);
        }

    }
}
