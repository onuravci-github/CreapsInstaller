using System;
using System.Collections.Generic;

namespace Creaps.Setup
{
    /// <summary>
    /// Command line. Switches may start with "/" or "--":
    ///   /silent            no window; exit code 0 = done, 1 = failed, 2 = cancelled
    ///   /dir=PATH          install folder (default %LOCALAPPDATA%\Programs\Creaps\&lt;Name&gt;)
    ///   /desktop, /nodesktop   desktop shortcut on/off (default: on for a new install, the earlier choice on an update)
    ///   /lang=en|tr        language (default: Windows display language)
    ///   /sandbox=PATH      tests: install folder, shortcuts, data folders and registry are redirected under PATH / HKCU\Software\Creaps\InstallerTest
    ///   --update --repo OWNER/REPO --version V [--relaunch]
    ///                      used by the installed CreapsSetup.exe: download that release from GitHub, verify it, update, restart the app
    ///   --uninstall        remove the app (used by the uninstall entry); with /silent add /deletedata to delete user data too
    /// </summary>
    public sealed class Args
    {
        public bool Silent, Uninstall, Update, Relaunch, FromTemp, Desktop, NoDesktop, DeleteData;
        public string Dir, Lang, Sandbox, Repo, Version;
        /// <summary>The real user (passed by the non-elevated launcher), or null.</summary>
        public Engine.Env.UserContext User;
        public readonly Dictionary<string, string> All = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        public string[] Raw;

        public static Args Parse(string[] argv)
        {
            var a = new Args { Raw = argv };
            for (int n = 0; n < argv.Length; n++)
            {
                var arg = argv[n];
                string s = arg.StartsWith("--") ? arg.Substring(2) : arg.StartsWith("/") || arg.StartsWith("-") ? arg.Substring(1) : arg;
                string key = s, val = null;
                int eq = s.IndexOf('=');
                if (eq > 0) { key = s.Substring(0, eq); val = s.Substring(eq + 1).Trim('"'); }
                // "--repo owner/repo" and "--version 0.0.2" may also come as two arguments.
                else if ((key == "repo" || key == "version") && n + 1 < argv.Length) val = argv[++n];
                a.All[key] = val ?? "";
                switch (key.ToLowerInvariant())
                {
                    case "silent": case "verysilent": case "s": case "q": a.Silent = true; break;
                    case "uninstall": a.Uninstall = true; break;
                    case "update": a.Update = true; break;
                    case "relaunch": a.Relaunch = true; break;
                    case "repo": a.Repo = val; break;
                    case "version": a.Version = val; break;
                    case "user-sid": (a.User = a.User ?? new Engine.Env.UserContext()).Sid = val; break;
                    case "user-roaming": (a.User = a.User ?? new Engine.Env.UserContext()).Roaming = val; break;
                    case "user-local": (a.User = a.User ?? new Engine.Env.UserContext()).Local = val; break;
                    case "user-programs": (a.User = a.User ?? new Engine.Env.UserContext()).Programs = val; break;
                    case "user-desktop": (a.User = a.User ?? new Engine.Env.UserContext()).Desktop = val; break;
                    case "from-temp": a.FromTemp = true; break;
                    case "desktop": a.Desktop = true; break;
                    case "nodesktop": a.NoDesktop = true; break;
                    case "deletedata": a.DeleteData = true; break;
                    case "dir": a.Dir = val; break;
                    case "lang": a.Lang = val; break;
                    case "sandbox": a.Sandbox = val; break;
                }
            }
            return a;
        }
    }
}
