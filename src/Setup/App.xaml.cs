using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows;
using Creaps.Setup.Engine;
using Creaps.Setup.Ui;

namespace Creaps.Setup
{
    public partial class App : Application
    {
        protected override void OnStartup(StartupEventArgs e)
        {
            base.OnStartup(e);
            int code;
            silent = Array.Exists(e.Args, x => x.Equals("/silent", StringComparison.OrdinalIgnoreCase) || x.Equals("--silent", StringComparison.OrdinalIgnoreCase));
            Log.Open(Path.Combine(Path.GetTempPath(), "Creaps", "setup.log"));
            // Nothing may ever reach the user as a raw Windows exception dialog.
            DispatcherUnhandledException += (s, ev) => { ev.Handled = true; Fatal(ev.Exception); };
            AppDomain.CurrentDomain.UnhandledException += (s, ev) => Log.Write("fatal (background thread): " + ev.ExceptionObject);
            System.Threading.Tasks.TaskScheduler.UnobservedTaskException += (s, ev) => { ev.SetObserved(); Log.Write("unobserved task error: " + ev.Exception); };
            var args = Args.Parse(e.Args);
            // On exit: delete this temp copy (uninstall/update) and any folder that was still in use.
            Exit += (s, ev) => { try { Uninstaller.ScheduleCleanup(deleteSelfOnExit); } catch { } };
            try { code = Start(args); }
            catch (Exception ex)
            {
                Fatal(ex);
                code = silent ? 1 : -1;
            }
            if (code >= 0) Shutdown(code);
        }

        bool silent;
        bool deleteSelfOnExit;
        SetupModel model;

        /// <summary>Any unexpected error: logged; silent → exit code 1; otherwise the branded error screen (or error window before the main window exists).</summary>
        void Fatal(Exception ex)
        {
            ex = SetupModel.Unwrap(ex);
            Log.Write("fatal: " + ex);
            if (silent) { Shutdown(1); return; }
            try
            {
                if (model != null && MainWindow is Ui.MainWindow && MainWindow.IsVisible) { model.ShowError(ex, canRetry: false); return; }
                if (updateModel != null && MainWindow is UpdateWindow && MainWindow.IsVisible) { updateModel.ShowError(ex); return; }
                ShowStartupError(Loc.T("error.start_title"), ex is InvalidDataException ? Loc.T("error.damaged") : Loc.T("error.unexpected"), ex.ToString());
            }
            catch (Exception again) { Log.Write("fatal: error screen failed too: " + again); Shutdown(1); }
        }

        void ShowStartupError(string title, string message, string details)
        {
            var old = MainWindow;
            var w = new ErrorWindow(title, message, details);
            MainWindow = w;
            w.Closed += (s, e) => Shutdown(1);
            w.Show();
            if (old != null && old != w) old.Hide();
        }

