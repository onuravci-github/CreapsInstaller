using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security.Principal;
using System.Text;
using Creaps.Updates;

namespace Creaps.Hub
{
    /// <summary>One verified setup to run.</summary>
    public sealed class SetupJob
    {
        public string File, Sha256;
        public bool Desktop;
        /// <summary>A new install: the setup opens its own window (install folder, shortcuts); updates run silently.</summary>
        public bool Interactive;
    }

    /// <summary>
    /// Runs several setups with one administrator prompt: the Hub starts itself elevated with --run-setups, and that copy runs
    /// each setup silently, one after another. Every setup is first copied into a folder only administrators can write to
    /// and its SHA-256 checked again there, so nothing can swap it after the Hub verified it. Progress goes to a status file:
    /// "start &lt;i&gt;" and "done &lt;i&gt; &lt;exit code&gt;" lines.
    /// </summary>
    public static class Runner
    {
        /// <summary>The signed-in user's SID and folders, passed to the setups (UAC may be approved with another account).</summary>
        public static string[] UserArgs()
        {
            using (var id = WindowsIdentity.GetCurrent())
                return new[]
                {
                    "--user-sid=" + id.User?.Value,
                    "--user-roaming=" + Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                    "--user-local=" + Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "--user-programs=" + Environment.GetFolderPath(Environment.SpecialFolder.Programs),
                    "--user-desktop=" + Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
                };
        }

        /// <summary>Starts the runner; null when the user declined the administrator prompt.</summary>
        public static Process Start(IList<SetupJob> jobs, string statusFile, string sandbox)
        {
            var args = new List<string> { "--run-setups", "--status=" + statusFile, "--lang=" + L.Lang };
            args.AddRange(UserArgs());
            if (sandbox != null) args.Add("--sandbox=" + sandbox);
            foreach (var j in jobs) args.Add("--job=" + j.File + "|" + j.Sha256 + "|" + (j.Desktop ? "1" : "0") + "|" + (j.Interactive ? "i" : "s"));
            var psi = new ProcessStartInfo(Paths.Exe, string.Join(" ", args.Select(Quote))) { UseShellExecute = true };
            // Test installs (sandbox) need no administrator rights.
            if (sandbox == null) psi.Verb = "runas";
            try { return Process.Start(psi); }
            catch (System.ComponentModel.Win32Exception e) when (e.NativeErrorCode == 1223) { Log.Write("runner: administrator prompt declined"); return null; }
        }

        /// <summary>The elevated side (CreapsHub.exe --run-setups ...). Returns 0 when every setup succeeded.</summary>
        public static int Run(string[] args)
        {
            string Arg(string k) => args.FirstOrDefault(a => a.StartsWith("--" + k + "="))?.Substring(k.Length + 3);
            string status = Arg("status"), sandbox = Arg("sandbox"), lang = Arg("lang") ?? "en";
            var userArgs = args.Where(a => a.StartsWith("--user-")).ToList();
            var jobs = args.Where(a => a.StartsWith("--job=")).Select(a => a.Substring(6).Split('|')).Where(p => p.Length == 3 || p.Length == 4).ToList();
            void Status(string s) { try { File.AppendAllText(status, s + "\n", Encoding.ASCII); } catch (Exception e) { Log.Write("runner: status: " + e.Message); } }

            string safe = sandbox != null
                ? Path.Combine(Path.GetTempPath(), "Creaps-Hub-" + Guid.NewGuid().ToString("N").Substring(0, 8))
                : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Creaps", ".hub-setup", Guid.NewGuid().ToString("N").Substring(0, 8));
            Directory.CreateDirectory(safe);
            int failures = 0;
            try
            {
                for (int i = 0; i < jobs.Count; i++)
                {
                    Status("start " + i);
                    int code;
                    try
                    {
                        string copy = Path.Combine(safe, Path.GetFileName(jobs[i][0]));
                        File.Copy(jobs[i][0], copy, true);
                        if (!string.Equals(UpdateCheck.HexSha256(copy), jobs[i][1], StringComparison.OrdinalIgnoreCase))
                        {
                            Log.Write("runner: hash mismatch for " + copy);
                            code = 91;
                        }
                        else
                        {
                            // a new install shows the setup's own window (folder, shortcuts); tests (sandbox) stay silent
                            bool interactive = jobs[i].Length > 3 && jobs[i][3] == "i" && sandbox == null;
                            var setupArgs = interactive ? new List<string> { "/lang=" + lang } : new List<string> { "/silent", "/lang=" + lang };
                            if (!interactive && jobs[i][2] == "1") setupArgs.Add("/desktop");
                            setupArgs.AddRange(userArgs);
                            if (sandbox != null) setupArgs.Add("/sandbox=" + sandbox);
                            Log.Write("runner: " + Path.GetFileName(copy) + " " + string.Join(" ", setupArgs.Where(a => !a.StartsWith("--user-"))));
                            using (var p = Process.Start(new ProcessStartInfo(copy, string.Join(" ", setupArgs.Select(Quote))) { UseShellExecute = false, CreateNoWindow = true }))
                            {
                                p.WaitForExit();
                                code = p.ExitCode;
                            }
                        }
                        try { File.Delete(copy); } catch { }
                    }
                    catch (Exception e) { Log.Write("runner: " + e); code = 90; }
                    Log.Write("runner: job " + i + " exit " + code);
                    if (code != 0) failures++;
                    Status("done " + i + " " + code);
                }
            }
            finally
            {
                try { Directory.Delete(safe, true); } catch { }
                try { var parent = Path.GetDirectoryName(safe); if (sandbox == null && !Directory.EnumerateFileSystemEntries(parent).Any()) Directory.Delete(parent); } catch { }
            }
            return failures == 0 ? 0 : 1;
        }

        public static string Quote(string a)
        {
            if (a.Length > 0 && a.IndexOfAny(new[] { ' ', '\t', '"' }) < 0) return a;
            var sb = new StringBuilder("\"");
            int slashes = 0;
            foreach (char c in a)
            {
                if (c == '\\') { slashes++; continue; }
                sb.Append('\\', c == '"' ? slashes * 2 + 1 : slashes); slashes = 0;
                sb.Append(c);
            }
            sb.Append('\\', slashes * 2).Append('"');
            return sb.ToString();
        }
    }
}
