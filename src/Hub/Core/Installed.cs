using System;
using System.IO;
using Microsoft.Win32;
using Creaps.Updates;

namespace Creaps.Hub
{
    /// <summary>What is installed, read from the uninstall entry the Creaps installer writes (Creaps.&lt;Name&gt;).</summary>
    public sealed class InstalledInfo
    {
        public string Version, Dir, Exe;
        /// <summary>An old per-user install (0.0.1, HKCU): the next update moves it to the machine-wide install.</summary>
        public bool PerUser;

        const string Key = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\";

        /// <summary>Tests: the setups' sandbox registry key (HKCU\&lt;key&gt;\Uninstall and \LegacyUninstall) instead of the real entries.</summary>
        public static string SandboxKey;

        public static InstalledInfo Find(string id)
        {
            if (SandboxKey != null)
                return Read(Registry.CurrentUser, SandboxKey + @"\Uninstall\" + id, false) ?? Read(Registry.CurrentUser, SandboxKey + @"\LegacyUninstall\" + id, true);
            using (var m64 = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64))
            using (var m32 = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry32))
                return Read(m64, Key + id, false) ?? Read(m32, Key + id, false) ?? Read(Registry.CurrentUser, Key + id, true);
        }

        static InstalledInfo Read(RegistryKey hive, string path, bool perUser)
        {
            try
            {
                using (var k = hive.OpenSubKey(path))
                {
                    if (k == null) return null;
                    var i = new InstalledInfo { Version = k.GetValue("DisplayVersion") as string, Dir = (k.GetValue("InstallLocation") as string)?.TrimEnd('\\'), PerUser = perUser };
                    if (string.IsNullOrEmpty(i.Version) || string.IsNullOrEmpty(i.Dir) || !Directory.Exists(i.Dir)) return null;
                    // The app's exe: from CreapsSetup.json next to it, else the entry's icon.
                    var app = UpdateCheck.FindInstalled(i.Dir);
                    if (app != null && !string.IsNullOrEmpty(app.Exe)) i.Exe = Path.Combine(i.Dir, app.Exe);
                    if (i.Exe == null || !File.Exists(i.Exe))
                    {
                        var icon = (k.GetValue("DisplayIcon") as string ?? "").Trim('"');
                        int comma = icon.LastIndexOf(',');
                        if (comma > 2) icon = icon.Substring(0, comma).Trim('"');
                        i.Exe = File.Exists(icon) && icon.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) && !icon.EndsWith("CreapsSetup.exe", StringComparison.OrdinalIgnoreCase) ? icon : null;
                    }
                    return i;
                }
            }
            catch (Exception e) { Log.Write("installed: " + path + ": " + e.Message); return null; }
        }

        public string SetupExe => Path.Combine(Dir, "CreapsSetup.exe");
    }
}
