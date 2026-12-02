using System.Collections.Generic;
using System.Globalization;
using System.Windows.Controls;
using Newtonsoft.Json.Linq;
using Moyu.Cdr.Shared;

namespace Moyu.Cdr.Host.NativePanels.Panels
{
    internal sealed class NormalizePanel : NativeToolPanelBase, INativeToolSettingsPanel, INativeToolResettablePanel, INativeToolCommandPanel, INativeToolRuntimeStatePanel
    {
        private readonly TextBox _widthTextBox;
        private readonly TextBox _heightTextBox;
        private readonly TextBox _strokeWidthTextBox;
        private readonly CheckBox _lockRatioCheckBox;
        private bool _runtimeCanExecute;

        public NormalizePanel()
        {
            var root = CreateRoot("统一选中对象的宽高、比例和描边宽度，批量应用到当前选区快照。");
            _widthTextBox = CreateTextBox("100");
            _heightTextBox = CreateTextBox("100");
            _strokeWidthTextBox = CreateTextBox("0.2");
            _lockRatioCheckBox = CreateCheckBox("等比例锁定", true);
            _widthTextBox.TextChanged += (sender, args) => RequestRuntimeRefresh();
            _heightTextBox.TextChanged += (sender, args) => RequestRuntimeRefresh();
            _strokeWidthTextBox.TextChanged += (sender, args) => RequestRuntimeRefresh();
            _lockRatioCheckBox.Checked += (sender, args) => RequestRuntimeRefresh();
            _lockRatioCheckBox.Unchecked += (sender, args) => RequestRuntimeRefresh();
            root.Children.Add(CreateField("宽度", _widthTextBox));
            root.Children.Add(CreateField("高度", _heightTextBox));
            root.Children.Add(CreateField("描边宽度", _strokeWidthTextBox));
            root.Children.Add(_lockRatioCheckBox);
            root.Children.Add(CreateActions("应用规整"));
            Content = root;
        }

        public string Action => Actions.NormalizeSize;

        public event System.EventHandler? RuntimeStateRefreshRequested;

        public string RuntimeStateAction => Actions.DetectToolRuntime;

        protected override bool CanExecutePrimary => _runtimeCanExecute;

        public JObject CreateRuntimeStatePayload()
        {
            var payload = CreatePayload();
            payload["targetAction"] = Action;
            return payload;
        }

        public void SetRuntimeStateRefreshing(bool isRefreshing)
        {
            if (isRefreshing)
            {
                _runtimeCanExecute = false;
                RefreshActionState();
            }
        }

        public void ApplyRuntimeState(RuntimeStateResult state, JObject payload)
        {
            _runtimeCanExecute = state.CanExecute;
            RefreshActionState();
        }

        public void ApplySettings(IReadOnlyDictionary<string, string> settings)
        {
            ApplyTextBox(_widthTextBox, settings, "width");
            ApplyTextBox(_heightTextBox, settings, "height");
            ApplyTextBox(_strokeWidthTextBox, settings, "strokeWidth");
            ApplyCheckBox(_lockRatioCheckBox, settings, "lockRatio");
        }

        public Dictionary<string, string> CaptureSettings()
        {
            return new Dictionary<string, string>
            {
                ["width"] = _widthTextBox.Text,
                ["height"] = _heightTextBox.Text,
                ["strokeWidth"] = _strokeWidthTextBox.Text,
                ["lockRatio"] = (_lockRatioCheckBox.IsChecked == true).ToString()
            };
        }

        public void ResetSettings()
        {
            _widthTextBox.Text = "100";
            _heightTextBox.Text = "100";
            _strokeWidthTextBox.Text = "0.2";
            _lockRatioCheckBox.IsChecked = true;
            RequestRuntimeRefresh();
        }

        public JObject CreatePayload()
        {
            var payload = new JObject
            {
                ["lockRatio"] = _lockRatioCheckBox.IsChecked == true
            };
            AddDouble(payload, "width", _widthTextBox.Text);
            AddDouble(payload, "height", _heightTextBox.Text);
            AddDouble(payload, "outlineWidth", _strokeWidthTextBox.Text);
            return payload;
        }

        private static void AddDouble(JObject payload, string key, string rawValue)
        {
            if (double.TryParse(rawValue, NumberStyles.Float, CultureInfo.InvariantCulture, out var invariantValue)
                || double.TryParse(rawValue, NumberStyles.Float, CultureInfo.CurrentCulture, out invariantValue))
            {
                payload[key] = invariantValue;
            }
        }

        private void RequestRuntimeRefresh()
        {
            RuntimeStateRefreshRequested?.Invoke(this, System.EventArgs.Empty);
        }
    }
}
