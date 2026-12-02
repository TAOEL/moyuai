using System;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Threading;

namespace Moyu.Cdr.Host.NativePanels.Components
{
    internal static class MoyuRoundedCaret
    {
        public static readonly DependencyProperty IsEnabledProperty =
            DependencyProperty.RegisterAttached(
                "IsEnabled",
                typeof(bool),
                typeof(MoyuRoundedCaret),
                new PropertyMetadata(false, OnIsEnabledChanged));

        public static readonly DependencyProperty WidthProperty =
            DependencyProperty.RegisterAttached(
                "Width",
                typeof(double),
                typeof(MoyuRoundedCaret),
                new PropertyMetadata(2.0));

        private static readonly ConditionalWeakTable<TextBox, CaretState> States = new ConditionalWeakTable<TextBox, CaretState>();

        public static bool GetIsEnabled(DependencyObject element)
        {
            return (bool)element.GetValue(IsEnabledProperty);
        }

        public static void SetIsEnabled(DependencyObject element, bool value)
        {
            element.SetValue(IsEnabledProperty, value);
        }

        public static double GetWidth(DependencyObject element)
        {
            return (double)element.GetValue(WidthProperty);
        }

        public static void SetWidth(DependencyObject element, double value)
        {
            element.SetValue(WidthProperty, value);
        }

        private static void OnIsEnabledChanged(DependencyObject dependencyObject, DependencyPropertyChangedEventArgs args)
        {
            if (!(dependencyObject is TextBox textBox))
            {
                return;
            }

            if ((bool)args.NewValue)
            {
                States.GetValue(textBox, box => new CaretState(box)).Attach();
                return;
            }

            if (States.TryGetValue(textBox, out var state))
            {
                state.Detach();
                States.Remove(textBox);
            }
        }

        private sealed class CaretState
        {
            private readonly TextBox _textBox;
            private readonly DispatcherTimer _blinkTimer;
            private RoundedCaretAdorner? _adorner;
            private bool _isVisible = true;
            private bool _updateQueued;

            internal CaretState(TextBox textBox)
            {
                _textBox = textBox;
                _blinkTimer = new DispatcherTimer(DispatcherPriority.Background, textBox.Dispatcher)
                {
                    Interval = TimeSpan.FromMilliseconds(530)
                };
                _blinkTimer.Tick += (sender, args) =>
                {
                    _isVisible = !_isVisible;
                    QueueUpdate();
                };
            }

            internal void Attach()
            {
                _textBox.Loaded += OnLoaded;
                _textBox.Unloaded += OnUnloaded;
                _textBox.GotKeyboardFocus += OnFocusChanged;
                _textBox.LostKeyboardFocus += OnFocusChanged;
                _textBox.SelectionChanged += OnCaretChanged;
                _textBox.TextChanged += OnCaretChanged;
                _textBox.SizeChanged += OnCaretChanged;
                _textBox.Dispatcher.BeginInvoke(new Action(() =>
                {
                    QueueUpdate();
                }), DispatcherPriority.Loaded);
            }

            internal void Detach()
            {
                _blinkTimer.Stop();
                RemoveAdorner();
                RestoreNativeCaret();
                _textBox.Loaded -= OnLoaded;
                _textBox.Unloaded -= OnUnloaded;
                _textBox.GotKeyboardFocus -= OnFocusChanged;
                _textBox.LostKeyboardFocus -= OnFocusChanged;
                _textBox.SelectionChanged -= OnCaretChanged;
                _textBox.TextChanged -= OnCaretChanged;
                _textBox.SizeChanged -= OnCaretChanged;
            }

            private void OnLoaded(object sender, RoutedEventArgs args)
            {
                QueueUpdate();
            }

            private void OnUnloaded(object sender, RoutedEventArgs args)
            {
                _blinkTimer.Stop();
                RemoveAdorner();
            }

            private void OnFocusChanged(object sender, RoutedEventArgs args)
            {
                _isVisible = true;
                QueueUpdate();
            }

            private void OnCaretChanged(object sender, RoutedEventArgs args)
            {
                _isVisible = true;
                QueueUpdate();
            }

            private void QueueUpdate()
            {
                if (_updateQueued)
                {
                    return;
                }

                _updateQueued = true;
                _textBox.Dispatcher.BeginInvoke(new Action(() =>
                {
                    _updateQueued = false;
                    Update();
                }), DispatcherPriority.Background);
            }

