using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;

namespace Moyu.Cdr.Host.NativePanels.Components
{
    internal enum MoyuStatusKind
    {
        Neutral,
        Busy,
        Success,
        Error
    }

    internal sealed class MoyuStatusPresenter
    {
        public MoyuStatusPresenter(string statusText)
        {
            View = CreateView(statusText);
            SetStatus(statusText, MoyuStatusKind.Neutral);
        }

        public Border View { get; }
        public Border? Dot { get; private set; }
        public TextBlock? TextBlock { get; private set; }
        public Border? ProgressTrack { get; private set; }
        public Border? ProgressFill { get; private set; }
        private Grid? StatusLineGrid { get; set; }
        private StackPanel? StatusLine { get; set; }
        private FrameworkElement? _inlineAction;
        public bool TextUsesSplitBrush { get; private set; }
        public MoyuStatusKind Kind { get; private set; } = MoyuStatusKind.Neutral;

        public void SetStatus(string message, MoyuStatusKind kind)
        {
            if (TextBlock != null)
            {
                TextUsesSplitBrush = SetStatusText(TextBlock, NormalizeStatusText(message), kind);
            }

            ApplyKind(kind);
        }

        public void UpdateProgressFill(int percent)
        {
            if (ProgressTrack == null || ProgressFill == null)
            {
                return;
            }

            var width = Math.Max(0, ProgressTrack.ActualWidth);
            ProgressFill.Width = width * Math.Max(0, Math.Min(100, percent)) / 100.0;
        }

        public void SetLeadingContent(UIElement content)
        {
            if (StatusLineGrid == null || StatusLine == null)
            {
                return;
            }

            StatusLineGrid.Children.Clear();
            StatusLineGrid.ColumnDefinitions.Clear();
            StatusLineGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            StatusLineGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            StatusLineGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            Grid.SetColumn(content, 0);
            StatusLineGrid.Children.Add(content);

            StatusLine.HorizontalAlignment = HorizontalAlignment.Right;
            Grid.SetColumn(StatusLine, 2);
            StatusLineGrid.Children.Add(StatusLine);
        }

        // 状态文字后面挂一个轻量动作按钮（例如“去登录”），不占用左侧 footer 抽屉位置。
        public void SetInlineAction(FrameworkElement? action)
        {
            if (StatusLine == null)
            {
                return;
            }

            if (_inlineAction != null)
            {
                StatusLine.Children.Remove(_inlineAction);
                _inlineAction = null;
            }

            if (action == null)
            {
                return;
            }

            action.Margin = new Thickness(8, 0, 0, 0);
            action.VerticalAlignment = VerticalAlignment.Center;
            _inlineAction = action;
            StatusLine.Children.Add(action);
        }

        public static bool SetStatusText(TextBlock textBlock, string text, MoyuStatusKind kind)
        {
            textBlock.Inlines.Clear();

            if (TrySplitStatusText(text, out var prefix, out var suffix))
            {
                var prefixRun = new Run(prefix);
                prefixRun.SetResourceReference(TextElement.ForegroundProperty, GetStatusTextResourceKey(kind));
                textBlock.Inlines.Add(prefixRun);

                var suffixRun = new Run(suffix);
                suffixRun.SetResourceReference(TextElement.ForegroundProperty, "MoyuStatusNeutralText");
                textBlock.Inlines.Add(suffixRun);
                return true;
            }

            textBlock.Text = text;
            return false;
        }

        public static string NormalizeStatusText(string message)
        {
            var text = string.IsNullOrWhiteSpace(message) ? string.Empty : message.Trim();
            while (text.Length > 0 && IsStatusTerminalPunctuation(text[text.Length - 1]))
            {
                text = text.Substring(0, text.Length - 1).TrimEnd();
            }

            return text;
        }

