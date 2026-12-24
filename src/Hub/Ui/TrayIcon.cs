using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using WF = System.Windows.Forms;

namespace Creaps.Hub
{
    /// <summary>The Hub's icon in the notification area while its window is closed to the tray. Its right-click menu is
    /// drawn in the Hub's own dark colors and shows how many updates are waiting.</summary>
    public sealed class TrayIcon : IDisposable
    {
        readonly WF.NotifyIcon icon;
        readonly WF.ContextMenuStrip menu;
        readonly Action open, exit;

        public TrayIcon(Action open, Action exit)
        {
            this.open = open; this.exit = exit;
            menu = new WF.ContextMenuStrip
            {
                Renderer = new DarkRenderer(), BackColor = Bg, ForeColor = Text1, ShowImageMargin = false,
                Font = new Font("Segoe UI", 9.75f), Padding = new WF.Padding(4, 6, 4, 6), DropShadowEnabled = true,
            };
            menu.Opening += (s, e) => { Build(); e.Cancel = false; };
            icon = new WF.NotifyIcon { Text = "Creaps Hub", ContextMenuStrip = menu };
            // left click: the small panel with the installed apps; double click: the Hub window
            icon.MouseClick += (s, e) => { if (e.Button == WF.MouseButtons.Left && HubModel.Current != null) TrayFlyout.Toggle(HubModel.Current, open); };
            icon.MouseDoubleClick += (s, e) => { if (e.Button == WF.MouseButtons.Left) { TrayFlyout.Current?.CloseNow(); open(); } };
            if (HubModel.Current != null) HubModel.Current.UpdatesChanged += Badge;
            Badge();
        }

        static int Updates => HubModel.Current?.UpdateCount ?? 0;

        /// <summary>The red number on the icon, the same in words when the mouse is on it.</summary>
        void Badge()
        {
            var old = icon.Icon;
            icon.Icon = UpdateBadge.Tray(Updates);
            old?.Dispose();
            var t = Updates > 0 ? "Creaps Hub · " + HubModel.Current.UpdatesText : "Creaps Hub";
            icon.Text = t.Length > 63 ? t.Substring(0, 63) : t;   // Windows' limit
        }

        void Build()
        {
            menu.Items.Clear();
            int n = Updates;
            var head = new WF.ToolStripLabel("Creaps Hub") { ForeColor = Text2, Font = new Font("Segoe UI Semibold", 9f), Margin = new WF.Padding(8, 2, 8, 4) };
            menu.Items.Add(head);
            Item(L.Get("tray.open"), open, bold: true);
            if (n > 0)
                Item(L.F("tray.updates", n), () => { open(); var m = HubModel.Current; if (m != null && m.UpdateAllCommand.CanExecute(null)) m.UpdateAllCommand.Execute(null); }, accent: true);
            else
                Item(L.Get("tray.check"), () => { open(); HubModel.Current?.CheckNow(); });
            menu.Items.Add(new WF.ToolStripSeparator());
            Item(L.Get("tray.exit"), exit);
        }

        void Item(string text, Action run, bool bold = false, bool accent = false)
        {
            var it = new WF.ToolStripMenuItem(text) { ForeColor = accent ? Accent : Text1, Padding = new WF.Padding(6, 7, 18, 7) };
            if (bold || accent) it.Font = new Font("Segoe UI Semibold", 9.75f);
            it.Click += (s, e) => run();
            menu.Items.Add(it);
        }

        public bool Visible { get => icon.Visible; set { icon.Visible = value; if (value) Badge(); } }

        public void Dispose()
        {
            if (HubModel.Current != null) HubModel.Current.UpdatesChanged -= Badge;
            icon.Visible = false; icon.Icon?.Dispose(); icon.Dispose(); menu.Dispose();
        }

        // the Hub's palette (Styles.xaml / AppMenu)
        static readonly Color Bg = Color.FromArgb(0x21, 0x24, 0x2C), Border = Color.FromArgb(0x34, 0x38, 0x44), Hover = Color.FromArgb(0x2F, 0x33, 0x3D),
            Text1 = Color.FromArgb(0xE7, 0xE9, 0xEE), Text2 = Color.FromArgb(0x95, 0x9B, 0xA8), Accent = Color.FromArgb(0x9A, 0x8C, 0xFF), Line = Color.FromArgb(0x30, 0x34, 0x3E);

        sealed class DarkRenderer : WF.ToolStripRenderer
        {
            protected override void OnRenderToolStripBackground(WF.ToolStripRenderEventArgs e) { using (var b = new SolidBrush(Bg)) e.Graphics.FillRectangle(b, e.AffectedBounds); }
            protected override void OnRenderToolStripBorder(WF.ToolStripRenderEventArgs e)
            {
                var r = new Rectangle(0, 0, e.ToolStrip.Width - 1, e.ToolStrip.Height - 1);
                using (var p = new Pen(Border)) e.Graphics.DrawRectangle(p, r);
            }
            protected override void OnRenderMenuItemBackground(WF.ToolStripItemRenderEventArgs e)
            {
                if (!e.Item.Selected || !e.Item.Enabled) return;
                e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
                var r = new Rectangle(2, 1, e.Item.Width - 4, e.Item.Height - 2);
                using (var path = Round(r, 6)) using (var b = new SolidBrush(Hover)) e.Graphics.FillPath(b, path);
            }
            protected override void OnRenderItemText(WF.ToolStripItemTextRenderEventArgs e)
            {
                e.TextColor = e.Item.ForeColor;
                e.TextFormat |= WF.TextFormatFlags.Left;
                base.OnRenderItemText(e);
            }
            protected override void OnRenderSeparator(WF.ToolStripSeparatorRenderEventArgs e)
            {
                int y = e.Item.Height / 2;
                using (var p = new Pen(Line)) e.Graphics.DrawLine(p, 8, y, e.Item.Width - 8, y);
            }
            static GraphicsPath Round(Rectangle r, int d)
            {
                var g = new GraphicsPath(); d *= 2;
                g.AddArc(r.X, r.Y, d, d, 180, 90); g.AddArc(r.Right - d, r.Y, d, d, 270, 90);
                g.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90); g.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
                g.CloseFigure(); return g;
            }
        }
    }
}
