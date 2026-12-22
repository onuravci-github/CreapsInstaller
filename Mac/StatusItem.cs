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
    static IntPtr item, button;
    static TrayIcon fallback;

    public static void Show()
    {
        if (item != IntPtr.Zero || fallback != null) return;
        try { if (OperatingSystem.IsMacOS()) Create(); }
        catch (Exception e) { Log.Write("menu bar: " + e); item = IntPtr.Zero; }
        if (item == IntPtr.Zero) ShowFallback();
        Log.Write("menu bar: icon shown" + (item == IntPtr.Zero ? " (as a menu)" : ""));
    }

    public static void Hide()
    {
        if (item != IntPtr.Zero)
        {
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
        var png = Picture(); IntPtr data;
        fixed (byte* p = png) data = Native.SendData(Native.objc_getClass("NSData"), Native.Sel("dataWithBytes:length:"), p, png.Length);
        var image = Native.Send(Native.Send(Native.objc_getClass("NSImage"), Native.Sel("alloc")), Native.Sel("initWithData:"), data);
        if (image == IntPtr.Zero) throw new InvalidOperationException("no picture");
        Native.SendSize(image, Native.Sel("setSize:"), 18, 18);
        Native.SendInt(image, Native.Sel("setTemplate:"), 1);   // drawn black or white by macOS
        Native.Send(b, Native.Sel("setImage:"), image); Native.Send(image, Native.Sel("release"));
        Native.Send(b, Native.Sel("setToolTip:"), Native.Str("Creaps Hub"));
        Native.Send(b, Native.Sel("setTarget:"), target); Native.Send(b, Native.Sel("setAction:"), Native.Sel("clicked:"));
        Native.SendInt(b, Native.Sel("sendActionOn:"), (1 << 2) | (1 << 4));   // left and right button, when released
        item = made; button = b;
    }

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
