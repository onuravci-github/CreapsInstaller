using System;
using System.Drawing;
using WF = System.Windows.Forms;

namespace Creaps.Hub
{
    /// <summary>The Hub's icon in the notification area while its window is closed to the tray.</summary>
    public sealed class TrayIcon : IDisposable
    {
        readonly WF.NotifyIcon icon;

        public TrayIcon(Action open, Action exit)
        {
            var menu = new WF.ContextMenuStrip();
            var openItem = menu.Items.Add(L.Get("tray.open"), null, (s, e) => open());
            openItem.Font = new Font(openItem.Font, FontStyle.Bold);
            menu.Items.Add(L.Get("tray.exit"), null, (s, e) => exit());
            icon = new WF.NotifyIcon
            {
                Text = "Creaps Hub",
                Icon = Icon.ExtractAssociatedIcon(Paths.Exe),
                ContextMenuStrip = menu,
            };
            icon.MouseClick += (s, e) => { if (e.Button == WF.MouseButtons.Left) open(); };
            L.Changed += () => { openItem.Text = L.Get("tray.open"); menu.Items[1].Text = L.Get("tray.exit"); };
        }

        public bool Visible { get => icon.Visible; set => icon.Visible = value; }

        public void Dispose() { icon.Visible = false; icon.Dispose(); }
    }
}
