using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Markup.Xaml;
using Avalonia.VisualTree;

namespace Creaps.Hub;

/// <summary>One app's page.</summary>
public partial class PageView : UserControl
{
    public event Action BackRequested;
    public event Action<int> ScreenshotClicked;
    readonly ScrollViewer scroller;
    readonly Control info, back;
    readonly ItemsControl strip;
    public readonly Border Poster;

    public PageView()
    {
        AvaloniaXamlLoader.Load(this);
        scroller = this.FindControl<ScrollViewer>("Scroller");
        Poster = this.FindControl<Border>("PosterFrame");
        info = this.FindControl<Control>("Info"); strip = this.FindControl<ItemsControl>("Strip"); back = this.FindControl<Button>("BackButton");
        ((Button)back).Click += (_, _) => BackRequested?.Invoke();
        this.FindControl<Button>("TabFeatures").Click += (_, _) => ((HubModel)DataContext).WhatsNewTab = false;
        this.FindControl<Button>("TabNews").Click += (_, _) => ((HubModel)DataContext).WhatsNewTab = true;
        scroller.DataContextChanged += (_, _) => scroller.Offset = default;
        // the poster keeps its shape (700 x 394) in any window width
        Poster.SizeChanged += (_, e) => { if (e.WidthChanged) Poster.Height = Math.Round(e.NewSize.Width * 394 / 700); };
        strip.PointerReleased += (_, e) =>
        {
            if (e.InitialPressMouseButton != MouseButton.Left || e.Source is not Visual v) return;
            var shot = v.GetSelfAndVisualAncestors().TakeWhile(x => x != strip).OfType<Border>().FirstOrDefault(b => b.Classes.Contains("thumb"))?.DataContext;
            if (shot is Screenshot s && ((HubModel)DataContext).Selected?.Screens.IndexOf(s) is int i and >= 0) ScreenshotClicked?.Invoke(i);
        };
    }

    /// <summary>What fades in while the poster grows into its place.</summary>
    public Control[] Fading => new[] { back, info, strip };
}