        private Border CreateView(string statusText)
        {
            var border = new Border();
            border.SetResourceReference(FrameworkElement.StyleProperty, "MoyuToolWindowStatusBar");

            var grid = new Grid();
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            ProgressFill = new Border
            {
                Width = 0,
                Height = 1,
                HorizontalAlignment = HorizontalAlignment.Left
            };
            ProgressFill.SetResourceReference(Control.BackgroundProperty, "MoyuAccentPrimary");
            ProgressTrack = new Border
            {
                Height = 1,
                Visibility = Visibility.Collapsed,
                Child = ProgressFill
            };
            ProgressTrack.SetResourceReference(Control.BackgroundProperty, "MoyuBgInset");
            grid.Children.Add(ProgressTrack);

            StatusLineGrid = new Grid();
            StatusLineGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            StatusLine = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Left,
                VerticalAlignment = VerticalAlignment.Center
            };

            Dot = new Border
            {
                Width = 6,
                Height = 6,
                CornerRadius = new CornerRadius(3),
                Margin = new Thickness(0, 0, 6, 0),
                VerticalAlignment = VerticalAlignment.Center,
                SnapsToDevicePixels = true
            };
            Dot.SetResourceReference(Control.BackgroundProperty, "MoyuStatusNeutralText");
            StatusLine.Children.Add(Dot);

            TextBlock = new TextBlock { Text = statusText };
            TextBlock.SetResourceReference(FrameworkElement.StyleProperty, "MoyuToolWindowStatus");
            TextBlock.HorizontalAlignment = HorizontalAlignment.Left;
            TextBlock.TextAlignment = TextAlignment.Left;
            StatusLine.Children.Add(TextBlock);
            StatusLineGrid.Children.Add(StatusLine);
            Grid.SetRow(StatusLineGrid, 1);
            grid.Children.Add(StatusLineGrid);

            border.Child = grid;
            return border;
        }

        private void ApplyKind(MoyuStatusKind kind)
        {
            Kind = kind;
            switch (kind)
            {
                case MoyuStatusKind.Busy:
                    ApplyResources("MoyuStatusBusyBg", "MoyuStatusBusyBorder", "MoyuStatusBusyText");
                    break;
                case MoyuStatusKind.Success:
                    ApplyResources("MoyuStatusSuccessBg", "MoyuStatusSuccessBorder", "MoyuStatusSuccessText");
                    break;
                case MoyuStatusKind.Error:
                    ApplyResources("MoyuStatusErrorBg", "MoyuStatusErrorBorder", "MoyuStatusErrorText");
                    break;
                default:
                    ApplyResources("MoyuStatusNeutralBg", "MoyuStatusNeutralBorder", "MoyuStatusNeutralText");
                    break;
            }
        }

        private void ApplyResources(string backgroundKey, string borderKey, string textKey)
        {
            View.SetResourceReference(Control.BackgroundProperty, backgroundKey);
            View.SetResourceReference(Control.BorderBrushProperty, borderKey);

            if (TextBlock != null && !TextUsesSplitBrush)
            {
                TextBlock.SetResourceReference(TextBlock.ForegroundProperty, textKey);
            }

            if (Dot != null)
            {
                Dot.SetResourceReference(Control.BackgroundProperty, textKey);
            }
        }

        private static bool TrySplitStatusText(string text, out string prefix, out string suffix)
        {
            prefix = string.Empty;
            suffix = string.Empty;

            var markerIndex = text.IndexOf(" · ", StringComparison.Ordinal);
            if (markerIndex <= 0 || markerIndex + 3 >= text.Length)
            {
                return false;
            }

            prefix = text.Substring(0, markerIndex);
            suffix = text.Substring(markerIndex);
            return true;
        }

        private static string GetStatusTextResourceKey(MoyuStatusKind kind)
        {
            switch (kind)
            {
                case MoyuStatusKind.Busy:
                    return "MoyuStatusBusyText";
                case MoyuStatusKind.Success:
                    return "MoyuStatusSuccessText";
                case MoyuStatusKind.Error:
                    return "MoyuStatusErrorText";
                default:
                    return "MoyuStatusNeutralText";
            }
        }

        private static bool IsStatusTerminalPunctuation(char value)
        {
            return value == '。'
                || value == '.'
                || value == '！'
                || value == '!'
                || value == '？'
                || value == '?'
                || value == '；'
                || value == ';'
                || value == '：'
                || value == ':';
        }
    }
}
