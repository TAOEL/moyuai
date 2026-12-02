using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;

namespace Moyu.Cdr.Host.NativePanels
{
    internal sealed class NativeInputDialog : Window
    {
        private const double DialogWidth = 320;
        private readonly TextBox _inputTextBox;

        private NativeInputDialog(Window? owner, string title, string message, string placeholder)
        {
            Owner = owner;
            Title = title;
            Width = DialogWidth;
            SizeToContent = SizeToContent.Height;
            WindowStartupLocation = owner == null ? WindowStartupLocation.CenterScreen : WindowStartupLocation.CenterOwner;
            WindowStyle = WindowStyle.None;
            ResizeMode = ResizeMode.NoResize;
            ShowInTaskbar = false;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            UseLayoutRounding = true;
            SnapsToDevicePixels = true;
            NativePanelResourceLoader.MergeInto(this);

            _inputTextBox = CreateInputTextBox();
            Content = CreateContent(title, message, placeholder);
            Activated += (sender, args) => _inputTextBox.Focus();
            KeyDown += OnDialogKeyDown;
        }

        public static bool TryShow(Window? owner, string title, string message, string placeholder, out string value)
        {
            var dialog = new NativeInputDialog(owner, title, message, placeholder);
            var result = dialog.ShowDialog() == true;
            value = result ? dialog._inputTextBox.Text.Trim() : string.Empty;
            return result;
        }

        private UIElement CreateContent(string title, string message, string placeholder)
        {
            var shell = new Border
            {
                BorderThickness = new Thickness(1),
                ClipToBounds = true,
                Padding = new Thickness(18)
            };
            shell.SetResourceReference(Border.CornerRadiusProperty, "MoyuRadiusLg");
            shell.SetResourceReference(BackgroundProperty, "MoyuBgSurface");
            shell.SetResourceReference(BorderBrushProperty, "MoyuBorderDefault");
            shell.Effect = new System.Windows.Media.Effects.DropShadowEffect
            {
                BlurRadius = 24,
                ShadowDepth = 8,
                Opacity = 0.24,
                Color = ReadShadowColor()
            };
            shell.Loaded += (sender, args) => ApplyShellClip(shell);
            shell.SizeChanged += (sender, args) => ApplyShellClip(shell);

            var stack = new StackPanel();
            shell.Child = stack;

            var header = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Center
            };
            header.Children.Add(NativeIconPark.Create("TablerBookmarkPlus", 16, "MoyuTextPrimary", new Thickness(0, 0, 8, 0)));
            var titleText = new TextBlock
            {
                Text = title,
                FontSize = 14,
                FontWeight = FontWeights.SemiBold,
                VerticalAlignment = VerticalAlignment.Center
            };
            titleText.SetResourceReference(TextBlock.ForegroundProperty, "MoyuTextPrimary");
            header.Children.Add(titleText);
            stack.Children.Add(header);

            var messageText = new TextBlock
            {
                Text = message,
                FontSize = 12,
                LineHeight = 18,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 12, 0, 8)
            };
            messageText.SetResourceReference(TextBlock.ForegroundProperty, "MoyuTextSecondary");
            stack.Children.Add(messageText);

            stack.Children.Add(_inputTextBox);

            var hintText = new TextBlock
            {
                Text = placeholder,
                FontSize = 11,
                Margin = new Thickness(2, 6, 0, 14)
            };
            hintText.SetResourceReference(TextBlock.ForegroundProperty, "MoyuTextTertiary");
            stack.Children.Add(hintText);

            stack.Children.Add(CreateButtonRow());

            MouseLeftButtonDown += (sender, args) =>
            {
                if (args.ButtonState == MouseButtonState.Pressed)
                {
                    DragMove();
                }
            };

            return shell;
        }

        private Grid CreateButtonRow()
        {
            var buttons = new Grid();
            buttons.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            buttons.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            buttons.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var confirm = new Button
            {
                Content = "确定",
                Height = 30,
                Width = 112,
                MinHeight = 0,
                Padding = new Thickness(0),
                IsDefault = true
            };
            confirm.SetResourceReference(StyleProperty, "MoyuPrimaryButton");
            confirm.Click += (sender, args) => DialogResult = true;
            Grid.SetColumn(confirm, 1);
            buttons.Children.Add(confirm);

            var cancel = new Button
            {
                Content = "取消",
                Height = 30,
                Width = 112,
                MinHeight = 0,
                Padding = new Thickness(0),
                Margin = new Thickness(8, 0, 0, 0)
            };
            cancel.Style = CreateDialogNeutralButtonStyle();
            cancel.Click += (sender, args) => DialogResult = false;
            Grid.SetColumn(cancel, 2);
            buttons.Children.Add(cancel);

            return buttons;
        }

        private static Style CreateDialogNeutralButtonStyle()
        {
            var style = new Style(typeof(Button));
            style.Setters.Add(new Setter(Control.BackgroundProperty, new DynamicResourceExtension("MoyuBgHover")));
            style.Setters.Add(new Setter(Control.ForegroundProperty, new DynamicResourceExtension("MoyuTextPrimary")));
            style.Setters.Add(new Setter(Control.BorderThicknessProperty, new Thickness(0)));
            style.Setters.Add(new Setter(Control.FontSizeProperty, new DynamicResourceExtension("MoyuFontBase")));
            style.Setters.Add(new Setter(Control.FontWeightProperty, FontWeights.Normal));
            style.Setters.Add(new Setter(FrameworkElement.CursorProperty, Cursors.Arrow));
            style.Setters.Add(new Setter(Control.TemplateProperty, CreateDialogNeutralButtonTemplate()));

            var pressed = new Trigger { Property = Button.IsPressedProperty, Value = true };
            pressed.Setters.Add(new Setter(Control.BackgroundProperty, new DynamicResourceExtension("MoyuBgInset")));
            style.Triggers.Add(pressed);
            return style;
        }

        private static ControlTemplate CreateDialogNeutralButtonTemplate()
        {
            var template = new ControlTemplate(typeof(Button));
            var root = new FrameworkElementFactory(typeof(Border));
            root.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(Control.BackgroundProperty));
            root.SetValue(Border.CornerRadiusProperty, new CornerRadius(4));
            root.SetValue(Border.SnapsToDevicePixelsProperty, true);

            var presenter = new FrameworkElementFactory(typeof(ContentPresenter));
            presenter.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Center);
            presenter.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
            presenter.SetValue(FrameworkElement.MarginProperty, new TemplateBindingExtension(Control.PaddingProperty));
            root.AppendChild(presenter);
            template.VisualTree = root;
            return template;
        }

        private static TextBox CreateInputTextBox()
        {
            var input = new TextBox
            {
                Height = 30,
                VerticalContentAlignment = VerticalAlignment.Center
            };
            input.SetResourceReference(StyleProperty, "MoyuTextBox");
            input.SetResourceReference(TextBox.CaretBrushProperty, "MoyuInputCaret");
            return input;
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

        private void OnDialogKeyDown(object sender, KeyEventArgs args)
        {
            if (args.Key == Key.Escape)
            {
                DialogResult = false;
                args.Handled = true;
            }
        }
    }
}
