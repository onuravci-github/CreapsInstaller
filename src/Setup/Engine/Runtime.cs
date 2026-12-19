using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Runtime.InteropServices;
using System.Security.Cryptography.X509Certificates;
using System.Threading;
using Microsoft.Win32;

namespace Creaps.Setup.Engine
{
    /// <summary>.NET 10 Desktop Runtime / .NET Framework 4.7.2 checks, and the runtime download from Microsoft.</summary>
    public static class Runtime
    {
        public const string DesktopRuntimeUrl = "https://aka.ms/dotnet/10.0/windowsdesktop-runtime-win-x64.exe";

        public static bool IsPresent(string runtime)
        {
            switch (runtime)
            {
                case "net10-desktop": return HasDesktopRuntime(10);
                case "netfx472": return FrameworkRelease() >= 461808;
                default: return true;
            }
        }

        /// <summary>Looks where the .NET host looks: the registered x64 install location, then Program Files\dotnet.</summary>
        public static bool HasDesktopRuntime(int major)
        {
            foreach (var root in DotnetRoots())
            {
                var dir = Path.Combine(root, "shared", "Microsoft.WindowsDesktop.App");
                try
                {
                    if (Directory.Exists(dir) && Directory.GetDirectories(dir, major + ".*").Any(d => File.Exists(Path.Combine(d, "PresentationFramework.dll"))))
                        return true;
                }
                catch { }
            }
            return false;
        }

        static string[] DotnetRoots()
        {
            string registered = null;
            try
            {
                using (var k = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry32).OpenSubKey(@"SOFTWARE\dotnet\Setup\InstalledVersions\x64"))
                    registered = k?.GetValue("InstallLocation") as string;
            }
            catch { }
            var pf = Environment.GetEnvironmentVariable("ProgramW6432") ?? Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
            return new[] { registered, Path.Combine(pf, "dotnet") }.Where(s => !string.IsNullOrEmpty(s)).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        }

        public static int FrameworkRelease()
        {
            try
            {
                using (var k = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64).OpenSubKey(@"SOFTWARE\Microsoft\NET Framework Setup\NDP\v4\Full"))
                    return k?.GetValue("Release") is int r ? r : 0;
            }
            catch { return 0; }
        }

        /// <summary>Downloads the .NET 10 Desktop Runtime installer. progress(received, total) — total is -1 if unknown.</summary>
        public static string Download(string tempDir, Action<long, long> progress, CancellationToken ct)
        {
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
            Directory.CreateDirectory(tempDir);
            var file = Path.Combine(tempDir, "windowsdesktop-runtime-10-win-x64.exe");
            var req = (HttpWebRequest)WebRequest.Create(DesktopRuntimeUrl);
            req.UserAgent = "Creaps-Setup/0.0.1";
            req.AllowAutoRedirect = true;
            req.Timeout = 30000;
            req.ReadWriteTimeout = 30000;
            using (ct.Register(() => req.Abort()))
            using (var resp = (HttpWebResponse)req.GetResponse())
            using (var src = resp.GetResponseStream())
            using (var dst = File.Create(file))
            {
                long total = resp.ContentLength, got = 0;
                var buf = new byte[81920];
                int n;
                var sw = Stopwatch.StartNew();
                while ((n = src.Read(buf, 0, buf.Length)) > 0)
                {
                    ct.ThrowIfCancellationRequested();
                    dst.Write(buf, 0, n);
                    got += n;
                    if (sw.ElapsedMilliseconds > 80) { progress(got, total); sw.Restart(); }
                }
                progress(got, total);
                if (total > 0 && got != total) throw new IOException("The download was cut off. Check your internet connection and try again.");
            }
            Log.Write("runtime: downloaded " + new FileInfo(file).Length + " bytes from " + DesktopRuntimeUrl);
            if (!IsSignedByMicrosoft(file))
            {
                File.Delete(file);
                throw new IOException("The downloaded .NET installer is not signed by Microsoft, so it was not run.");
            }
            return file;
        }

        /// <summary>Runs the runtime installer (Windows asks for permission once). Returns true when the runtime is present afterwards.</summary>
        public static bool Install(string file)
        {
            var psi = new ProcessStartInfo(file, "/install /quiet /norestart") { UseShellExecute = true, Verb = "runas" };
            try
            {
                using (var p = Process.Start(psi))
                {
                    p.WaitForExit();
                    Log.Write("runtime: installer exit code " + p.ExitCode);
                    // 0 ok, 3010 ok (restart later), 1638 newer version already there
                    if (p.ExitCode != 0 && p.ExitCode != 3010 && p.ExitCode != 1638) return false;
                }
            }
            catch (Win32Exception e) when (e.NativeErrorCode == 1223)
            {
                Log.Write("runtime: the user declined the permission prompt");
                throw new OperationCanceledException("The .NET installation needs your permission.");
            }
            finally { try { File.Delete(file); } catch { } }
            return HasDesktopRuntime(10);
        }

        public static bool IsSignedByMicrosoft(string file)
        {
            if (!VerifyTrust(file)) return false;
            try
            {
                var cert = new X509Certificate2(X509Certificate.CreateFromSignedFile(file));
                return cert.Subject.IndexOf("O=Microsoft Corporation", StringComparison.OrdinalIgnoreCase) >= 0;
            }
            catch { return false; }
        }

        static bool VerifyTrust(string file)
        {
            var fileInfo = new WINTRUST_FILE_INFO { cbStruct = (uint)Marshal.SizeOf(typeof(WINTRUST_FILE_INFO)), pcwszFilePath = file };
            IntPtr pFile = Marshal.AllocHGlobal(Marshal.SizeOf(fileInfo));
            try
            {
                Marshal.StructureToPtr(fileInfo, pFile, false);
                var data = new WINTRUST_DATA
                {
                    cbStruct = (uint)Marshal.SizeOf(typeof(WINTRUST_DATA)),
                    dwUIChoice = 2,            // WTD_UI_NONE
                    fdwRevocationChecks = 0,
                    dwUnionChoice = 1,         // WTD_CHOICE_FILE
                    pFile = pFile,
                    dwStateAction = 0,
                    dwProvFlags = 0x10,        // WTD_REVOCATION_CHECK_NONE
                };
                var action = new Guid("00AAC56B-CD44-11d0-8CC2-00C04FC295EE"); // WINTRUST_ACTION_GENERIC_VERIFY_V2
                int r = WinVerifyTrust(new IntPtr(-1), ref action, ref data);
                Log.Write("runtime: WinVerifyTrust = 0x" + r.ToString("X8"));
                return r == 0;
            }
            finally { Marshal.FreeHGlobal(pFile); }
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct WINTRUST_FILE_INFO { public uint cbStruct; public string pcwszFilePath; public IntPtr hFile; public IntPtr pgKnownSubject; }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct WINTRUST_DATA
        {
            public uint cbStruct; public IntPtr pPolicyCallbackData; public IntPtr pSIPClientData; public uint dwUIChoice;
            public uint fdwRevocationChecks; public uint dwUnionChoice; public IntPtr pFile; public uint dwStateAction;
            public IntPtr hWVTStateData; public IntPtr pwszURLReference; public uint dwProvFlags; public uint dwUIContext; public IntPtr pSignatureSettings;
        }

        [DllImport("wintrust.dll", CharSet = CharSet.Unicode)]
        static extern int WinVerifyTrust(IntPtr hwnd, ref Guid action, ref WINTRUST_DATA data);
    }
}
