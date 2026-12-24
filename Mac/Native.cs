using System.Runtime.InteropServices;
using System.Text;

namespace Creaps.Hub;

/// <summary>The macOS system calls the Hub needs. On any other system (development preview) they answer with safe defaults.</summary>
public static unsafe class Native
{
    static readonly bool Mac = OperatingSystem.IsMacOS();

    // ---------- processor ----------

    [DllImport("libc")] static extern int sysctlbyname([MarshalAs(UnmanagedType.LPUTF8Str)] string name, int* value, nint* size, IntPtr newValue, nint newSize);

    /// <summary>A number macOS knows about the machine, or null when it doesn't know the name.</summary>
    public static int? Sysctl(string name)
    {
        if (!Mac) return null;
        int v = 0; nint n = sizeof(int);
        return sysctlbyname(name, &v, &n, IntPtr.Zero, 0) == 0 ? v : null;
    }

    // ---------- quarantine mark ----------

    const string Quarantine = "com.apple.quarantine";
    const int NoFollow = 1;
    [DllImport("libc", SetLastError = true)] static extern nint getxattr([MarshalAs(UnmanagedType.LPUTF8Str)] string path, [MarshalAs(UnmanagedType.LPUTF8Str)] string name, byte* value, nint size, uint position, int options);
    [DllImport("libc", SetLastError = true)] static extern int setxattr([MarshalAs(UnmanagedType.LPUTF8Str)] string path, [MarshalAs(UnmanagedType.LPUTF8Str)] string name, byte* value, nint size, uint position, int options);

    /// <summary>The mark browsers put on downloads ("0083;65a1…;Safari;…"), or null when there is none.</summary>
    public static string GetQuarantine(string path)
    {
        if (!Mac) return null;
        var b = stackalloc byte[512];
        nint n = getxattr(path, Quarantine, b, 512, 0, NoFollow);
        return n <= 0 ? null : Encoding.UTF8.GetString(b, (int)n);
    }

    public static bool SetQuarantine(string path, string value)
    {
        if (!Mac) return false;
        var v = Encoding.UTF8.GetBytes(value);
        fixed (byte* p = v) return setxattr(path, Quarantine, p, v.Length, 0, NoFollow) == 0;
    }

    [DllImport("libc", EntryPoint = "kill")] static extern int KillProcess(int pid, int signal);
    /// <summary>Asks a helper process (one without windows) to end.</summary>
    public static void Terminate(int pid) { if (Mac && pid > 1) KillProcess(pid, 15); }

    // ---------- a helper that outlives the Hub ----------

    [DllImport("libc")] static extern IntPtr* _NSGetEnviron();
    [DllImport("libc")] static extern int posix_spawnattr_init(IntPtr* attr);
    [DllImport("libc")] static extern int posix_spawnattr_setflags(IntPtr* attr, short flags);
    [DllImport("libc")] static extern int posix_spawnattr_destroy(IntPtr* attr);
    [DllImport("libc")] static extern int posix_spawn(int* pid, [MarshalAs(UnmanagedType.LPUTF8Str)] string path, IntPtr fileActions, IntPtr* attr, IntPtr* argv, IntPtr envp);
    [DllImport("libc")] public static extern uint getuid();

    /// <summary>Starts a program in a session of its own: launchd ends the children of an app it started at login.</summary>
    public static void SpawnDetached(string exe, params string[] args)
    {
        const short SetSid = 0x0400;   // POSIX_SPAWN_SETSID
        var texts = args.Prepend(exe).Select(Marshal.StringToCoTaskMemUTF8).ToArray();
        try
        {
            var argv = stackalloc IntPtr[texts.Length + 1];
            for (int i = 0; i < texts.Length; i++) argv[i] = texts[i];
            argv[texts.Length] = IntPtr.Zero;
            IntPtr attr; int pid, error = posix_spawnattr_init(&attr);
            if (error == 0)
            {
                error = posix_spawnattr_setflags(&attr, SetSid);
                if (error == 0) error = posix_spawn(&pid, exe, IntPtr.Zero, &attr, argv, *_NSGetEnviron());
                posix_spawnattr_destroy(&attr);
            }
            if (error != 0) throw new IOException(exe + " could not be started (error " + error + ")");
        }
        finally { foreach (var t in texts) Marshal.FreeCoTaskMem(t); }
    }

    // ---------- Objective-C ----------

