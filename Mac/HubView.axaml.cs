using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Markup.Xaml;
using Avalonia.Media;
using Avalonia.Threading;

namespace Creaps.Hub;

/// <summary>
/// Home grid + app page. T = 0: grid; T = 1: page. In between, the clicked card's media area moves and grows into the page's
/// poster frame (icon fades into the poster), the grid fades and shrinks slightly, the page's content fades in.
/// </summary>
public partial class HubView : UserControl
{
    public readonly GridView Cards; public readonly PageView Page;
    readonly Panel root; readonly Border ghost; readonly Control ghostGlow, ghostIcon, ghostPoster;
    readonly ScaleTransform cardsScale = new();
    readonly DispatcherTimer timer = new() { Interval = TimeSpan.FromMilliseconds(8) };
    Rect from, to; double t, start, target; long startedAt;
    HubModel Model => (HubModel)DataContext;
    HubModel bound;

    public HubView()
    {
        AvaloniaXamlLoader.Load(this);
        root = this.FindControl<Panel>("Root"); Cards = this.FindControl<GridView>("Cards"); Page = this.FindControl<PageView>("Page");
        ghost = this.FindControl<Border>("Ghost"); ghostGlow = this.FindControl<Control>("GhostGlow"); ghostIcon = this.FindControl<Control>("GhostIcon"); ghostPoster = this.FindControl<Control>("GhostPoster");
        Cards.RenderTransform = cardsScale;
        Cards.CardClicked += item => { Model.WhatsNewTab = false; Open(item, true); };
        Page.BackRequested += () => Back(true);
        Page.ScreenshotClicked += i => Model.Lightbox = i;
        this.FindControl<Button>("LightboxClose").Click += (_, _) => Model.Lightbox = -1;
        var light = this.FindControl<Grid>("Lightbox");
        light.PointerPressed += (_, e) => { if (e.Source == light) { Model.Lightbox = -1; e.Handled = true; } };   // beside the picture
        this.FindControl<Button>("LightboxPrev").Click += (_, _) => Step(-1);
        this.FindControl<Button>("LightboxNext").Click += (_, _) => Step(1);
        timer.Tick += (_, _) =>
        {
            double k = Math.Min(1, (Environment.TickCount64 - startedAt) / 250.0);
            k = k < 0.5 ? 4 * k * k * k : 1 - Math.Pow(-2 * k + 2, 3) / 2;
            Apply(start + (target - start) * k);
            if (k >= 1) timer.Stop();
        };
        DataContextChanged += (_, _) =>
        {
            if (bound != null) bound.OpenPageRequested -= OpenRequested;
            bound = DataContext as HubModel;
            if (bound != null) bound.OpenPageRequested += OpenRequested;
        };
    }

    public bool PageOpen => target > 0.5;

    void OpenRequested(AppItem app, bool news)
    {
        Model.WhatsNewTab = news;
        if (PageOpen) { Model.Selected = app; return; }
        Open(app, true);
    }

    Rect Place(Control c) => c?.TranslatePoint(default, root) is { } p ? new Rect(p, c.Bounds.Size) : new Rect(root.Bounds.Center.X - 100, root.Bounds.Center.Y - 60, 200, 120);

    public void Open(AppItem item, bool animate)
    {
        Model.Selected = item;
        UpdateLayout();
        from = Place(Cards.MediaOf(item)); to = Place(Page.Poster);
        Go(1, animate);
    }

    public void Back(bool animate)
    {
        if (Model.Selected == null) return;
        // the window may have another size now
        from = Place(Cards.MediaOf(Model.Selected)); to = Place(Page.Poster);
        Go(0, animate);
    }

    void Go(double to01, bool animate)
    {
        start = t; target = to01; startedAt = Environment.TickCount64;
        if (animate) timer.Start(); else { timer.Stop(); Apply(to01); }
    }

    /// <summary>⌘← and ⌘[: one step back (large picture, then page). False on the home page.</summary>
    public bool StepBack()
    {
        if (Model.LightboxOpen) Model.Lightbox = -1;
        else if (PageOpen) Back(true);
        else return false;
        return true;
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
        if (PageOpen && k is Key.Escape or Key.Back) { Back(true); return true; }
        return false;
    }

    void Step(int d)
    {
        int n = Model.Selected?.Screens.Count ?? 0;
        if (n > 0) Model.Lightbox = (Model.Lightbox + d + n) % n;
    }

    void Apply(double value)
    {
        t = value;
        bool open = t >= 0.999, closed = t <= 0.001;
        // Grid: fades out in the first 60%, shrinks a little. Its keyboard focus goes with it.
        double g = Math.Min(1, t / 0.6);
        Cards.Opacity = 1 - g; cardsScale.ScaleX = cardsScale.ScaleY = 1 - 0.03 * g;
        Cards.IsHitTestVisible = closed; Cards.IsEnabled = !open;
        // Page content: fades in during the last 50%.
        double p = Math.Max(0, (t - 0.5) / 0.5);
        Page.Opacity = closed ? 0 : 1; Page.IsHitTestVisible = open; Page.IsEnabled = !closed;
        foreach (var c in Page.Fading) c.Opacity = p;
        Page.Poster.Opacity = open ? 1 : 0;
        ghost.IsVisible = !open && !closed;
        if (!ghost.IsVisible) return;
        double L(double a, double b) => a + (b - a) * t;
        double w = L(from.Width, to.Width), h = L(from.Height, to.Height), k = from.Width > 0 ? w / from.Width : 1;
        Canvas.SetLeft(ghost, L(from.X, to.X)); Canvas.SetTop(ghost, L(from.Y, to.Y));
        ghost.Width = w; ghost.Height = h; ghost.CornerRadius = new CornerRadius(L(13, 16));
        ghostIcon.Width = ghostIcon.Height = 92 * Math.Min(k, 1.2); ghostIcon.Opacity = 1 - Math.Min(1, t / 0.3);
        ghostGlow.Width = 200 * k; ghostGlow.Height = 150 * k;
        ghostPoster.Opacity = Math.Clamp((t - 0.05) / 0.35, 0, 1);
    }
}
