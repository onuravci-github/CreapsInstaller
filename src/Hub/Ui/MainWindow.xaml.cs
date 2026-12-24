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
            PreviewKeyDown += (s, e) =>
            {
                if (model.HubCardOpen && e.Key == Key.Escape) { model.HubCardOpen = false; e.Handled = true; }
                else if (Hub.HandleKey(e.Key)) e.Handled = true;
            };
            TaskbarItemInfo = new System.Windows.Shell.TaskbarItemInfo();
            model.UpdatesChanged += ShowBadge; ShowBadge();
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

        /// <summary>The red number on the taskbar button (the tray icon has its own).</summary>
        void ShowBadge()
        {
            TaskbarItemInfo.Overlay = UpdateBadge.Taskbar(model.UpdateCount);
            TaskbarItemInfo.Description = model.UpdatesText;
        }

        TrayIcon tray;
        bool exiting;

        /// <summary>Hides the window; the Hub stays in the notification area.</summary>
        public void ToTray()
        {
            if (tray == null) tray = new TrayIcon(ShowFromTray, Exit);
            tray.Visible = true;
            Hide();
            TrimSoon();
        }

        System.Windows.Threading.DispatcherTimer trimTimer;

        /// <summary>
        /// In the tray the Hub only waits: a few seconds after hiding, collect garbage and give the memory back to Windows
        /// (screens, pictures and layout come back from disk cache when the window opens again).
        /// </summary>
        void TrimSoon()
        {
            trimTimer ??= new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(3) };
            trimTimer.Stop();
            trimTimer.Tick -= TrimTick; trimTimer.Tick += TrimTick;
            trimTimer.Start();
        }

        void TrimTick(object s, EventArgs e)
        {
            trimTimer.Stop();
            if (IsVisible) return;
            GC.Collect(2, GCCollectionMode.Forced, true, true);
            GC.WaitForPendingFinalizers();
            GC.Collect(2, GCCollectionMode.Forced, true, true);
            try { using (var p = System.Diagnostics.Process.GetCurrentProcess()) SetProcessWorkingSetSize(p.Handle, (IntPtr)(-1), (IntPtr)(-1)); } catch { }
            Log.Write("tray: memory trimmed");
        }

        [System.Runtime.InteropServices.DllImport("kernel32.dll")] static extern bool SetProcessWorkingSetSize(IntPtr proc, IntPtr min, IntPtr max);

        public void ShowFromTray()
        {
            model.CheckIfStale();
            Show();
            if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
            Activate(); Topmost = true; Topmost = false; Focus();
            if (tray != null && !SettingsMenu.TrayOnClose) tray.Visible = false;
        }

        /// <summary>Self-update: close for real (not to the tray), so the new Hub can start.</summary>
        public void ExitForUpdate() { exiting = true; tray?.Dispose(); tray = null; }

        /// <summary>Tray menu "Exit": really closes.</summary>
        public void Exit() { exiting = true; ShowFromTray(); Close(); }

        protected override void OnClosed(EventArgs e) { tray?.Dispose(); base.OnClosed(e); }

        protected override void OnClosing(CancelEventArgs e)
        {
            if (!exiting && SettingsMenu.TrayOnClose)
            {
                e.Cancel = true; ToTray(); base.OnClosing(e); return;
            }
            exiting = false;
            // An install that already has administrator rights keeps running without the Hub, but its progress would be lost.
            if (model.IsInstallingNow) { e.Cancel = true; model.ShowNotice(L.Get("closeBusy")); }
            else if (model.IsBusy) { Log.Write("close: cancelling downloads"); model.CancelAll(); }
            base.OnClosing(e);
        }

        void Settings_Click(object s, RoutedEventArgs e) => SettingsMenu.Show((FrameworkElement)s);
        void HubCard_Outside(object s, MouseButtonEventArgs e) { model.HubCardOpen = false; e.Handled = true; }
        void Minimize_Click(object s, RoutedEventArgs e) => WindowState = WindowState.Minimized;
        void Close_Click(object s, RoutedEventArgs e) => Close();
    }
}