    const string ObjC = "/usr/lib/libobjc.A.dylib";
    [DllImport(ObjC)] public static extern IntPtr objc_getClass([MarshalAs(UnmanagedType.LPUTF8Str)] string name);
    [DllImport(ObjC)] static extern IntPtr sel_registerName([MarshalAs(UnmanagedType.LPUTF8Str)] string name);
    [DllImport(ObjC)] static extern IntPtr objc_autoreleasePoolPush();
    [DllImport(ObjC)] static extern void objc_autoreleasePoolPop(IntPtr pool);
    [DllImport(ObjC)] public static extern IntPtr objc_allocateClassPair(IntPtr super, [MarshalAs(UnmanagedType.LPUTF8Str)] string name, nint extra);
    [DllImport(ObjC)] public static extern void objc_registerClassPair(IntPtr cls);
    [DllImport(ObjC)] [return: MarshalAs(UnmanagedType.I1)] public static extern bool class_addMethod(IntPtr cls, IntPtr sel, IntPtr imp, [MarshalAs(UnmanagedType.LPUTF8Str)] string types);
    [DllImport(ObjC, EntryPoint = "objc_msgSend")] public static extern IntPtr Send(IntPtr obj, IntPtr sel);
    [DllImport(ObjC, EntryPoint = "objc_msgSend")] public static extern IntPtr Send(IntPtr obj, IntPtr sel, IntPtr arg);
    [DllImport(ObjC, EntryPoint = "objc_msgSend")] public static extern IntPtr SendInt(IntPtr obj, IntPtr sel, nint arg);
    [DllImport(ObjC, EntryPoint = "objc_msgSend")] public static extern IntPtr SendPid(IntPtr obj, IntPtr sel, int arg);
    [DllImport(ObjC, EntryPoint = "objc_msgSend")] public static extern IntPtr SendDouble(IntPtr obj, IntPtr sel, double arg);
    [DllImport(ObjC, EntryPoint = "objc_msgSend")] public static extern void SendSize(IntPtr obj, IntPtr sel, double w, double h);
    [DllImport(ObjC, EntryPoint = "objc_msgSend")] public static extern IntPtr SendData(IntPtr obj, IntPtr sel, byte* bytes, nint length);
    [DllImport(ObjC, EntryPoint = "objc_msgSend")] [return: MarshalAs(UnmanagedType.I1)] public static extern bool SendBool(IntPtr obj, IntPtr sel);
    [DllImport(ObjC, EntryPoint = "objc_msgSend")] static extern IntPtr SendStr(IntPtr obj, IntPtr sel, [MarshalAs(UnmanagedType.LPUTF8Str)] string arg);
    [DllImport(ObjC, EntryPoint = "objc_msgSend")] [return: MarshalAs(UnmanagedType.I1)] static extern bool SendTrash(IntPtr obj, IntPtr sel, IntPtr url, IntPtr resultUrl, IntPtr* error);

    // a rectangle comes back in registers on Apple Silicon, through memory on Intel
    [StructLayout(LayoutKind.Sequential)] public struct NSRect { public double X, Y, W, H; }
    [DllImport(ObjC, EntryPoint = "objc_msgSend")] static extern NSRect SendRectArm(IntPtr obj, IntPtr sel);
    [DllImport(ObjC, EntryPoint = "objc_msgSend_stret")] static extern void SendRectX64(NSRect* result, IntPtr obj, IntPtr sel);
    public static NSRect SendRect(IntPtr obj, IntPtr sel)
    {
        if (RuntimeInformation.ProcessArchitecture == Architecture.Arm64) return SendRectArm(obj, sel);
        NSRect r; SendRectX64(&r, obj, sel); return r;
    }

    public static IntPtr Sel(string s) => sel_registerName(s);
    public static IntPtr Str(string s) => SendStr(objc_getClass("NSString"), Sel("stringWithUTF8String:"), s);
    public static void LoadAppKit() => NativeLibrary.TryLoad("/System/Library/Frameworks/AppKit.framework/AppKit", out _);

    /// <summary>Runs with an autorelease pool around it (needed off the main thread).</summary>
    public static T Pool<T>(Func<T> f) { var pool = objc_autoreleasePoolPush(); try { return f(); } finally { objc_autoreleasePoolPop(pool); } }

    /// <summary>Moves one file or folder to the Trash the way Finder does. Null on success, otherwise the system's reason.</summary>
    public static string Trash(string path)
    {
        if (!Mac) return "macOS only";
        return Pool(() =>
        {
            LoadAppKit();
            var url = Send(objc_getClass("NSURL"), Sel("fileURLWithPath:"), Str(path));
            IntPtr err = IntPtr.Zero;
            if (SendTrash(Send(objc_getClass("NSFileManager"), Sel("defaultManager")), Sel("trashItemAtURL:resultingItemURL:error:"), url, IntPtr.Zero, &err)) return null;
            var d = err == IntPtr.Zero ? IntPtr.Zero : Send(Send(err, Sel("localizedDescription")), Sel("UTF8String"));
            return Marshal.PtrToStringUTF8(d) ?? "?";
        });
    }

