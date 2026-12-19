using System;
using System.IO;
using System.Text;
using Microsoft.Win32;

namespace Creaps.Setup.Engine
{
    /// <summary>
    /// Where things go. Normally the real per-user locations; with /sandbox=&lt;folder&gt; everything (install folder, Start menu,
    /// desktop, data folders, registry) is redirected so tests never touch the user's real installs, shortcuts or registry.
    /// </summary>
    public sealed class Env
    {
        /// <summary>All sandbox registry keys live below this key (never anywhere else).</summary>
        public const string SandboxRegBase = @"Software\Creaps\InstallerTest";

        /// <summary>
        /// This sandbox's own registry key. Default: SandboxRegBase\&lt;hash of the sandbox folder&gt;, so parallel test runs with
        /// different sandbox folders never touch each other, while all processes of one test (install, update, uninstall) agree.
        /// CREAPS_SANDBOX_KEY sets it explicitly; it must be below SandboxRegBase.
        /// </summary>
        public string SandboxRegRoot { get; }
        const string UninstallRoot = @"Software\Microsoft\Windows\CurrentVersion\Uninstall";
        const string RunRoot = @"Software\Microsoft\Windows\CurrentVersion\Run";

        public string Sandbox { get; }
        public bool IsSandbox => Sandbox != null;

        public Env(string sandbox)
        {
            Sandbox = string.IsNullOrEmpty(sandbox) ? null : Path.GetFullPath(sandbox).TrimEnd('\\');
            if (!IsSandbox) return;
            Directory.CreateDirectory(Sandbox);
            var key = (Environment.GetEnvironmentVariable("CREAPS_SANDBOX_KEY") ?? "").Trim().Trim('\\');
            if (key.StartsWith(@"HKCU\", StringComparison.OrdinalIgnoreCase)) key = key.Substring(5);
            if (key.Length > 0)
            {
                if (!key.StartsWith(SandboxRegBase + "\\", StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("CREAPS_SANDBOX_KEY must be below HKCU\\" + SandboxRegBase + ".");
                SandboxRegRoot = key;
            }
            else
            {
                using (var sha = System.Security.Cryptography.SHA1.Create())
                {
                    var h = sha.ComputeHash(Encoding.UTF8.GetBytes(Sandbox.ToLowerInvariant()));
                    SandboxRegRoot = SandboxRegBase + "\\" + BitConverter.ToString(h, 0, 6).Replace("-", "").ToLowerInvariant();
                }
            }
        }

        static string Local => Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        static string Roaming => Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);

        public string DefaultInstallDir(string name) =>
            IsSandbox ? Path.Combine(Sandbox, "Programs", "Creaps", name) : Path.Combine(Local, "Programs", "Creaps", name);

        public string StartMenuDir => IsSandbox ? Path.Combine(Sandbox, "StartMenu") : Environment.GetFolderPath(Environment.SpecialFolder.Programs);
        public string DesktopDir => IsSandbox ? Path.Combine(Sandbox, "Desktop") : Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
        public string TempDir => IsSandbox ? Path.Combine(Sandbox, "Temp") : Path.GetTempPath();

        public string UninstallKey(string id) => (IsSandbox ? SandboxRegRoot + @"\Uninstall" : UninstallRoot) + "\\" + id;
        public string RunKey => IsSandbox ? SandboxRegRoot + @"\Run" : RunRoot;

        /// <summary>Data folder from the manifest, environment variables expanded (sandboxed: %APPDATA%/%LOCALAPPDATA% point inside the sandbox).</summary>
        public string ExpandFolder(string path)
        {
            if (IsSandbox)
            {
                path = Replace(path, "%APPDATA%", Path.Combine(Sandbox, "AppData", "Roaming"));
                path = Replace(path, "%LOCALAPPDATA%", Path.Combine(Sandbox, "AppData", "Local"));
            }
            return Path.GetFullPath(Environment.ExpandEnvironmentVariables(path));
        }

        /// <summary>
        /// Maps "HKCU\Software\..." from the manifest to a subkey of HKEY_CURRENT_USER (sandboxed under SandboxRegRoot\Root).
        /// Only HKCU is allowed: the installer runs without admin rights.
        /// </summary>
        public string MapUserKey(string full)
        {
            string p = full.Trim();
            foreach (var prefix in new[] { @"HKEY_CURRENT_USER\", @"HKCU\" })
                if (p.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) { p = p.Substring(prefix.Length); goto ok; }
            throw new InvalidDataException("Only HKCU registry keys can be listed in the manifest: " + full);
        ok:
            p = p.Trim('\\');
            // Refuse anything that would wipe a big shared key.
            int depth = p.Split('\\').Length;
            if (depth < 3) throw new InvalidDataException("Registry key is too broad to delete: " + full);
            return IsSandbox ? SandboxRegRoot + @"\Root\" + p : p;
        }

        public string SandboxEnvDataDir => IsSandbox ? Path.Combine(Sandbox, "AppData", "CreapsData") : null;

        static string Replace(string s, string what, string with)
        {
            int i = s.IndexOf(what, StringComparison.OrdinalIgnoreCase);
            return i < 0 ? s : s.Substring(0, i) + with + s.Substring(i + what.Length);
        }

        /// <summary>Sandbox only: removes this sandbox's registry keys that are now empty (and the shared test keys if nothing else is in them).</summary>
        public void PruneEmptySandboxKeys()
        {
            if (!IsSandbox) return;
            Prune(SandboxRegRoot);
            foreach (var k in new[] { SandboxRegBase, @"Software\Creaps" }) Prune(k, recurse: false);
        }

        static bool Prune(string key, bool recurse = true)
        {
            try
            {
                using (var k = Registry.CurrentUser.OpenSubKey(key))
                {
                    if (k == null) return true;
                    bool empty = k.ValueCount == 0;
                    foreach (var sub in k.GetSubKeyNames()) empty &= recurse && Prune(key + "\\" + sub);
                    if (!empty || k.SubKeyCount > 0 && !recurse) return false;
                }
                using (var k = Registry.CurrentUser.OpenSubKey(key)) if (k != null && (k.SubKeyCount > 0 || k.ValueCount > 0)) return false;
                Registry.CurrentUser.DeleteSubKey(key, false);
                return true;
            }
            catch { return false; }
        }

        public static void DeleteKeyTree(string subKey)
        {
            try { Registry.CurrentUser.DeleteSubKeyTree(subKey, false); }
            catch (Exception e) { Log.Write("registry: could not delete " + subKey + ": " + e.Message); }
        }
    }

    public static class Log
    {
        static readonly object gate = new object();
        public static string File { get; private set; }

        public static void Open(string path)
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                File = path;
                System.IO.File.AppendAllText(path, Environment.NewLine + "==== " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + " ====" + Environment.NewLine, Encoding.UTF8);
            }
            catch { File = null; }
        }

        public static void Write(string line)
        {
            lock (gate)
            {
                try
                {
                    if (File != null) System.IO.File.AppendAllText(File, DateTime.Now.ToString("HH:mm:ss.fff ") + line + Environment.NewLine, Encoding.UTF8);
                }
                catch { }
            }
        }
    }
}
