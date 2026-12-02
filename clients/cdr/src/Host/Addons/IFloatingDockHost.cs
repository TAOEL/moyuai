namespace Moyu.Cdr.Host.Addons
{
    internal interface IFloatingDockHost
    {
        void SetUiMode(string mode);
        void SetThemeMode(string theme);
        void SetDockPreferences(string displayMode, string orientation);
        void SetSurfaceKind(string kind);
        void NotifyPanelReady();
        void ShowAiAssistant();
        void ShowNativeTool(string key, string title);
        void BeginPanelDrag(double screenX, double screenY);
        void MovePanelDrag(double screenX, double screenY);
        void EndPanelDrag();
    }
}