    [DllImport("/System/Library/Frameworks/Security.framework/Security")] static extern IntPtr SecTranslocateCreateOriginalPathForURL(IntPtr url, IntPtr* error);

    /// <summary>macOS runs a freshly downloaded app from a hidden copy ("AppTranslocation"); this is where the user has put it.</summary>
    public static string OriginalPlace(string bundle)
    {
        if (!Mac || !bundle.Contains("/AppTranslocation/")) return bundle;
        try
        {
            return Pool(() =>
            {
                LoadAppKit();
                IntPtr error = IntPtr.Zero, url = SecTranslocateCreateOriginalPathForURL(Send(objc_getClass("NSURL"), Sel("fileURLWithPath:"), Str(bundle)), &error);
                return url == IntPtr.Zero ? null : Marshal.PtrToStringUTF8(Send(Send(url, Sel("path")), Sel("UTF8String")));
            }) ?? bundle;
        }
        catch (Exception e) { Log.Write("original place: " + e.Message); return bundle; }
    }

    public enum Quit { Unknown, NotReady, Refused, Sent }

    /// <summary>
    /// Asks an app to quit, as its Quit menu does (it may ask to save first). Unknown: macOS doesn't list the process as an app;
    /// NotReady: it is still starting and would miss the question; Refused: macOS didn't deliver it; Sent: now it is up to the app.
    /// </summary>
    /// <param name="ready">Ask also when macOS doesn't say that it has finished starting.</param>
    public static Quit AskToQuit(int pid, bool ready, out string state)
    {
        state = "";
        if (!Mac) return Quit.Unknown;
        string s = "";
        var answer = Pool(() =>
        {
            LoadAppKit();
            var app = SendPid(objc_getClass("NSRunningApplication"), Sel("runningApplicationWithProcessIdentifier:"), pid);
            if (app == IntPtr.Zero) { s = "not listed as an app"; return Quit.Unknown; }
            bool launched = SendBool(app, Sel("isFinishedLaunching"));
            s = "launched " + launched + ", ended " + SendBool(app, Sel("isTerminated")) + ", policy " + (long)Send(app, Sel("activationPolicy"));
            if (!launched && !ready) return Quit.NotReady;
            bool sent = SendBool(app, Sel("terminate"));
            s += ", terminate answered " + (sent ? "YES" : "NO");
            return sent ? Quit.Sent : Quit.Refused;
        });
        state = s;
        return answer;
    }

    public static bool FinishedLaunching(int pid) => Mac && Pool(() =>
    {
        LoadAppKit();
        var app = SendPid(objc_getClass("NSRunningApplication"), Sel("runningApplicationWithProcessIdentifier:"), pid);
        return app != IntPtr.Zero && SendBool(app, Sel("isFinishedLaunching"));
    });

#if LOCAL_TESTS
    /// <summary>Tests without a window: lets the system's own loop run on this (the main) thread for a moment.</summary>
    public static void RunLoop(double seconds) => Pool(() =>
    {
        var until = SendDouble(objc_getClass("NSDate"), Sel("dateWithTimeIntervalSinceNow:"), seconds);
        return Send(Send(objc_getClass("NSRunLoop"), Sel("currentRunLoop")), Sel("runUntilDate:"), until);
    });
#endif

    /// <summary>The app the user is working in (its process), so the keyboard can go back to it. 0 when unknown.</summary>
    public static int FrontApp()
    {
        if (!Mac) return 0;
        LoadAppKit();
        var app = Send(Send(objc_getClass("NSWorkspace"), Sel("sharedWorkspace")), Sel("frontmostApplication"));
        return app == IntPtr.Zero ? 0 : (int)Send(app, Sel("processIdentifier"));
    }

    public static void Activate(int pid)
    {
        if (!Mac || pid <= 0 || pid == Environment.ProcessId) return;
        var app = SendPid(objc_getClass("NSRunningApplication"), Sel("runningApplicationWithProcessIdentifier:"), pid);
        if (app != IntPtr.Zero) SendInt(app, Sel("activateWithOptions:"), 0);
    }

    [DllImport(ObjC, EntryPoint = "objc_msgSend")] static extern void SendFrame(IntPtr obj, IntPtr sel, NSRect r);
    /// <summary>Where a view sits in the one around it.</summary>
    public static void SetFrame(IntPtr view, NSRect r) => SendFrame(view, Sel("setFrame:"), r);
    [StructLayout(LayoutKind.Sequential)] public struct NSPoint { public double X, Y; }
    [DllImport(ObjC, EntryPoint = "objc_msgSend")] public static extern IntPtr SendPoint(IntPtr obj, IntPtr sel, double x, double y);
    [DllImport(ObjC)] static extern IntPtr object_getClassName(IntPtr obj);

