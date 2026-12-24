using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Platform;

namespace Creaps.Hub;

/// <summary>
/// The Hub's icon in the menu bar. Avalonia's TrayIcon doesn't report clicks on macOS (it can only open a menu), so the icon is
/// made with the system's own NSStatusItem; when that fails, or on another system, the TrayIcon with a menu is used.
/// </summary>
public static unsafe class StatusItem
{
    static IntPtr item, button, badge;
    static TrayIcon fallback;

    public static void Show()
    {
        if (item != IntPtr.Zero || fallback != null) return;
        try { if (OperatingSystem.IsMacOS()) Create(); }
        catch (Exception e) { Log.Write("menu bar: " + e); item = IntPtr.Zero; }
        if (item == IntPtr.Zero) ShowFallback();
        if (HubModel.Current is { } model) { model.UpdatesChanged -= ShowUpdates; model.UpdatesChanged += ShowUpdates; }
        ShowUpdates();
        Log.Write("menu bar: icon shown" + (item == IntPtr.Zero ? " (as a menu)" : ""));
    }

    public static void Hide()
    {
        if (HubModel.Current is { } model) model.UpdatesChanged -= ShowUpdates;
        if (item != IntPtr.Zero)
        {
            RemoveBadge();
            Native.Send(Native.Send(Native.objc_getClass("NSStatusBar"), Native.Sel("systemStatusBar")), Native.Sel("removeStatusItem:"), item);
            Native.Send(item, Native.Sel("release")); item = button = IntPtr.Zero;
        }
        fallback?.Dispose(); fallback = null;
    }

    static byte[] Picture() { using var s = AssetLoader.Open(new Uri("avares://CreapsHub/Assets/menubar.png")); using var m = new MemoryStream(); s.CopyTo(m); return m.ToArray(); }

    static IntPtr target;

    static void Create()
    {
        Native.LoadAppKit();
        if (target == IntPtr.Zero)
        {
            var cls = Native.objc_allocateClassPair(Native.objc_getClass("NSObject"), "CreapsHubStatusTarget", 0);
            if (cls == IntPtr.Zero || !Native.class_addMethod(cls, Native.Sel("clicked:"), (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, IntPtr, void>)&Clicked, "v@:@")) throw new InvalidOperationException("no click handler");
            Native.objc_registerClassPair(cls);
            target = Native.Send(Native.Send(cls, Native.Sel("alloc")), Native.Sel("init"));
        }
        var bar = Native.Send(Native.objc_getClass("NSStatusBar"), Native.Sel("systemStatusBar"));
        var made = Native.SendDouble(bar, Native.Sel("statusItemWithLength:"), -2);   // as wide as it is high
        var b = made == IntPtr.Zero ? IntPtr.Zero : Native.Send(made, Native.Sel("button"));
        if (b == IntPtr.Zero) throw new InvalidOperationException("no status item");
        Native.Send(made, Native.Sel("retain"));
        SetPicture(b, Picture(), 18);
        Native.Send(b, Native.Sel("setToolTip:"), Native.Str("Creaps Hub"));
        Native.Send(b, Native.Sel("setTarget:"), target); Native.Send(b, Native.Sel("setAction:"), Native.Sel("clicked:"));
        Native.SendInt(b, Native.Sel("sendActionOn:"), (1 << 2) | (1 << 4));   // left and right button, when released
        item = made; button = b;
    }

    static IntPtr Image(byte[] png, double w, double h)
    {
        IntPtr data;
        fixed (byte* p = png) data = Native.SendData(Native.objc_getClass("NSData"), Native.Sel("dataWithBytes:length:"), p, png.Length);
        var image = Native.Send(Native.Send(Native.objc_getClass("NSImage"), Native.Sel("alloc")), Native.Sel("initWithData:"), data);
        if (image == IntPtr.Zero) throw new InvalidOperationException("no picture");
        Native.SendSize(image, Native.Sel("setSize:"), w, h);
        return image;
    }

    static void SetPicture(IntPtr on, byte[] png, double width)
    {
        var image = Image(png, width, 18);
        Native.SendInt(image, Native.Sel("setTemplate:"), 1);   // drawn black or white by macOS
        Native.Send(on, Native.Sel("setImage:"), image); Native.Send(image, Native.Sel("release"));
    }

    // ---------- updates waiting ----------

    static IntPtr badgeClass;

    /// <summary>
    /// The number of waiting updates. The flame stays a template picture (macOS colours it), so the red badge is a small view of its
    /// own over it; clicks go through it to the icon.
    /// </summary>
    static void ShowUpdates()
    {
        int n = HubModel.Current?.UpdateCount ?? 0;
        string tip = "Creaps Hub" + (n > 0 ? " · " + HubModel.Current.UpdatesText : "");
        if (fallback != null) fallback.ToolTipText = tip;
        if (item == IntPtr.Zero) return;
        try
        {
            Native.Send(button, Native.Sel("setToolTip:"), Native.Str(tip));
            RemoveBadge();
            Native.SendDouble(item, Native.Sel("setLength:"), n > 0 ? UpdateBadge.Width + 8 : -2);
            if (n == 0) { SetPicture(button, Picture(), 18); return; }
            SetPicture(button, UpdateBadge.Flame(), UpdateBadge.Width);
            if (badgeClass == IntPtr.Zero)
            {
                badgeClass = Native.objc_allocateClassPair(Native.objc_getClass("NSView"), "CreapsHubBadge", 0);
                Native.class_addMethod(badgeClass, Native.Sel("hitTest:"), (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, Native.NSPoint, IntPtr>)&NotHere, "@@:{CGPoint=dd}");
                Native.objc_registerClassPair(badgeClass);
            }
            badge = Native.Send(Native.Send(badgeClass, Native.Sel("alloc")), Native.Sel("init"));
            Native.SendInt(badge, Native.Sel("setWantsLayer:"), 1);
            var image = Image(UpdateBadge.Number(n), UpdateBadge.Badge, UpdateBadge.Badge);
            Native.Send(Native.Send(badge, Native.Sel("layer")), Native.Sel("setContents:"), image); Native.Send(image, Native.Sel("release"));
            Native.Send(button, Native.Sel("addSubview:"), badge);
            PlaceBadge();
            Avalonia.Threading.DispatcherTimer.RunOnce(PlaceBadge, TimeSpan.FromSeconds(0.5));   // again when the menu bar has made room
        }
        catch (Exception e) { Log.Write("menu bar badge: " + e); }
    }

