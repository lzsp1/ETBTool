using System;
using System.Windows;
using System.Windows.Media;

namespace ETBTool.Utils
{
    /// <summary>把 Border/面板的子内容裁成真正的圆角，避免子元素在四角露出直角或白条。</summary>
    public static class RoundedClip
    {
        public static readonly DependencyProperty RadiusProperty = DependencyProperty.RegisterAttached(
            "Radius", typeof(double), typeof(RoundedClip), new PropertyMetadata(0d, OnRadiusChanged));

        public static void SetRadius(DependencyObject element, double value) => element.SetValue(RadiusProperty, value);
        public static double GetRadius(DependencyObject element) => (double)element.GetValue(RadiusProperty);

        private static void OnRadiusChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            if (d is not FrameworkElement element) return;
            element.SizeChanged -= OnSizeChanged;
            element.SizeChanged += OnSizeChanged;
            Update(element);
        }

        private static void OnSizeChanged(object sender, SizeChangedEventArgs e)
        {
            if (sender is FrameworkElement element) Update(element);
        }

        private static void Update(FrameworkElement element)
        {
            double radius = GetRadius(element);
            if (radius <= 0 || element.ActualWidth <= 0 || element.ActualHeight <= 0)
            {
                element.Clip = null;
                return;
            }
            element.Clip = new RectangleGeometry(
                new Rect(0, 0, element.ActualWidth, element.ActualHeight), radius, radius);
        }
    }
}
