using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;

namespace Creaps.Hub
{
    public partial class GridView : UserControl
    {
        /// <summary>A card was clicked anywhere except its buttons: (app, the card's media area).</summary>
        public event Action<AppItem, FrameworkElement> CardClicked;

        public GridView()
        {
            InitializeComponent();
            Items.MouseLeftButtonUp += (s, e) =>
            {
                for (var d = e.OriginalSource as DependencyObject; d != null && d != Items; d = VisualTreeHelper.GetParent(d))
                    if (d is ButtonBase) return;
                if (e.ChangedButton != MouseButton.Left) return;
                if (ItemsControl.ContainerFromElement(Items, (DependencyObject)e.OriginalSource) is ContentPresenter cp && cp.Content is AppItem app)
                    CardClicked?.Invoke(app, MediaOf(app));
            };
        }

        public FrameworkElement CardOf(AppItem app)
        {
            var cp = Items.ItemContainerGenerator.ContainerFromItem(app) as ContentPresenter;
            return cp?.ContentTemplate.FindName("card", cp) as FrameworkElement;
        }

        public FrameworkElement MediaOf(AppItem app)
        {
            var cp = Items.ItemContainerGenerator.ContainerFromItem(app) as ContentPresenter;
            return cp?.ContentTemplate.FindName("media", cp) as FrameworkElement;
        }
    }
}
