using System.Collections.Generic;
using System.Windows.Controls;
using Newtonsoft.Json.Linq;
using Moyu.Cdr.Shared;

namespace Moyu.Cdr.Host.NativePanels.Panels
{
    internal sealed class CleanupPanel : NativeToolPanelBase, INativeToolSettingsPanel, INativeToolResettablePanel, INativeToolCommandPanel, INativeToolRuntimeStatePanel
    {
        private readonly CheckBox _confirmCheckBox;
        private bool _runtimeCanExecute;

        public CleanupPanel()
        {
            var root = CreateRoot("清理页面辅助线、隐藏空图层、空文本框等冗余内容。此功能必须二次确认。");
            _confirmCheckBox = CreateCheckBox("我确认要执行冗余清理");
            _confirmCheckBox.Checked += (sender, args) => RefreshActionState();
            _confirmCheckBox.Unchecked += (sender, args) => RefreshActionState();
            _confirmCheckBox.Checked += (sender, args) => RequestRuntimeRefresh();
            _confirmCheckBox.Unchecked += (sender, args) => RequestRuntimeRefresh();
            root.Children.Add(_confirmCheckBox);
            root.Children.Add(CreateNotice("为避免误删，未勾选确认前，执行按钮保持禁用。"));
            root.Children.Add(CreateActions("开始清理", true));
            RefreshActionState();
            Content = root;
        }

        public string Action => Actions.CleanupRedundant;

        public event System.EventHandler? RuntimeStateRefreshRequested;

        public string RuntimeStateAction => Actions.DetectToolRuntime;

        protected override bool CanExecutePrimary => _confirmCheckBox.IsChecked == true && _runtimeCanExecute;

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
            _confirmCheckBox.IsChecked = false;
            RefreshActionState();
        }

        public Dictionary<string, string> CaptureSettings()
        {
            return new Dictionary<string, string>();
        }

        public void ResetSettings()
        {
            _confirmCheckBox.IsChecked = false;
            RefreshActionState();
            RequestRuntimeRefresh();
        }

        public JObject CreatePayload()
        {
            return new JObject
            {
                ["confirmed"] = _confirmCheckBox.IsChecked == true
            };
        }

        private void RequestRuntimeRefresh()
        {
            RuntimeStateRefreshRequested?.Invoke(this, System.EventArgs.Empty);
        }
    }
}
