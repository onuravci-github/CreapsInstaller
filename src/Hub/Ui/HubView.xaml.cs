using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace Creaps.Hub
{
    /// <summary>
    /// Home grid + app page. T = 0: grid; T = 1: page. In between, the clicked card's media area moves and grows into the
    /// page's poster frame (icon fades into the poster), the grid fades and shrinks slightly, the page's content fades in.
    /// </summary>
    public partial class HubView : UserControl
    {
        public static readonly DependencyProperty TProperty = DependencyProperty.Register("T", typeof(double), typeof(HubView),
            new PropertyMetadata(0.0, (d, e) => ((HubView)d).Apply((double)e.NewValue)));
        public double T { get => (double)GetValue(TProperty); set => SetValue(TProperty, value); }

        readonly ScaleTransform CardsScale = new ScaleTransform();
        Rect from, to;
        bool fromHover;
        HubModel Model => (HubModel)DataContext;

        public HubView()
        {
            InitializeComponent();
            Cards.RenderTransform = CardsScale;
            Cards.CardClicked += (item, media) => { Model.WhatsNewTab = false; Open(item, media, animate: true); };
            Page.BackRequested += () => Back(true);
            Page.ScreenshotClicked += i => Model.Lightbox = i;
            DataContextChanged += (s, e) =>
            {
                if (e.OldValue is HubModel old) { old.OpenPageRequested -= OpenRequested; old.MenuRequested -= MenuRequested; }
                if (e.NewValue is HubModel m) { m.OpenPageRequested += OpenRequested; m.MenuRequested += MenuRequested; }
            };
        }

        void MenuRequested(AppItem app, FrameworkElement anchor) { if (anchor != null) AppMenu.Show(Model, app, anchor); }

        /// <summary>From the ⋯ menu: the app's page, optionally on the What's new tab.</summary>
        void OpenRequested(AppItem app, bool news)
        {
            Model.WhatsNewTab = news;
            if (T > 0.5 && Model.Selected == app) return;
            if (T > 0.5) { Model.Selected = app; return; }
            var media = Cards.MediaOf(app);
            if (media != null) Open(app, media, animate: true);
        }

        public void Open(AppItem item, FrameworkElement media, bool animate)
        {
            Model.Selected = item;
            fromHover = false;   // the card shows no poster: it fades in on the way to the page
            UpdateLayout();
            from = new Rect(media.TranslatePoint(new Point(0, 0), Root), new Size(media.ActualWidth, media.ActualHeight));
            to = new Rect(Page.Poster.TranslatePoint(new Point(0, 0), Root), new Size(Page.Poster.ActualWidth, Page.Poster.ActualHeight));
            if (animate) Animate(1); else Apply(T);
        }

        public void Back(bool animate)
        {
            if (Model.Selected == null) return;
            Page.StopVideo();
            // The card may have moved (window size): measure again.
            var media = Cards.MediaOf(Model.Selected);
            if (media != null) from = new Rect(media.TranslatePoint(new Point(0, 0), Root), new Size(media.ActualWidth, media.ActualHeight));
            fromHover = false;
            if (animate) Animate(0); else T = 0;
        }

        void Animate(double target)
        {
            var a = new DoubleAnimation(target, TimeSpan.FromMilliseconds(250)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseInOut } };
            BeginAnimation(TProperty, a);
        }

        public bool HandleKey(Key k)
        {
            if (Model.LightboxOpen)
            {
                if (k == Key.Escape) Model.Lightbox = -1;
                else if (k == Key.Left) Step(-1);
                else if (k == Key.Right) Step(1);
                else return false;
                return true;
            }
            if (T > 0.5 && (k == Key.Escape || k == Key.Back)) { Back(true); return true; }
            return false;
        }

        void Step(int d)
        {
            int n = Model.Selected.Screens.Count;
            if (n > 0) Model.Lightbox = (Model.Lightbox + d + n) % n;
        }
        void LightboxClose(object s, RoutedEventArgs e) => Model.Lightbox = -1;
        void LightboxPrev(object s, RoutedEventArgs e) => Step(-1);
        void LightboxNext(object s, RoutedEventArgs e) => Step(1);

        void Apply(double t)
        {
            bool open = t >= 0.999, closed = t <= 0.001;
            // Grid: fades out in the first 60%, shrinks a little.
            double g = Math.Min(1, t / 0.6);
            Cards.Opacity = 1 - g;
            CardsScale.ScaleX = CardsScale.ScaleY = 1 - 0.03 * g;
            Cards.IsHitTestVisible = closed;
            // Page content: fades in during the last 50%.
            double p = Math.Max(0, (t - 0.5) / 0.5);
            Page.Opacity = closed ? 0 : 1;
            foreach (var el in Page.Content2) el.Opacity = p;
            Page.Poster.Opacity = open ? 1 : 0;
            Page.IsHitTestVisible = open;
            // The moving element.
            Ghost.Visibility = open || closed ? Visibility.Collapsed : Visibility.Visible;
            if (Ghost.Visibility == Visibility.Visible)
            {
                var r = new Rect(Lerp(from.X, to.X, t), Lerp(from.Y, to.Y, t), Lerp(from.Width, to.Width, t), Lerp(from.Height, to.Height, t));
                Canvas.SetLeft(Ghost, r.X); Canvas.SetTop(Ghost, r.Y);
                Ghost.Width = r.Width; Ghost.Height = r.Height;
                double radius = Lerp(13, 16, t);
                GhostClip.Rect = new Rect(0, 0, r.Width, r.Height); GhostClip.RadiusX = GhostClip.RadiusY = radius;
                // The icon keeps its card size relative to the frame, then fades into the poster.
                // The icon grows only a little and fades out early; the poster takes over.
                double k = r.Width / from.Width;
                GhostIcon.Width = GhostIcon.Height = 92 * Math.Min(k, 1.2);
                GhostIcon.Opacity = 1 - Math.Min(1, t / 0.3);
                GhostGlow.Width = 200 * k; GhostGlow.Height = 150 * k;
                GhostPoster.Opacity = fromHover ? 1 : Math.Min(1, Math.Max(0, (t - 0.05) / 0.35));
            }
        }

        static double Lerp(double a, double b, double t) => a + (b - a) * t;
    }
}
