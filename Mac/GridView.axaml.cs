using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Markup.Xaml;
using Avalonia.VisualTree;

namespace Creaps.Hub;

/// <summary>The home page: every app as a card.</summary>
public partial class GridView : UserControl
{
    /// <summary>A card was clicked anywhere except its buttons.</summary>
    public event Action<AppItem> CardClicked;
    readonly ItemsControl items;

    public GridView()
    {
        AvaloniaXamlLoader.Load(this);
        items = this.FindControl<ItemsControl>("Items");
        items.PointerReleased += (_, e) =>
        {
            if (e.InitialPressMouseButton != MouseButton.Left || e.Source is not Visual v) return;
            var path = v.GetSelfAndVisualAncestors().TakeWhile(x => x != items).ToList();
            if (path.Any(x => x is Button)) return;
            // released where it was pressed, not after dragging away
            if (path.OfType<Border>().FirstOrDefault(b => b.Classes.Contains("card")) is { DataContext: AppItem app } card && new Rect(card.Bounds.Size).Contains(e.GetPosition(card))) CardClicked?.Invoke(app);
        };
        // fewer columns in a narrow window
        SizeChanged += (_, e) => Columns(e.NewSize.Width);
        items.Loaded += (_, _) => Columns(Bounds.Width);
    }

    void Columns(double width)
    {
        if (items.GetVisualDescendants().OfType<UniformGrid>().FirstOrDefault() is { } g) g.Columns = width >= 1180 ? 4 : width >= 900 ? 3 : 2;
    }

    public Control CardOf(AppItem app) => items.GetVisualDescendants().OfType<Border>().FirstOrDefault(b => b.Classes.Contains("card") && b.DataContext == app);
    public Control MediaOf(AppItem app) => CardOf(app)?.GetVisualDescendants().OfType<Border>().FirstOrDefault(b => b.Classes.Contains("media"));
}
