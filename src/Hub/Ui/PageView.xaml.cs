using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Creaps.Hub
{
    public partial class PageView : UserControl
    {
        public event Action BackRequested;
        public event Action<int> ScreenshotClicked;
        double target = -1;

        public PageView()
        {
            InitializeComponent();
            BackButton.Click += (s, e) => BackRequested?.Invoke();
            PlayButton.Click += (s, e) => PlayVideo();
            Video.MediaEnded += (s, e) => StopVideo();
            Strip.MouseLeftButtonUp += (s, e) =>
            {
                if (ItemsControl.ContainerFromElement(Strip, (DependencyObject)e.OriginalSource) is ContentPresenter cp)
                    ScreenshotClicked?.Invoke(Strip.ItemContainerGenerator.IndexFromContainer(cp));
            };
            DataContextChanged += (s, e) => { StopVideo(); Scroller.ScrollToTop(); target = -1; };
            // Smooth wheel scrolling: ease toward the target offset.
            Scroller.PreviewMouseWheel += (s, e) =>
            {
                if (target < 0) target = Scroller.VerticalOffset;
                target = Math.Max(0, Math.Min(Scroller.ScrollableHeight, target - e.Delta * 0.9));
                e.Handled = true;
            };
            CompositionTarget.Rendering += (s, e) =>
            {
                if (target < 0) return;
                double d = target - Scroller.VerticalOffset;
                if (Math.Abs(d) < 0.5) { Scroller.ScrollToVerticalOffset(target); target = -1; return; }
                Scroller.ScrollToVerticalOffset(Scroller.VerticalOffset + d * 0.18);
            };
        }

        void PlayVideo()
        {
            if (!(DataContext is AppItem app) || app.VideoUrl == null) return;
            Video.Source = new Uri(app.VideoUrl);
            Video.Visibility = Visibility.Visible;
            PlayButton.Visibility = Visibility.Collapsed;
            Video.Play();
        }

        public void StopVideo()
        {
            Video.Stop();
            Video.Visibility = Visibility.Collapsed;
            PlayButton.ClearValue(VisibilityProperty);
            PlayButton.SetBinding(VisibilityProperty, new System.Windows.Data.Binding("HasVideo") { Converter = (System.Windows.Data.IValueConverter)FindResource("BoolToVis") });
        }

        public FrameworkElement Poster => PosterFrame;
        public FrameworkElement[] Content2 => new FrameworkElement[] { BackButton, Info, Strip };
    }
}
