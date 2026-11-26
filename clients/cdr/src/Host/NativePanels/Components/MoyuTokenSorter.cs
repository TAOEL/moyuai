using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using Forms = System.Windows.Forms;

namespace Moyu.Cdr.Host.NativePanels.Components
{
    internal sealed class MoyuTokenSorter
    {
        private readonly IList<TokenState> _tokens;
        private readonly Action _changed;
        private readonly double _fontSize;
        private FrameworkElement? _activeDropTarget;
        private Popup? _dragPopup;
        private Border? _dragGhost;
        private TextBlock? _dragGhostText;
        private Point? _dragStart;
        private string? _draggedKey;

        public MoyuTokenSorter(IList<TokenState> tokens, Action changed, double fontSize = 12)
        {
            _tokens = tokens;
            _changed = changed;
            _fontSize = fontSize;
            View = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Margin = new Thickness(0, 0, 0, 8),
                AllowDrop = true
            };
            View.PreviewDragOver += OnPanelDragOver;
            View.PreviewDrop += OnPanelDrop;
            View.DragLeave += OnPanelDragLeave;
            Rebuild();
        }

        public StackPanel View { get; }

        public IReadOnlyList<TokenState> Tokens => _tokens.ToArray();

        public void Rebuild()
        {
            View.Children.Clear();
            foreach (var token in _tokens)
            {
                View.Children.Add(CreateToken(token));
            }
        }

        public void ApplyOrder(IEnumerable<string> orderedKeys)
        {
            var next = new List<TokenState>();
            foreach (var key in orderedKeys)
            {
                var token = _tokens.FirstOrDefault(item => string.Equals(item.Key, key, StringComparison.OrdinalIgnoreCase));
                if (token != null && !next.Contains(token))
                {
                    next.Add(token);
                }
            }

            foreach (var token in _tokens)
            {
                if (!next.Contains(token))
                {
                    next.Add(token);
                }
            }

            _tokens.Clear();
            foreach (var token in next)
            {
                _tokens.Add(token);
            }

            Rebuild();
        }

        private UIElement CreateToken(TokenState state)
        {
            var content = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Center
            };

            var label = new TextBlock
            {
                Text = state.Label,
                VerticalAlignment = VerticalAlignment.Center
            };
            label.SetResourceReference(TextBlock.ForegroundProperty, "MoyuTextSecondary");
            content.Children.Add(label);

            var token = new CheckBox
            {
                Content = content,
                IsChecked = state.IsChecked,
                MinHeight = 24,
                Margin = new Thickness(8, 0, 4, 0)
            };
            token.SetResourceReference(FrameworkElement.StyleProperty, "MoyuCheckBox");
            token.Click += (sender, args) =>
            {
                state.IsChecked = token.IsChecked == true;
                _changed();
                args.Handled = true;
            };
            token.Checked += (sender, args) =>
            {
                state.IsChecked = true;
                _changed();
            };
            token.Unchecked += (sender, args) =>
            {
                state.IsChecked = false;
                _changed();
            };

            var shellGrid = new Grid
            {
                Width = 72,
                Height = 28,
                Margin = new Thickness(0, 0, 4, 0),
                Tag = state.Key,
                AllowDrop = true,
                ClipToBounds = false
            };

            var background = new Border
            {
                Width = 72,
                Height = 28,
                CornerRadius = new CornerRadius(4)
            };
            background.SetResourceReference(Control.BackgroundProperty, "MoyuBgHover");
            shellGrid.Children.Add(background);

            var outline = new Rectangle
            {
                Width = 72,
                Height = 28,
                RadiusX = 4,
                RadiusY = 4,
                StrokeThickness = 1,
                StrokeDashArray = new DoubleCollection { 3, 2 },
                IsHitTestVisible = false
            };
            outline.SetResourceReference(Shape.StrokeProperty, "MoyuBorderHover");
            shellGrid.Children.Add(outline);

