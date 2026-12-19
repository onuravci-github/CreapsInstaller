using System;
using System.Globalization;
using System.Windows;
using System.Windows.Data;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace Creaps.Setup.Ui
{
    public sealed class NullToCollapsed : IValueConverter
    {
        public object Convert(object v, Type t, object p, CultureInfo c) => v == null || (v is string s && s.Length == 0) ? Visibility.Collapsed : Visibility.Visible;
        public object ConvertBack(object v, Type t, object p, CultureInfo c) => throw new NotSupportedException();
    }

    /// <summary>Visible when the model's Screen equals the parameter ("Welcome", "Progress|Done", ...).</summary>
    public sealed class ScreenToVisibility : IValueConverter
    {
        public object Convert(object v, Type t, object p, CultureInfo c)
        {
            foreach (var s in ((string)p).Split('|')) if (v?.ToString() == s) return Visibility.Visible;
            return Visibility.Collapsed;
        }
        public object ConvertBack(object v, Type t, object p, CultureInfo c) => throw new NotSupportedException();
    }

    /// <summary>ui:Anim.Enter="True": fades and lifts the element in whenever it becomes visible.</summary>
    public static class Anim
    {
        public static bool Disabled;

        public static readonly DependencyProperty EnterProperty = DependencyProperty.RegisterAttached("Enter", typeof(bool), typeof(Anim),
            new PropertyMetadata(false, (d, e) =>
            {
                var fe = (FrameworkElement)d;
                if ((bool)e.NewValue) fe.IsVisibleChanged += OnVisible; else fe.IsVisibleChanged -= OnVisible;
            }));
        public static void SetEnter(DependencyObject d, bool v) => d.SetValue(EnterProperty, v);
        public static bool GetEnter(DependencyObject d) => (bool)d.GetValue(EnterProperty);

        public static readonly DependencyProperty DelayProperty = DependencyProperty.RegisterAttached("Delay", typeof(double), typeof(Anim), new PropertyMetadata(0.0));
        public static void SetDelay(DependencyObject d, double v) => d.SetValue(DelayProperty, v);
        public static double GetDelay(DependencyObject d) => (double)d.GetValue(DelayProperty);

        static void OnVisible(object sender, DependencyPropertyChangedEventArgs e)
        {
            if (!(bool)e.NewValue || Disabled) return;
            var fe = (FrameworkElement)sender;
            var delay = TimeSpan.FromMilliseconds(GetDelay(fe));
            var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
            var tt = fe.RenderTransform as TranslateTransform;
            if (tt == null || tt.IsFrozen) { tt = new TranslateTransform(); fe.RenderTransform = tt; }
            fe.Opacity = 0;
            fe.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(260)) { BeginTime = delay, EasingFunction = ease });
            tt.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(10, 0, TimeSpan.FromMilliseconds(360)) { BeginTime = delay, EasingFunction = ease });
        }
    }
}

namespace Creaps.Setup.Ui
{
    public sealed class Not : IValueConverter
    {
        public static readonly Not I = new Not();
        public object Convert(object v, Type t, object p, CultureInfo c) => !(bool)v;
        public object ConvertBack(object v, Type t, object p, CultureInfo c) => !(bool)v;
    }

    public sealed class BoolToCollapsed : IValueConverter
    {
        public static readonly BoolToCollapsed I = new BoolToCollapsed();
        public object Convert(object v, Type t, object p, CultureInfo c) => (bool)v ? Visibility.Collapsed : Visibility.Visible;
        public object ConvertBack(object v, Type t, object p, CultureInfo c) => throw new NotSupportedException();
    }

    /// <summary>value (0..1) × parameter → a width in DIPs.</summary>
    public sealed class Scale : IValueConverter
    {
        public static readonly Scale I = new Scale();
        public object Convert(object v, Type t, object p, CultureInfo c) =>
            Math.Max(0, Math.Min(1, System.Convert.ToDouble(v))) * double.Parse((string)p, CultureInfo.InvariantCulture);
        public object ConvertBack(object v, Type t, object p, CultureInfo c) => throw new NotSupportedException();
    }
}
