using System.Collections.Generic;
using System.Windows.Controls;
using Newtonsoft.Json.Linq;
using Moyu.Cdr.Shared;

namespace Moyu.Cdr.Host.NativePanels.Panels
{
    internal sealed class CenterPanel : NativeToolPanelBase, INativeToolSettingsPanel, INativeToolResettablePanel, INativeToolCommandPanel
        , INativeToolRuntimeStatePanel
    {
        private readonly ComboBox _modeCombo;
        private bool _runtimeCanExecute;

        public CenterPanel()
        {
            var root = CreateRoot("将选中对象居中到当前页面，支持整体居中和多对象独立居中。");
            _modeCombo = CreateCombo("多对象整体居中", "多对象独立居中", "单对象页面居中");
            _modeCombo.SelectionChanged += (sender, args) => RequestRuntimeRefresh();
            root.Children.Add(CreateField("居中模式", _modeCombo));
            root.Children.Add(CreateNotice("执行时只读取选区快照，不长期持有 Shape 或 Document。"));
            root.Children.Add(CreateActions("执行居中"));
            Content = root;
        }

        public string Action => Actions.CenterObjects;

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
            ApplyComboIndex(_modeCombo, settings, "modeIndex");
        }

        public Dictionary<string, string> CaptureSettings()
        {
            return new Dictionary<string, string>
            {
                ["modeIndex"] = _modeCombo.SelectedIndex.ToString()
            };
        }

        public void ResetSettings()
        {
            _modeCombo.SelectedIndex = 0;
            RequestRuntimeRefresh();
        }

        public JObject CreatePayload()
        {
            var mode = "group";
            if (_modeCombo.SelectedIndex == 1)
            {
                mode = "individual";
            }
            else if (_modeCombo.SelectedIndex == 2)
            {
                mode = "page";
            }

            return new JObject
            {
                ["mode"] = mode
            };
        }

        private void RequestRuntimeRefresh()
        {
            RuntimeStateRefreshRequested?.Invoke(this, System.EventArgs.Empty);
        }
    }
}