        /// <summary>Returns an exit code, or -1 when a window is now running the show.</summary>
        int Start(Args a)
        {
            Loc.SetLanguage(string.IsNullOrEmpty(a.Lang) ? Loc.SystemLanguage() : a.Lang);
            bool handled = false; int testCode = 0;
            OnTestStartup(a, ref handled, ref testCode);
            if (handled) return testCode;

            string exe = Process.GetCurrentProcess().MainModule.FileName;
            var pkg = Package.Open(exe);
            if (pkg == null)
            {
                Log.Write("start: no payload in " + exe);
                if (a.Silent) return 1;
                ShowStartupError("Creaps Setup", Loc.T("error.nopayload"), null);
                return -1;
            }
            var env = new Env(a.Sandbox, a.User);
            Log.Open(Path.Combine(env.TempDir, "Creaps", pkg.Manifest.Name + "-setup.log"));
            Log.Write("start: " + string.Join(" ", a.Raw) + " | " + pkg.Manifest.Id + " " + pkg.Manifest.Version + " | lang " + Loc.Lang);

            // Installing into Program Files and HKLM needs administrator rights: ask once (UAC) and continue elevated.
            // Sandbox tests never elevate.
#if LOCAL_TESTS
            // Test: would this start ask for administrator rights? (install, --update and --uninstall all must)
            var wouldElevate = a.Raw.FirstOrDefault(x => x.StartsWith("--test-would-elevate="));
            if (wouldElevate != null) { File.WriteAllText(wouldElevate.Substring(21), (!env.IsSandbox && !Env.IsElevated).ToString()); return 0; }
#endif
            if (!env.IsSandbox && !Env.IsElevated) return Elevate(a, pkg, exe);

            if (a.Uninstall) return StartUninstall(a, pkg, env, exe);
            if (a.Update) return StartUpdate(a, pkg, env, exe);

            if (a.Silent)
            {
                var existing = Installer.FindExisting(env, pkg.Manifest);
                var legacy = existing == null ? Installer.FindLegacy(env, pkg.Manifest) : null;
                var dir = a.Dir ?? Installer.DefaultDir(env, pkg.Manifest, existing, legacy);
                bool desktop = a.Desktop || (!a.NoDesktop && Installer.DefaultDesktopShortcut(existing ?? legacy));
                return RunSilently(() => new Installer(pkg, env).Run(new InstallOptions { Dir = dir, DesktopShortcut = desktop, FailAt = TestFailAt(a) }, (f, t) => { }, CancellationToken.None));
            }

            var model = new SetupModel(pkg, env, false, null);
            if (a.Desktop) model.DesktopShortcut = true;
            if (a.NoDesktop) model.DesktopShortcut = false;
            if (!string.IsNullOrEmpty(a.Dir)) model.InstallDir = Path.GetFullPath(a.Dir);
            ShowWindow(model, a);
            return -1;
        }

        int StartUninstall(Args a, Package pkg, Env env, string exe)
        {
            string dir = a.Dir ?? Path.GetDirectoryName(exe);
            if (!a.FromTemp)
            {
                // Run from a temp copy so the install folder (and this exe) can be deleted.
                string tmp = Path.Combine(env.TempDir, "Creaps-Uninstall-" + Guid.NewGuid().ToString("N").Substring(0, 8));
                Directory.CreateDirectory(tmp);
                string copy = Path.Combine(tmp, Installer.SetupExeName);
                File.Copy(exe, copy);
                var args = string.Join(" ", a.Raw.Where(x => !x.StartsWith("/dir=", StringComparison.OrdinalIgnoreCase) && !x.StartsWith("--dir=", StringComparison.OrdinalIgnoreCase)).Select(Quote))
                           + " --from-temp " + Quote("/dir=" + dir);
                Log.Write("uninstall: relaunching from " + copy);
                pkg.Dispose();
                using (var p = Process.Start(new ProcessStartInfo(copy, args) { UseShellExecute = false, WorkingDirectory = tmp }))
                {
                    if (!a.Silent) return 0;
                    p.WaitForExit();
                    return p.ExitCode;
                }
            }

            deleteSelfOnExit = true;
            if (a.Silent)
                return RunSilently(() => new Uninstaller(pkg, env).Run(dir, a.DeleteData, (f, t) => { }, CancellationToken.None));

            var model = new SetupModel(pkg, env, true, dir);
            ShowWindow(model, a);
            return -1;
        }

