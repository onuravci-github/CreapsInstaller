using System;
using System.IO;
using System.Threading;
using Creaps.Updates;

namespace Creaps.Setup.Engine
{
    /// <summary>
    /// Applies an update the app asked for: fetch that release from GitHub, download Setup.exe + .sha256 into a fresh
    /// temp folder, verify the hash and the package, then the normal upgrade (close the app, install, roll back on failure).
    /// </summary>
    public static class Updater
    {
        public static void Run(Package current, Env env, string dir, string repo, string version, Action<double, string> report, CancellationToken ct)
        {
            var m = current.Manifest;
            Log.Write("update: " + m.Id + " " + m.Version + " -> " + version + " from " + repo + " into " + dir);
            if (string.IsNullOrEmpty(m.UpdateRepo)) throw new SetupException(Loc.T("error.update_norepo"));
            if (!string.Equals(repo, m.UpdateRepo, StringComparison.OrdinalIgnoreCase))
                throw new SetupException(Loc.T("error.update_failed"), new InvalidDataException("Asked for " + repo + " but this app updates from " + m.UpdateRepo + "."));

            report(0.02, Loc.T("update.checking"));
            var info = UpdateCheck.CheckVersion(repo, m.Name, m.Version, version);
            Log.Write("update: release check: " + info.Status + " - " + info.Message);
            if (info.Status != UpdateStatus.Available) throw new SetupException(Loc.T(MessageFor(info.Status)), new IOException(info.Message));
            ct.ThrowIfCancellationRequested();

            string folder = Path.Combine(env.TempDir, "Creaps-Download-" + Guid.NewGuid().ToString("N").Substring(0, 8));
            Directory.CreateDirectory(folder);
            try
            {
                string ua = "Creaps-" + m.Name + "/" + m.Version;
                string shaFile = Path.Combine(folder, info.SetupName + ".sha256");
                string setupFile = Path.Combine(folder, info.SetupName);
                UpdateCheck.Download(info.ShaUrl, shaFile, ua, null, () => ct.IsCancellationRequested);
                UpdateCheck.Download(info.SetupUrl, setupFile, ua, (got, total) =>
                {
                    double f = total > 0 ? (double)got / total : 0;
                    report(0.05 + 0.5 * f, total > 0 ? Loc.F("update.downloading", Loc.Size(got), Loc.Size(total)) : Loc.T("update.checking"));
                }, () => ct.IsCancellationRequested);

                report(0.56, Loc.T("update.verifying"));
                string expected = UpdateCheck.ExpectedHash(File.ReadAllText(shaFile), info.SetupName);
                string actual = UpdateCheck.HexSha256(setupFile);
                Log.Write("update: sha256 expected " + expected + ", got " + actual);
                if (expected == null || expected != actual)
                    throw new SetupException(Loc.T("error.update_hash"), new InvalidDataException("SHA-256 mismatch for " + info.SetupName + "."));

                using (var pkg = Package.Open(setupFile))
                {
                    if (pkg == null || pkg.Manifest.Id != m.Id || UpdateCheck.CompareVersions(pkg.Manifest.Version, version) != 0)
                        throw new SetupException(Loc.T("error.update_failed"), new InvalidDataException("The downloaded setup is not " + m.Id + " " + version + "."));
                    ct.ThrowIfCancellationRequested();
                    var existing = Installer.FindExisting(env, m);
                    var opts = new InstallOptions { Dir = dir, DesktopShortcut = Installer.DefaultDesktopShortcut(existing) };
                    new Installer(pkg, env).Run(opts, (f, t) => report(0.6 + 0.4 * f, t), ct);
                }
                Log.Write("update: done");
            }
            catch (System.Net.WebException e)
            {
                Log.Write("update: download failed: " + e);
                throw new SetupException(Loc.T(e.Response == null ? "error.update_offline" : "error.update_failed"), e);
            }
            finally { Installer.TryDelete(folder); }
        }

        static string MessageFor(UpdateStatus s)
        {
            switch (s)
            {
                case UpdateStatus.NotFound: return "error.update_notfound";
                case UpdateStatus.RateLimited: return "error.update_ratelimit";
                case UpdateStatus.Offline: return "error.update_offline";
                default: return "error.update_failed";
            }
        }
    }
}