            var insertLine = new Border
            {
                Width = 1,
                Height = 26,
                CornerRadius = new CornerRadius(1),
                Visibility = Visibility.Collapsed,
                IsHitTestVisible = false
            };
            insertLine.SetResourceReference(Control.BackgroundProperty, "MoyuAccentPrimary");
            shellGrid.Children.Add(insertLine);
            state.DropIndicator = insertLine;

            shellGrid.Children.Add(token);
            shellGrid.PreviewMouseLeftButtonDown += (sender, args) =>
            {
                _dragStart = args.GetPosition(shellGrid);
            };
            shellGrid.PreviewMouseMove += (sender, args) =>
            {
                if (args.LeftButton != MouseButtonState.Pressed || !_dragStart.HasValue)
                {
                    return;
                }

                var current = args.GetPosition(shellGrid);
                if (Math.Abs(current.X - _dragStart.Value.X) < SystemParameters.MinimumHorizontalDragDistance
                    && Math.Abs(current.Y - _dragStart.Value.Y) < SystemParameters.MinimumVerticalDragDistance)
                {
                    return;
                }

                _draggedKey = state.Key;
                ShowDragGhost(state.Label);
                DragDrop.DoDragDrop(shellGrid, state.Key, DragDropEffects.Move);
                HideDragGhost();
                _dragStart = null;
            };
            shellGrid.GiveFeedback += (sender, args) =>
            {
                UpdateDragGhost();
                args.UseDefaultCursors = false;
                Mouse.SetCursor(args.Effects == DragDropEffects.None ? Cursors.Arrow : Cursors.Hand);
                args.Handled = true;
            };
            shellGrid.DragOver += (sender, args) =>
            {
                args.Effects = DragDropEffects.Move;
                UpdateDragGhost();
                ShowDropIndicator(state, args.GetPosition(shellGrid).X < shellGrid.ActualWidth / 2);
                args.Handled = true;
            };
            shellGrid.DragLeave += (sender, args) => ClearDropIndicator(state);
            shellGrid.Drop += (sender, args) =>
            {
                var sourceKey = args.Data.GetData(typeof(string)) as string ?? _draggedKey;
                if (!string.IsNullOrWhiteSpace(sourceKey))
                {
                    MoveToken(sourceKey!, state.Key, args.GetPosition(shellGrid).X < shellGrid.ActualWidth / 2);
                }

                _draggedKey = null;
                _dragStart = null;
                HideDragGhost();
                ClearDropIndicator(state);
                args.Handled = true;
            };
            return shellGrid;
        }

        private void OnPanelDragOver(object sender, DragEventArgs args)
        {
            var sourceKey = args.Data.GetData(typeof(string)) as string ?? _draggedKey;
            if (string.IsNullOrWhiteSpace(sourceKey) || !_tokens.Any(token => string.Equals(token.Key, sourceKey, StringComparison.OrdinalIgnoreCase)))
            {
                args.Effects = DragDropEffects.None;
                args.Handled = true;
                return;
            }

            args.Effects = DragDropEffects.Move;
            UpdateDragGhost();
            var insertionIndex = GetInsertionIndex(args.GetPosition(View), sourceKey!);
            ShowPanelDropIndicator(insertionIndex, sourceKey!);
            args.Handled = true;
        }

        private void OnPanelDrop(object sender, DragEventArgs args)
        {
            var sourceKey = args.Data.GetData(typeof(string)) as string ?? _draggedKey;
            if (string.IsNullOrWhiteSpace(sourceKey))
            {
                ClearAllDropIndicators();
                HideDragGhost();
                return;
            }

            var insertionIndex = GetInsertionIndex(args.GetPosition(View), sourceKey!);
            MoveTokenToIndex(sourceKey!, insertionIndex);
            _draggedKey = null;
            _dragStart = null;
            HideDragGhost();
            ClearAllDropIndicators();
            args.Effects = DragDropEffects.Move;
            args.Handled = true;
        }

        private void OnPanelDragLeave(object sender, DragEventArgs args)
        {
            var point = args.GetPosition(View);
            if (point.X < 0 || point.Y < 0 || point.X > View.ActualWidth || point.Y > View.ActualHeight)
            {
                ClearAllDropIndicators();
            }
        }

        private int GetInsertionIndex(Point point, string sourceKey)
        {
            var index = 0;
            foreach (UIElement child in View.Children)
            {
                if (child is FrameworkElement element
                    && element.Tag is string key
                    && !string.Equals(key, sourceKey, StringComparison.OrdinalIgnoreCase))
                {
                    var position = element.TransformToAncestor(View).Transform(new Point(0, 0));
                    if (point.X < position.X + element.ActualWidth / 2)
                    {
                        return index;
                    }

                    index++;
                }
            }

            return index;
        }

        private void ShowPanelDropIndicator(int insertionIndex, string sourceKey)
        {
            ClearTokenInlineDropIndicators();
            var targets = _tokens
                .Where(token => !string.Equals(token.Key, sourceKey, StringComparison.OrdinalIgnoreCase))
                .ToList();
            if (targets.Count == 0)
            {
                _activeDropTarget = null;
                return;
            }

            if (insertionIndex <= 0)
            {
                ShowDropIndicator(targets[0], before: true);
                return;
            }

            if (insertionIndex >= targets.Count)
            {
                ShowDropIndicator(targets[targets.Count - 1], before: false);
                return;
            }

            ShowDropIndicator(targets[insertionIndex], before: true);
        }

        private void ShowDropIndicator(TokenState state, bool before)
        {
            if (_activeDropTarget is Border previous && !ReferenceEquals(previous, state.DropIndicator))
            {
                previous.Visibility = Visibility.Collapsed;
            }

            if (state.DropIndicator == null)
            {
                return;
            }

            state.DropIndicator.HorizontalAlignment = before ? HorizontalAlignment.Left : HorizontalAlignment.Right;
            state.DropIndicator.Margin = before ? new Thickness(-2, 2, 0, 2) : new Thickness(0, 2, -2, 2);
            state.DropIndicator.Visibility = Visibility.Visible;
            _activeDropTarget = state.DropIndicator;
        }

        private void ShowDragGhost(string label)
        {
            if (_dragPopup == null)
            {
                _dragGhostText = new TextBlock
                {
                    FontSize = _fontSize,
                    VerticalAlignment = VerticalAlignment.Center,
                    Margin = new Thickness(18, 0, 10, 0)
                };
                _dragGhostText.SetResourceReference(TextBlock.ForegroundProperty, "MoyuTextPrimary");

                var check = new Border
                {
                    Width = 12,
                    Height = 12,
                    CornerRadius = new CornerRadius(2),
                    Margin = new Thickness(8, 0, 0, 0),
                    VerticalAlignment = VerticalAlignment.Center
                };
                check.SetResourceReference(Control.BackgroundProperty, "MoyuAccentPrimary");

                var ghostContent = new Grid();
                ghostContent.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                ghostContent.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                ghostContent.Children.Add(check);
                Grid.SetColumn(_dragGhostText, 1);
                ghostContent.Children.Add(_dragGhostText);

                _dragGhost = new Border
                {
                    Width = 72,
                    Height = 28,
                    CornerRadius = new CornerRadius(4),
                    BorderThickness = new Thickness(1),
                    Child = ghostContent,
                    Opacity = 0.9,
                    IsHitTestVisible = false
                };
                _dragGhost.SetResourceReference(Control.BackgroundProperty, "MoyuBgHover");
                _dragGhost.SetResourceReference(Control.BorderBrushProperty, "MoyuAccentPrimary");

                _dragPopup = new Popup
                {
                    AllowsTransparency = true,
                    Placement = PlacementMode.Relative,
                    PopupAnimation = PopupAnimation.Fade,
                    StaysOpen = true,
                    Child = _dragGhost,
                    IsHitTestVisible = false
                };
            }

            var placementTarget = GetDragPlacementTarget();
            if (placementTarget == null)
            {
                return;
            }

            _dragPopup.PlacementTarget = placementTarget;
            if (_dragGhostText != null)
            {
                _dragGhostText.Text = label;
            }

            UpdateDragGhost();
            _dragPopup.IsOpen = true;
        }

        private void UpdateDragGhost()
        {
            if (_dragPopup == null || !_dragPopup.IsOpen)
            {
                return;
            }

            var placementTarget = GetDragPlacementTarget();
            if (placementTarget == null)
            {
                return;
            }

            _dragPopup.PlacementTarget = placementTarget;
            var position = Forms.Control.MousePosition;
            var relative = placementTarget.PointFromScreen(new Point(position.X, position.Y));
            _dragPopup.HorizontalOffset = relative.X + 12;
            _dragPopup.VerticalOffset = relative.Y + 12;
        }

        private UIElement? GetDragPlacementTarget()
        {
            return (UIElement?)Window.GetWindow(View) ?? View;
        }

        private void HideDragGhost()
        {
            if (_dragPopup != null)
            {
                _dragPopup.IsOpen = false;
            }
        }

        private void ClearDropIndicator(TokenState state)
        {
            if (state.DropIndicator != null)
            {
                state.DropIndicator.Visibility = Visibility.Collapsed;
            }

            if (ReferenceEquals(_activeDropTarget, state.DropIndicator))
            {
                _activeDropTarget = null;
            }
        }

        private void ClearAllDropIndicators()
        {
            ClearTokenInlineDropIndicators();
            _activeDropTarget = null;
        }

        private void ClearTokenInlineDropIndicators()
        {
            foreach (var token in _tokens)
            {
                if (token.DropIndicator != null)
                {
                    token.DropIndicator.Visibility = Visibility.Collapsed;
                }
            }
        }

        private void MoveToken(string sourceKey, string targetKey, bool beforeTarget)
        {
            if (string.Equals(sourceKey, targetKey, StringComparison.OrdinalIgnoreCase))
            {
                return;
            }

            var sourceIndex = FindIndex(sourceKey);
            var targetIndex = FindIndex(targetKey);
            if (sourceIndex < 0 || targetIndex < 0)
            {
                return;
            }

            var item = _tokens[sourceIndex];
            _tokens.RemoveAt(sourceIndex);
            if (sourceIndex < targetIndex)
            {
                targetIndex--;
            }

            if (!beforeTarget)
            {
                targetIndex++;
            }

            targetIndex = Math.Max(0, Math.Min(_tokens.Count, targetIndex));
            _tokens.Insert(targetIndex, item);
            ClearAllDropIndicators();
            Rebuild();
            _changed();
        }

        private void MoveTokenToIndex(string sourceKey, int insertionIndex)
        {
            var sourceIndex = FindIndex(sourceKey);
            if (sourceIndex < 0)
            {
                return;
            }

            var item = _tokens[sourceIndex];
            _tokens.RemoveAt(sourceIndex);
            var targetIndex = Math.Max(0, Math.Min(_tokens.Count, insertionIndex));
            _tokens.Insert(targetIndex, item);
            ClearAllDropIndicators();
            Rebuild();
            _changed();
        }

        private int FindIndex(string key)
        {
            for (var index = 0; index < _tokens.Count; index++)
            {
                if (string.Equals(_tokens[index].Key, key, StringComparison.OrdinalIgnoreCase))
                {
                    return index;
                }
            }

            return -1;
        }

        internal sealed class TokenState
        {
            public TokenState(string label, string key, bool isChecked)
            {
                Label = label;
                Key = key;
                IsChecked = isChecked;
            }

            public string Label { get; }
            public string Key { get; }
            public bool IsChecked { get; set; }
            internal Border? DropIndicator { get; set; }
        }
    }
}
