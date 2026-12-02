using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace Moyu.Cdr.Host.NativePanels
{
    internal sealed class NativePromptDialog : Window
    {
        private const double DialogWidth = 276;
        private const double DialogMinHeight = 132;

        private NativePromptDialog(Window? owner, string title, string message, NativePromptKind kind)
        {
            Owner = owner;
            Title = title;
            Width = DialogWidth;
            MinHeight = DialogMinHeight;
            SizeToContent = SizeToContent.Height;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            WindowStyle = WindowStyle.None;
            ResizeMode = ResizeMode.NoResize;
            ShowInTaskbar = false;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            UseLayoutRounding = true;
            SnapsToDevicePixels = true;
            NativePanelResourceLoader.MergeInto(this);
            Content = CreateContent(message, kind);
        }

        public static void Show(Window? owner, string title, string message, NativePromptKind kind = NativePromptKind.Info)
        {
            var dialog = new NativePromptDialog(owner, title, message, kind);
            dialog.ShowDialog();
        }

        public static void Show(FrameworkElement ownerElement, string title, string message, NativePromptKind kind = NativePromptKind.Info)
        {
            Show(Window.GetWindow(ownerElement), title, message, kind);
        }

        protected override void OnContentRendered(EventArgs e)
        {
            base.OnContentRendered(e);
            ShakeDialog();
        }

        private UIElement CreateContent(string message, NativePromptKind kind)
        {
            var shell = new Border
            {
                BorderThickness = new Thickness(1),
                ClipToBounds = true,
                Padding = new Thickness(24, 24, 24, 20)
            };
            shell.SetResourceReference(Border.CornerRadiusProperty, "MoyuRadiusLg");
            shell.SetResourceReference(BackgroundProperty, "MoyuBgSurface");
            shell.SetResourceReference(BorderBrushProperty, "MoyuBorderDefault");
            shell.Effect = new System.Windows.Media.Effects.DropShadowEffect
            {
                BlurRadius = 24,
                ShadowDepth = 8,
                Opacity = 0.28,
                Color = ReadShadowColor()
            };
            shell.Loaded += (sender, args) => ApplyShellClip(shell);
            shell.SizeChanged += (sender, args) => ApplyShellClip(shell);

            var stack = new StackPanel
            {
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
            shell.Child = stack;

            var icon = NativeIconPark.Create(
                "Attention",
                30,
                kind == NativePromptKind.Warning ? "MoyuStatusErrorText" : "MoyuAccentPrimary",
                new Thickness(0, 0, 0, 12));
            icon.HorizontalAlignment = HorizontalAlignment.Center;
            stack.Children.Add(icon);

            var text = new TextBlock
            {
                Text = message,
                FontSize = 13,
                FontWeight = FontWeights.Normal,
                LineHeight = 20,
                TextWrapping = TextWrapping.Wrap,
                TextAlignment = TextAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 0, 24),
                MaxWidth = 220
            };
            text.SetResourceReference(TextBlock.ForegroundProperty, "MoyuTextPrimary");
            stack.Children.Add(text);

            var buttonRow = new Grid { HorizontalAlignment = HorizontalAlignment.Center };
            buttonRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(96) });
            var confirm = new Button
            {
                Content = "确定",
                Height = 32,
                Width = 96,
                MinHeight = 0,
                Padding = new Thickness(0),
                FontSize = 13,
                FontWeight = FontWeights.Normal,
                IsDefault = true,
                IsCancel = true
            };
            confirm.SetResourceReference(StyleProperty, "MoyuPrimaryButton");
            confirm.Click += (sender, args) => DialogResult = true;
            buttonRow.Children.Add(confirm);
            stack.Children.Add(buttonRow);

            MouseLeftButtonDown += (sender, args) =>
            {
                if (args.ButtonState == MouseButtonState.Pressed)
                {
                    DragMove();
                }
            };

            return shell;
        }

        private static void ApplyShellClip(Border shell)
        {
            var width = shell.ActualWidth > 0 ? shell.ActualWidth : shell.Width;
            var height = shell.ActualHeight > 0 ? shell.ActualHeight : shell.Height;
            if (width <= 0 || height <= 0 || double.IsNaN(width) || double.IsNaN(height))
            {
                return;
            }

            var radius = shell.CornerRadius.TopLeft;
            shell.Clip = new RectangleGeometry(new Rect(0, 0, width, height), radius, radius);
        }

        private Color ReadShadowColor()
        {
            var brush = TryFindResource("MoyuShadowSoft") as SolidColorBrush;
            return brush?.Color ?? Colors.Black;
        }

        private void ShakeDialog()
        {
            var baseLeft = Left;
            if (double.IsNaN(baseLeft))
            {
                return;
            }

            BeginAnimation(LeftProperty, null);
            var frames = new DoubleAnimationUsingKeyFrames
            {
                Duration = TimeSpan.FromMilliseconds(180),
                FillBehavior = FillBehavior.Stop
            };
            frames.KeyFrames.Add(new DiscreteDoubleKeyFrame(baseLeft, KeyTime.FromTimeSpan(TimeSpan.Zero)));
            frames.KeyFrames.Add(new EasingDoubleKeyFrame(baseLeft - 6, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(45))));
            frames.KeyFrames.Add(new EasingDoubleKeyFrame(baseLeft + 6, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(90))));
            frames.KeyFrames.Add(new EasingDoubleKeyFrame(baseLeft - 3, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(135))));
            frames.KeyFrames.Add(new EasingDoubleKeyFrame(baseLeft, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(180))));
            frames.Completed += (sender, args) => Left = baseLeft;
            BeginAnimation(LeftProperty, frames, HandoffBehavior.SnapshotAndReplace);
        }
    }

    internal enum NativePromptKind
    {
        Info,
        Warning
    }
}