    /// <summary>The upper right corner of the picture, which the button shows in its middle.</summary>
    static void PlaceBadge()
    {
        if (badge == IntPtr.Zero) return;
        var b = Native.SendRect(button, Native.Sel("bounds")); double s = UpdateBadge.Badge;
        double top = Math.Max(0, (b.H - UpdateBadge.Height) / 2 - 1);
        Native.SetFrame(badge, new Native.NSRect { X = (b.W + UpdateBadge.Width) / 2 - s, Y = Native.SendBool(button, Native.Sel("isFlipped")) ? top : b.H - top - s, W = s, H = s });
    }

    static void RemoveBadge()
    {
        if (badge == IntPtr.Zero) return;
        Native.Send(badge, Native.Sel("removeFromSuperview")); Native.Send(badge, Native.Sel("release")); badge = IntPtr.Zero;
    }

    [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvCdecl) })]
    static IntPtr NotHere(IntPtr self, IntPtr sel, Native.NSPoint at) => IntPtr.Zero;

    [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvCdecl) })]
    static void Clicked(IntPtr self, IntPtr sel, IntPtr sender)
    {
        // no exception may leave this method: macOS called it
        try { Avalonia.Threading.Dispatcher.UIThread.Post(Toggle); } catch { }
    }

    static void Toggle()
    {
        try { var (x, y) = Place(); PanelWindow.Toggle(HubModel.Current, x, y); }
        catch (Exception e) { Log.Write("menu bar panel: " + e); App.OpenHub(); }
    }

    /// <summary>The middle of the icon and its lower edge. macOS counts from the bottom of the main screen, Avalonia from its top.</summary>
    static (double x, double y) Place()
    {
        var r = Native.SendRect(Native.Send(button, Native.Sel("window")), Native.Sel("frame"));
        var screens = Native.Send(Native.objc_getClass("NSScreen"), Native.Sel("screens"));
        var main = Native.SendRect(Native.Send(screens, Native.Sel("firstObject")), Native.Sel("frame"));
        return (r.X + r.W / 2, main.H - r.Y);
    }

#if LOCAL_TESTS
    /// <summary>Tests on a Mac: the badge's place in the icon, and whether a click in its middle reaches the icon.</summary>
    public static (bool shown, Native.NSRect badge, Native.NSRect icon, bool click) TestBadge()
    {
        if (badge == IntPtr.Zero) return default;
        var r = Native.SendRect(badge, Native.Sel("frame")); var b = Native.SendRect(button, Native.Sel("bounds"));
        return (true, r, b, Native.SendPoint(badge, Native.Sel("hitTest:"), r.X + r.W / 2, r.Y + r.H / 2) == IntPtr.Zero);
    }

    /// <summary>Tests on a Mac: as if the user had clicked the icon.</summary>
    public static (bool native, double x, double y) TestClick() { if (item == IntPtr.Zero) return default; var (x, y) = Place(); Native.Send(button, Native.Sel("performClick:"), IntPtr.Zero); return (true, x, y); }
#endif

    static void ShowFallback()
    {
        using var s = AssetLoader.Open(new Uri("avares://CreapsHub/Assets/menubar.png"));
        fallback = new TrayIcon { Icon = new WindowIcon(s), ToolTipText = "Creaps Hub", Menu = new NativeMenu() };
        MacOSProperties.SetIsTemplateIcon(fallback, true);
        void Fill()
        {
            var m = fallback.Menu; m.Items.Clear(); var model = HubModel.Current;
            void Add(string text, Action run) { var i = new NativeMenuItem(text); i.Click += (_, _) => run(); m.Items.Add(i); }
            Add(L.Get("tray.open"), App.OpenHub);
            if (model.UpdateCount > 0) Add(model.PanelUpdateText, () => { App.OpenHub(); model.UpdateAllCommand.Execute(null); });
            m.Items.Add(new NativeMenuItemSeparator());
            foreach (var a in model.InstalledApps) Add(L.F("openApp", a.Name), () => { if (a.Installed?.NeedsApproval == true) App.OpenHub(); model.Open(a); });
            m.Items.Add(new NativeMenuItemSeparator());
            Add(L.Get("tray.exit"), App.Quit);
        }
        Fill();
        fallback.Menu.NeedsUpdate += (_, _) => Fill();
        TrayIcon.SetIcons(Application.Current, new TrayIcons { fallback });
    }
}
