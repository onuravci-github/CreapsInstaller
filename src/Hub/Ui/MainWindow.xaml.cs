using System;
using System.ComponentModel;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;

namespace Creaps.Hub
{
    public partial class MainWindow : Window
    {
        readonly HubModel model;

        public MainWindow(HubModel model)
        {
            this.model = model;
            InitializeComponent();
            DataContext = model;
            PreviewKeyDown += (s, e) => { if (Hub.HandleKey(e.Key)) e.Handled = true; };
            Card.Clip = new RectangleGeometry(new Rect(0, 0, Card.Width, Card.Height), 16, 16);
            TitleBar.MouseLeftButtonDown += (s, e) => { if (e.ButtonState == MouseButtonState.Pressed && e.OriginalSource is FrameworkElement fe && !(fe.TemplatedParent is System.Windows.Controls.Button)) DragMove(); };
            // Back from another window (an uninstaller, an app): see what changed.
            Activated += (s, e) => { if (!model.IsBusy) model.RefreshInstalled(); };
            FitToScreen();
        }

        /// <summary>Smaller screens (e.g. 1366x768, or 150% scaling): the whole window is scaled down to fit.</summary>
        void FitToScreen()
        {
            var wa = SystemParameters.WorkArea;
            double w = Card.Width + 56, h = Card.Height + 56;
            double k = Math.Min(1, Math.Min((wa.Width - 8) / w, (wa.Height - 8) / h));
            if (k < 1) Root.LayoutTransform = new ScaleTransform(k, k);
        }

        protected override void OnClosing(CancelEventArgs e)
        {
            // An install that already has administrator rights keeps running without the Hub, but its progress would be lost.
            if (model.IsInstallingNow) { e.Cancel = true; model.ShowNotice(L.Get("closeBusy")); }
            else if (model.IsBusy) { Log.Write("close: cancelling downloads"); model.CancelAll(); }
            base.OnClosing(e);
        }

        void Settings_Click(object s, RoutedEventArgs e) => SettingsMenu.Show((FrameworkElement)s);
        void Minimize_Click(object s, RoutedEventArgs e) => WindowState = WindowState.Minimized;
        void Close_Click(object s, RoutedEventArgs e) => Close();
    }
}
