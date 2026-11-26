using System;

namespace Moyu.Cdr.Host.Docking
{
    public interface ICorelDockerAdapter : IDisposable
    {
        bool IsVisible { get; }
        void CreateContainer(object? corelApplication);
        void AttachPanel(MoyuDockPanel panel);
        void Show();
        void Hide();
        void Release();
    }
}