    static IntPtr[] WindowButtons(IntPtr w) => new nint[] { 0, 1, 2 }.Select(i => SendInt(w, Sel("standardWindowButton:"), i)).ToArray();   // close, minimize, zoom

    /// <summary>
    /// Puts the Mac's own window buttons in the middle of a title bar that is higher than the usual one: the system's bar gets that
    /// height and the buttons their place in it. macOS moves them back when the window changes, so this is called again then.
    /// </summary>
    public static void CenterWindowButtons(IntPtr w, double height, double left)
    {
        if (!Mac || w == IntPtr.Zero) return;
        var b = WindowButtons(w);
        if (b.Contains(IntPtr.Zero)) return;
        var bar = Send(b[0], Sel("superview")); var holder = bar == IntPtr.Zero ? IntPtr.Zero : Send(bar, Sel("superview"));
        if (holder == IntPtr.Zero) return;
        var window = SendRect(w, Sel("frame")); var f = SendRect(holder, Sel("frame")); var first = SendRect(b[0], Sel("frame"));
        double step = SendRect(b[1], Sel("frame")).X - first.X;
        if (step is < 10 or > 60 || window.H < height) return;   // not the layout this knows
        if (f.H != height || f.Y != window.H - height) SendFrame(holder, Sel("setFrame:"), new NSRect { X = f.X, Y = window.H - height, W = f.W, H = height });
        double y = Math.Round((height - first.H) / 2);
        if (first.Y == y && first.X == left) return;
        for (int i = 0; i < 3; i++) SendPoint(b[i], Sel("setFrameOrigin:"), left + i * step, y);
    }

#if LOCAL_TESTS
    /// <summary>The middle of the close button from the window's upper left corner, and what a click at a point of the title bar would reach.</summary>
    public static (double x, double y, string hit) WindowButtonPlace(IntPtr w, double atX, double atY)
    {
        var b = WindowButtons(w)[0]; var r = SendRect(b, Sel("frame")); var holder = Send(Send(b, Sel("superview")), Sel("superview")); var h = SendRect(holder, Sel("frame")); double top = SendRect(w, Sel("frame")).H;
        var view = SendPoint(Send(Send(w, Sel("contentView")), Sel("superview")), Sel("hitTest:"), atX, top - atY);
        return (h.X + r.X + r.W / 2, top - (h.Y + r.Y + r.H / 2), view == IntPtr.Zero ? "nothing" : Marshal.PtrToStringUTF8(object_getClassName(view)));
    }
#endif

    /// <summary>Set before the window is shown: it opens over the Space the user is in, also over a full-screen app.</summary>
    public static void OverEverySpace(IntPtr nsWindow)
    {
        if (Mac && nsWindow != IntPtr.Zero) SendInt(nsWindow, Sel("setCollectionBehavior:"), (1 << 0) | (1 << 8));   // canJoinAllSpaces, fullScreenAuxiliary
    }

    /// <summary>Started at login in the menu bar: the user's window keeps the keyboard.</summary>
    public static void Deactivate() { if (Mac) Send(Send(objc_getClass("NSApplication"), Sel("sharedApplication")), Sel("deactivate")); }

    /// <summary>The system's own "About" window; it takes icon and version from Info.plist.</summary>
    public static void ShowAbout() { if (Mac) Send(Send(objc_getClass("NSApplication"), Sel("sharedApplication")), Sel("orderFrontStandardAboutPanel:"), IntPtr.Zero); }

    static string dockBadge = "";
    /// <summary>The red badge macOS draws on the Dock icon; "" takes it away.</summary>
    public static void DockBadge(string text)
    {
        dockBadge = text;
        if (!Mac) return;
        var tile = Send(Send(objc_getClass("NSApplication"), Sel("sharedApplication")), Sel("dockTile"));
        Send(tile, Sel("setBadgeLabel:"), text.Length == 0 ? IntPtr.Zero : Str(text));
    }
#if LOCAL_TESTS
    public static string DockBadgeNow() => Marshal.PtrToStringUTF8(Send(Send(Send(Send(objc_getClass("NSApplication"), Sel("sharedApplication")), Sel("dockTile")), Sel("badgeLabel")), Sel("UTF8String")));
#endif

    /// <summary>With the window closed to the menu bar the Hub has no Dock icon.</summary>
    public static void ShowInDock(bool show)
    {
        if (!Mac) return;
        var app = Send(objc_getClass("NSApplication"), Sel("sharedApplication"));
        SendInt(app, Sel("setActivationPolicy:"), show ? 0 : 1);
        if (show) DockBadge(dockBadge);   // the icon is a new one
        if (show) SendInt(app, Sel("activateIgnoringOtherApps:"), 1);
    }
}
