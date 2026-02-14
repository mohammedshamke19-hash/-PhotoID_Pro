using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;

namespace UI_WPF.Controls
{
    public class CropAdorner : Adorner
    {
        // Visual children
        private readonly VisualCollection _visuals;
        private readonly Canvas _canvas;
        private readonly Rectangle _cropRect;
        private readonly Thumb _topLeft, _topRight, _bottomLeft, _bottomRight;
        private readonly Thumb _moveThumb;

        // Crop state
        private Rect _currentRect;
        public Rect CurrentRect
        {
            get => _currentRect;
            private set
            {
                _currentRect = value;
                UpdateVisuals();
            }
        }

        public event EventHandler<Rect>? CropChanged;

        public CropAdorner(UIElement adornedElement) : base(adornedElement)
        {
            _visuals = new VisualCollection(this);
            _canvas = new Canvas();
            _visuals.Add(_canvas);

            // Semi-transparent overlay outside logic is tricky in simple Adorner, 
            // so we'll just draw the crop rect clearly.
            
            // Main Crop Rectangle
            _cropRect = new Rectangle
            {
                Stroke = Brushes.White,
                StrokeThickness = 1.0,
                StrokeDashArray = new DoubleCollection { 4, 2 },
                Fill = Brushes.Transparent,
                IsHitTestVisible = false
            };
            
            // Move Thumb (invisible, fills the rect)
            _moveThumb = new Thumb
            {
                Opacity = 0,
                Cursor = Cursors.SizeAll,
                Background = Brushes.Transparent
            };
            _moveThumb.DragDelta += MoveThumb_DragDelta;

            // Handles
            _topLeft = BuildHandle(Cursors.SizeNWSE);
            _topRight = BuildHandle(Cursors.SizeNESW);
            _bottomLeft = BuildHandle(Cursors.SizeNESW);
            _bottomRight = BuildHandle(Cursors.SizeNWSE);

            _topLeft.DragDelta += (s, e) => Resize(e.HorizontalChange, e.VerticalChange, true, true);
            _topRight.DragDelta += (s, e) => Resize(e.HorizontalChange, e.VerticalChange, false, true);
            _bottomLeft.DragDelta += (s, e) => Resize(e.HorizontalChange, e.VerticalChange, true, false);
            _bottomRight.DragDelta += (s, e) => Resize(e.HorizontalChange, e.VerticalChange, false, false);

            _canvas.Children.Add(_moveThumb);
            _canvas.Children.Add(_cropRect);
            _canvas.Children.Add(_topLeft);
            _canvas.Children.Add(_topRight);
            _canvas.Children.Add(_bottomLeft);
            _canvas.Children.Add(_bottomRight);

            // Initialize Rect (e.g., 80% of element)
            Loaded += CropAdorner_Loaded;
        }

        private void CropAdorner_Loaded(object sender, RoutedEventArgs e)
        {
            if (AdornedElement is FrameworkElement fe)
            {
                double width = fe.ActualWidth;
                double height = fe.ActualHeight;
                double w = width * 0.8;
                double h = height * 0.8;
                CurrentRect = new Rect((width - w) / 2, (height - h) / 2, w, h);
                CropChanged?.Invoke(this, CurrentRect);
            }
        }

        private Thumb BuildHandle(Cursor cursor)
        {
            var thumb = new Thumb
            {
                Cursor = cursor,
                Width = 14,
                Height = 14,
                Background = Brushes.White,
                BorderBrush = Brushes.Black,
                BorderThickness = new Thickness(1)
            };
            return thumb;
        }

        private void MoveThumb_DragDelta(object sender, DragDeltaEventArgs e)
        {
            if (AdornedElement is FrameworkElement fe)
            {
                double x = _currentRect.X + e.HorizontalChange;
                double y = _currentRect.Y + e.VerticalChange;

                // Clamp
                if (x < 0) x = 0;
                if (y < 0) y = 0;
                if (x + _currentRect.Width > fe.ActualWidth) x = fe.ActualWidth - _currentRect.Width;
                if (y + _currentRect.Height > fe.ActualHeight) y = fe.ActualHeight - _currentRect.Height;

                CurrentRect = new Rect(x, y, _currentRect.Width, _currentRect.Height);
                CropChanged?.Invoke(this, CurrentRect);
            }
        }

        private void Resize(double dx, double dy, bool left, bool top)
        {
            double x = _currentRect.X;
            double y = _currentRect.Y;
            double w = _currentRect.Width;
            double h = _currentRect.Height;

            if (left)
            {
                double maxX = x + w - 10; 
                x += dx;
                w -= dx;
                if (w < 10) { x = maxX; w = 10; }
                if (x < 0) { w += x; x = 0; }
            }
            else
            {
                w += dx;
                if (w < 10) w = 10;
                if (AdornedElement is FrameworkElement fe && x + w > fe.ActualWidth) w = fe.ActualWidth - x;
            }

            if (top)
            {
                double maxY = y + h - 10;
                y += dy;
                h -= dy;
                if (h < 10) { y = maxY; h = 10; }
                if (y < 0) { h += y; y = 0; }
            }
            else
            {
                h += dy;
                if (h < 10) h = 10;
                if (AdornedElement is FrameworkElement fe && y + h > fe.ActualHeight) h = fe.ActualHeight - y;
            }

            CurrentRect = new Rect(x, y, w, h);
            CropChanged?.Invoke(this, CurrentRect);
        }

        private void UpdateVisuals()
        {
            // Position Move Thumb
            Canvas.SetLeft(_moveThumb, _currentRect.X);
            Canvas.SetTop(_moveThumb, _currentRect.Y);
            _moveThumb.Width = _currentRect.Width;
            _moveThumb.Height = _currentRect.Height;

            // Position Rect
            Canvas.SetLeft(_cropRect, _currentRect.X);
            Canvas.SetTop(_cropRect, _currentRect.Y);
            _cropRect.Width = _currentRect.Width;
            _cropRect.Height = _currentRect.Height;

            // Position Handles
            double hw = _topLeft.Width / 2;
            double hh = _topLeft.Height / 2;

            Canvas.SetLeft(_topLeft, _currentRect.Left - hw);
            Canvas.SetTop(_topLeft, _currentRect.Top - hh);

            Canvas.SetLeft(_topRight, _currentRect.Right - hw);
            Canvas.SetTop(_topRight, _currentRect.Top - hh);

            Canvas.SetLeft(_bottomLeft, _currentRect.Left - hw);
            Canvas.SetTop(_bottomLeft, _currentRect.Bottom - hh);

            Canvas.SetLeft(_bottomRight, _currentRect.Right - hw);
            Canvas.SetTop(_bottomRight, _currentRect.Bottom - hh);
        }

        protected override Size MeasureOverride(Size constraint)
        {
            _canvas.Measure(constraint);
            return _canvas.DesiredSize;
        }

        protected override Size ArrangeOverride(Size finalSize)
        {
            _canvas.Arrange(new Rect(finalSize));
            return finalSize;
        }

        protected override int VisualChildrenCount => _visuals.Count;
        protected override Visual GetVisualChild(int index) => _visuals[index];
    }
}