        int StartUpdate(Args a, Package pkg, Env env, string exe)
        {
#if LOCAL_TESTS || TEST_HOOKS
            // Tests point the update check at a local fake GitHub server (test builds only: "Build.cmd test").
            var api = Environment.GetEnvironmentVariable("CREAPS_GITHUB_API");
            if (!string.IsNullOrEmpty(api)) { Creaps.Updates.UpdateCheck.ApiBase = api; Creaps.Updates.UpdateCheck.DownloadBase = api; }
#endif
            string dir = a.Dir ?? Path.GetDirectoryName(exe);
            if (string.IsNullOrEmpty(a.Repo) || string.IsNullOrEmpty(a.Version))
            {
                Log.Write("update: --repo and --version are required");
                return 1;
            }
            if (!a.FromTemp)
            {
                // This CreapsSetup.exe is part of the install that gets replaced: run the update from a temp copy.
                string tmp = Path.Combine(env.TempDir, "Creaps-Update-" + Guid.NewGuid().ToString("N").Substring(0, 8));
                Directory.CreateDirectory(tmp);
                string copy = Path.Combine(tmp, Installer.SetupExeName);
                File.Copy(exe, copy);
                var args = string.Join(" ", a.Raw.Select(Quote)) + " --from-temp " + Quote("/dir=" + dir);
                Log.Write("update: relaunching from " + copy);
                pkg.Dispose();
                using (var p = Process.Start(new ProcessStartInfo(copy, args) { UseShellExecute = false, WorkingDirectory = tmp }))
                {
                    if (!a.Silent) return 0;
                    p.WaitForExit();
                    return p.ExitCode;
                }
            }

            deleteSelfOnExit = true;
            if (a.Silent)
            {
                int code = RunSilently(() => Updater.Run(pkg, env, dir, a.Repo, a.Version, (f, t) => { }, CancellationToken.None));
                if (code == 0 && a.Relaunch) RelaunchApp(pkg.Manifest, env, dir);
                return code;
            }
            var model = new UpdateModel(pkg, env, dir, a.Repo, a.Version, a.Relaunch);
            updateModel = model;
            var w = new UpdateWindow(model);
            MainWindow = w;
            w.Show();
            model.Start();
            return -1;
        }

        UpdateModel updateModel;

        /// <summary>Starts this exe again with administrator rights (UAC prompt). Declined: exit code 2, nothing changed.</summary>
        int Elevate(Args a, Package pkg, string exe)
        {
            pkg.Dispose();
            // Tell the elevated copy who the user is: UAC may have been approved with another administrator account.
            var userArgs = a.User == null ? Env.UserContext.Current().ToArgs() : new string[0];
            var psi = new ProcessStartInfo(exe, string.Join(" ", a.Raw.Concat(userArgs).Select(Quote)))
            {
                UseShellExecute = true, Verb = "runas", WorkingDirectory = Path.GetDirectoryName(exe),
            };
            try
            {
                Log.Write("start: asking for administrator rights");
                using (var p = Process.Start(psi))
                {
                    if (!a.Silent) return 0;
                    p.WaitForExit();
                    return p.ExitCode;
                }
            }
            catch (System.ComponentModel.Win32Exception e) when (e.NativeErrorCode == 1223)
            {
                Log.Write("start: the user declined the administrator prompt");
                return 2;
            }
        }

        static void RelaunchApp(Manifest m, Env env, string dir)
        {
            try
            {
                UserLaunch.Start(Path.Combine(dir, m.Exe), null, env);   // as the normal user
                Log.Write("update: relaunched " + m.Exe);
            }
            catch (Exception e) { Log.Write("update: relaunch failed: " + e.Message); }
        }

        void ShowWindow(SetupModel m, Args a)
        {
            model = m;
            var w = new MainWindow(m);
            MainWindow = w;
            w.Show();
        }

        static int RunSilently(Action work)
        {
            try { work(); return 0; }
            catch (OperationCanceledException) { return 2; }
            catch (Exception ex) { Log.Write("silent: failed: " + ex); return 1; }
        }

        static string Quote(string s) => s.IndexOf(' ') >= 0 && !s.StartsWith("\"") ? "\"" + s + "\"" : s;

        static string TestFailAt(Args a)
        {
#if LOCAL_TESTS
            string v; return a.All.TryGetValue("failat", out v) ? v : null;
#else
            return null;
#endif
        }

        /// <summary>Implemented only in local test builds (Tests\Setup): screenshot and automated UI test modes.</summary>
        partial void OnTestStartup(Args a, ref bool handled, ref int exitCode);
    }
}
