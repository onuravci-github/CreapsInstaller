using System;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;

namespace Creaps.Setup.Engine
{
    /// <summary>
    /// Starts the app as the signed-in user, never with the installer's administrator rights. From an elevated installer the
    /// start goes through the desktop shell (Explorer), which runs with the user's normal rights: IShellDispatch2.ShellExecute
    /// on the desktop's folder view. If that's not possible, "explorer.exe &lt;exe&gt;" (also runs it unelevated).
    /// </summary>
    public static class UserLaunch
    {
        public static void Start(string exe, string args, Env env)
        {
            string dir = Path.GetDirectoryName(exe);
            if (env.IsSandbox || !Env.IsElevated)
            {
                var psi = new ProcessStartInfo(exe, args ?? "") { UseShellExecute = false, WorkingDirectory = dir };
                if (env.IsSandbox) psi.EnvironmentVariables["CREAPS_DATA_DIR"] = env.SandboxEnvDataDir;
                Process.Start(psi)?.Dispose();
                Log.Write("launch: started " + exe + " directly");
                return;
            }
            if (ViaShell(exe, args, dir)) return;
            Process.Start(new ProcessStartInfo(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe"), "\"" + exe + "\"")
            { UseShellExecute = false })?.Dispose();
            Log.Write("launch: started " + exe + " through explorer.exe");
        }

        /// <summary>Asks the desktop shell to start the program, so it gets Explorer's (the user's normal) rights.</summary>
        public static bool ViaShell(string exe, string args, string dir)
        {
            try
            {
                var shellWindows = (IShellWindows)Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("9BA05972-F6A8-11CF-A442-00A0C90A8F39")));
                object loc = 0 /* CSIDL_DESKTOP */, root = Missing.Value;
                var dispatch = shellWindows.FindWindowSW(ref loc, ref root, 8 /* SWC_DESKTOP */, out int hwnd, 1 /* SWFO_NEEDDISPATCH */);
                var sp = (IServiceProvider)dispatch;
                Guid sid = new Guid("4C96BE40-915C-11CF-99D3-00AA004AE837"), iidBrowser = typeof(IShellBrowser).GUID;
                var browser = (IShellBrowser)sp.QueryService(ref sid, ref iidBrowser);
                browser.QueryActiveShellView(out IShellView view);
                Guid iidDispatch = new Guid("00020400-0000-0000-C000-000000000046");
                view.GetItemObject(0 /* SVGIO_BACKGROUND */, ref iidDispatch, out object folderView);
                object app = folderView.GetType().InvokeMember("Application", BindingFlags.GetProperty, null, folderView, null);
                app.GetType().InvokeMember("ShellExecute", BindingFlags.InvokeMethod, null, app, new object[] { exe, args ?? "", dir, "open", 1 });
                Log.Write("launch: started " + exe + " through the desktop shell (user's normal rights)");
                return true;
            }
            catch (Exception e)
            {
                Log.Write("launch: desktop shell not available (" + e.Message + ")");
                return false;
            }
        }

        [ComImport, Guid("85CB6900-4D95-11CF-960C-0080C7F4EE85"), InterfaceType(ComInterfaceType.InterfaceIsDual)]
        interface IShellWindows
        {
            int Count { get; }
            [return: MarshalAs(UnmanagedType.IDispatch)] object Item([In, MarshalAs(UnmanagedType.Struct)] object index);
            [return: MarshalAs(UnmanagedType.IUnknown)] object _NewEnum();
            int Register([In, MarshalAs(UnmanagedType.IDispatch)] object pid, int hwnd, int swClass);
            int RegisterPending(int threadId, [In] ref object pvarloc, [In] ref object pvarlocRoot, int swClass);
            void Revoke(int cookie);
            void OnNavigate(int cookie, [In] ref object pvarLoc);
            void OnActivated(int cookie, bool fActive);
            [return: MarshalAs(UnmanagedType.IDispatch)] object FindWindowSW([In] ref object pvarLoc, [In] ref object pvarLocRoot, int swClass, out int phwnd, int swfwOptions);
        }

        [ComImport, Guid("6D5140C1-7436-11CE-8034-00AA006009FA"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IServiceProvider
        {
            [return: MarshalAs(UnmanagedType.IUnknown)] object QueryService(ref Guid guidService, ref Guid riid);
        }

        [ComImport, Guid("000214E2-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IShellBrowser
        {
            void GetWindow(out IntPtr hwnd);
            void ContextSensitiveHelp(bool enterMode);
            void InsertMenusSB(IntPtr hmenuShared, IntPtr lpMenuWidths);
            void SetMenuSB(IntPtr hmenuShared, IntPtr holemenuRes, IntPtr hwndActiveObject);
            void RemoveMenusSB(IntPtr hmenuShared);
            void SetStatusTextSB([MarshalAs(UnmanagedType.LPWStr)] string text);
            void EnableModelessSB(bool enable);
            void TranslateAcceleratorSB(IntPtr msg, short id);
            void BrowseObject(IntPtr pidl, uint flags);
            void GetViewStateStream(uint mode, out IntPtr stream);
            void GetControlWindow(uint id, out IntPtr hwnd);
            void SendControlMsg(uint id, uint msg, IntPtr wParam, IntPtr lParam, out IntPtr result);
            void QueryActiveShellView(out IShellView view);
        }

        [ComImport, Guid("000214E3-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IShellView
        {
            void GetWindow(out IntPtr hwnd);
            void ContextSensitiveHelp(bool enterMode);
            void TranslateAccelerator(IntPtr msg);
            void EnableModeless(bool enable);
            void UIActivate(uint state);
            void Refresh();
            void CreateViewWindow(IntPtr previous, IntPtr folderSettings, IntPtr browser, IntPtr rect, out IntPtr hwnd);
            void DestroyViewWindow();
            void GetCurrentInfo(IntPtr folderSettings);
            void AddPropertySheetPages(uint reserved, IntPtr callback, IntPtr lparam);
            void SaveViewState();
            void SelectItem(IntPtr pidl, uint flags);
            void GetItemObject(uint item, ref Guid riid, [MarshalAs(UnmanagedType.IUnknown)] out object ppv);
        }
    }
}