            private void Update()
            {
                if (!_textBox.IsLoaded || !_textBox.IsKeyboardFocused || _textBox.SelectionLength > 0)
                {
                    _blinkTimer.Stop();
                    RemoveAdorner();
                    return;
                }

                EnsureAdorner();
                _adorner?.SetCaret(CreateCaretRect(), ResolveCaretBrush(), GetWidth(_textBox), _isVisible);
                if (!_blinkTimer.IsEnabled)
                {
                    _blinkTimer.Start();
                }
            }

            private Rect CreateCaretRect()
            {
                var caretIndex = Math.Max(0, Math.Min(_textBox.CaretIndex, _textBox.Text?.Length ?? 0));
                var rect = Rect.Empty;
                try
                {
                    rect = _textBox.GetRectFromCharacterIndex(caretIndex, true);
                    if (rect.IsEmpty && caretIndex > 0)
                    {
                        var previous = _textBox.GetRectFromCharacterIndex(caretIndex - 1, false);
                        if (!previous.IsEmpty)
                        {
                            rect = new Rect(previous.Right, previous.Top, 0, previous.Height);
                        }
                    }
                }
                catch (ArgumentOutOfRangeException)
                {
                    rect = Rect.Empty;
                }

                if (!rect.IsEmpty && rect.Height > 0)
                {
                    return rect;
                }

                var height = Math.Max(12, _textBox.FontSize + 2);
                return new Rect(0, Math.Max(0, (_textBox.ActualHeight - height) / 2), 0, height);
            }

            private Brush ResolveCaretBrush()
            {
                return _textBox.TryFindResource("MoyuInputCaret") as Brush
                       ?? _textBox.Foreground
                       ?? Brushes.Black;
            }

            private void EnsureAdorner()
            {
                if (_adorner != null)
                {
                    return;
                }

                var layer = AdornerLayer.GetAdornerLayer(_textBox);
                if (layer == null)
                {
                    RestoreNativeCaret();
                    return;
                }

                _adorner = new RoundedCaretAdorner(_textBox);
                layer.Add(_adorner);
                _textBox.CaretBrush = Brushes.Transparent;
            }

            private void RemoveAdorner()
            {
                if (_adorner == null)
                {
                    return;
                }

                var layer = AdornerLayer.GetAdornerLayer(_textBox);
                layer?.Remove(_adorner);
                _adorner = null;
                RestoreNativeCaret();
            }

            private void RestoreNativeCaret()
            {
                _textBox.SetResourceReference(TextBox.CaretBrushProperty, "MoyuInputCaret");
            }
        }

        private sealed class RoundedCaretAdorner : Adorner
        {
            private Rect _caretRect = Rect.Empty;
            private Brush _brush = Brushes.Black;
            private double _width = 2;
            private bool _isVisible;

            internal RoundedCaretAdorner(UIElement adornedElement)
                : base(adornedElement)
            {
                IsHitTestVisible = false;
                SnapsToDevicePixels = true;
            }

            internal void SetCaret(Rect caretRect, Brush brush, double width, bool isVisible)
            {
                _caretRect = caretRect;
                _brush = brush;
                _width = Math.Max(1, width);
                _isVisible = isVisible;
                InvalidateVisual();
            }

            protected override void OnRender(DrawingContext drawingContext)
            {
                if (!_isVisible || _caretRect.IsEmpty || _caretRect.Height <= 0)
                {
                    return;
                }

                var boundsWidth = Math.Max(0, AdornedElement.RenderSize.Width);
                var boundsHeight = Math.Max(0, AdornedElement.RenderSize.Height);
                if (boundsWidth <= 0 || boundsHeight <= 0)
                {
                    return;
                }

                var width = Math.Min(_width, boundsWidth);
                var height = Math.Min(Math.Max(2, _caretRect.Height), boundsHeight);
                var maxX = Math.Max(0, boundsWidth - width);
                var maxY = Math.Max(0, boundsHeight - height);
                var x = Math.Max(0, Math.Min(_caretRect.X, maxX));
                var y = Math.Max(0, Math.Min(_caretRect.Y, maxY));
                var radius = _width / 2;

                drawingContext.PushClip(new RectangleGeometry(new Rect(0, 0, boundsWidth, boundsHeight)));
                drawingContext.DrawRoundedRectangle(
                    _brush,
                    null,
                    new Rect(x, y, width, height),
                    radius,
                    radius);
                drawingContext.Pop();
            }
        }
    }
}
