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

        /// <summary>
        /// The signed-in user the app is installed for. Normally this process's own user. When UAC was approved with another
        /// administrator account, the elevated process runs as that account, so the launcher passes the real user's SID and
        /// folders (--user-*): that user's registry hive (HKEY_USERS\&lt;SID&gt;) and folders are used for everything per-user.
        /// </summary>
        public sealed class UserContext
        {
            public string Sid, Roaming, Local, Programs, Desktop;

            public static UserContext Current()
            {
                using (var id = System.Security.Principal.WindowsIdentity.GetCurrent())
                    return new UserContext
                    {
                        Sid = id.User?.Value,
                        Roaming = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                        Local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                        Programs = Environment.GetFolderPath(Environment.SpecialFolder.Programs),
                        Desktop = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
                    };
            }

            /// <summary>Arguments the non-elevated launcher passes to the elevated copy.</summary>
            public string[] ToArgs() => new[]
            {
                "--user-sid=" + Sid, "--user-roaming=" + Roaming, "--user-local=" + Local, "--user-programs=" + Programs, "--user-desktop=" + Desktop,
            };
        }

        public UserContext User { get; }

        /// <summary>The user's registry hive: HKEY_USERS\&lt;SID&gt; when given, otherwise HKCU.</summary>
        public RegistryKey UserHive { get; }

        public Env(string sandbox, UserContext user = null)
        {
            var current = UserContext.Current();
            User = user ?? current;
            if (string.IsNullOrEmpty(User.Roaming)) User.Roaming = current.Roaming;
            if (string.IsNullOrEmpty(User.Local)) User.Local = current.Local;
            if (string.IsNullOrEmpty(User.Programs)) User.Programs = current.Programs;
            if (string.IsNullOrEmpty(User.Desktop)) User.Desktop = current.Desktop;
            UserHive = Registry.CurrentUser;
            if (user != null && !string.IsNullOrEmpty(user.Sid))
            {
                try
                {
                    var h = Registry.Users.OpenSubKey(user.Sid, true);
                    if (h != null) UserHive = h; else Log.Write("env: hive of " + user.Sid + " is not loaded, using HKCU");
                }
                catch (Exception e) { Log.Write("env: can't open the hive of " + user.Sid + ": " + e.Message); }
            }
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

        string Local => User.Local;
        string Roaming => User.Roaming;

        static string ProgramFiles => Environment.GetEnvironmentVariable("ProgramW6432") ?? Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);

        /// <summary>Machine-wide install (since 0.0.2): C:\Program Files\Creaps\&lt;Name&gt;. Sandbox: &lt;sandbox&gt;\Programs\Creaps\&lt;Name&gt;.</summary>
        public string DefaultInstallDir(string name) =>
            IsSandbox ? Path.Combine(Sandbox, "Programs", "Creaps", name) : Path.Combine(ProgramFiles, "Creaps", name);

        /// <summary>Start menu and desktop for all users (sandbox: folders inside it).</summary>
        public string StartMenuDir => IsSandbox ? Path.Combine(Sandbox, "StartMenu") : Environment.GetFolderPath(Environment.SpecialFolder.CommonPrograms);
        public string DesktopDir => IsSandbox ? Path.Combine(Sandbox, "Desktop") : Environment.GetFolderPath(Environment.SpecialFolder.CommonDesktopDirectory);

        /// <summary>Where the uninstall entry lives: HKLM (64-bit view) for real installs, HKCU below the sandbox key for tests.</summary>
        public RegistryKey UninstallHive => IsSandbox ? UserHive : RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);

        // ---- 0.0.1 installed per user; these are its locations, cleaned up when the app moves to Program Files.
        public string LegacyInstallDir(string name) =>
            IsSandbox ? Path.Combine(Sandbox, "User", "Programs", "Creaps", name) : Path.Combine(Local, "Programs", "Creaps", name);
        public string LegacyStartMenuDir => IsSandbox ? Path.Combine(Sandbox, "User", "StartMenu") : User.Programs;
        public string LegacyDesktopDir => IsSandbox ? Path.Combine(Sandbox, "User", "Desktop") : User.Desktop;
        /// <summary>HKCU key of the per-user uninstall entry 0.0.1 wrote.</summary>
        public string LegacyUninstallKey(string id) => (IsSandbox ? SandboxRegRoot + @"\LegacyUninstall" : UninstallRoot) + "\\" + id;

        /// <summary>True when this process runs with administrator rights.</summary>
        public static bool IsElevated
        {
            get
            {
                try { using (var id = System.Security.Principal.WindowsIdentity.GetCurrent()) return new System.Security.Principal.WindowsPrincipal(id).IsInRole(System.Security.Principal.WindowsBuiltInRole.Administrator); }
                catch { return false; }
            }
        }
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
            else
            {
                path = Replace(path, "%APPDATA%", User.Roaming);
                path = Replace(path, "%LOCALAPPDATA%", User.Local);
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

        bool Prune(string key, bool recurse = true)
        {
            try
            {
                using (var k = UserHive.OpenSubKey(key))
                {
                    if (k == null) return true;
                    bool empty = k.ValueCount == 0;
                    foreach (var sub in k.GetSubKeyNames()) empty &= recurse && Prune(key + "\\" + sub);
                    if (!empty || k.SubKeyCount > 0 && !recurse) return false;
                }
                using (var k = UserHive.OpenSubKey(key)) if (k != null && (k.SubKeyCount > 0 || k.ValueCount > 0)) return false;
                UserHive.DeleteSubKey(key, false);
                return true;
            }
            catch { return false; }
        }

        public static void DeleteKeyTree(string subKey, RegistryKey hive = null)
        {
            try { (hive ?? Registry.CurrentUser).DeleteSubKeyTree(subKey, false); }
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
