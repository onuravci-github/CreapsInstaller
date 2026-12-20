using System;
using Creaps.Updates;
using System.ComponentModel;
using System.IO;
using System.Net;
using System.Text;
using System.Windows;
using System.Windows.Input;

namespace Creaps.Hub
{
    public abstract class Notify : INotifyPropertyChanged
    {
        public event PropertyChangedEventHandler PropertyChanged;
        protected void Raise(string n) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(n));
        public void RaiseAll() => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(null));
        /// <summary>Runs on the UI thread (now if already there).</summary>
        public static void Ui(Action a)
        {
            var d = Application.Current?.Dispatcher;
            if (d == null || d.CheckAccess()) a(); else d.BeginInvoke(a);
        }
    }

    public sealed class Command : ICommand
    {
        readonly Action<object> run; readonly Func<bool> can;
        public Command(Action<object> run, Func<bool> can = null) { this.run = run; this.can = can; }
        public event EventHandler CanExecuteChanged { add => CommandManager.RequerySuggested += value; remove => CommandManager.RequerySuggested -= value; }
        public bool CanExecute(object p) => can == null || can();
        public void Execute(object p) => run(p);
    }

    /// <summary>%LOCALAPPDATA%\Creaps\Hub: log, cached catalog, release info, images and downloads.</summary>
    public static class Paths
    {
        public static readonly string DefaultRoot = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Creaps", "Hub");
        public static string Root = DefaultRoot;
        public static string Cache => Dir(Path.Combine(Root, "cache"));
        public static string Images => Dir(Path.Combine(Root, "cache", "img"));
        public static string Downloads => Dir(Path.Combine(Root, "downloads"));
        public static string Dir(string d) { Directory.CreateDirectory(d); return d; }
        public static string Exe => System.Diagnostics.Process.GetCurrentProcess().MainModule.FileName;
    }

    public static class Log
    {
        static readonly object gate = new object();
        public static void Write(string s)
        {
            try
            {
                lock (gate)
                {
                    var f = Path.Combine(Paths.Dir(Paths.Root), "hub.log");
                    if (File.Exists(f) && new FileInfo(f).Length > 1024 * 1024) File.Delete(f);
                    File.AppendAllText(f, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff") + " [" + System.Diagnostics.Process.GetCurrentProcess().Id + "] " + s + "\r\n", Encoding.UTF8);
                }
            }
            catch { }
        }
    }

    /// <summary>Plain HTTPS GETs (catalog, the Hub's own release). Sends nothing but the request and a generic User-Agent.</summary>
    public static class Net
    {
        public static string UserAgent => "Creaps-Hub/" + HubInfo.Version;

        static Net() { ServicePointManager.SecurityProtocol |= (SecurityProtocolType)3072; }

        /// <summary>The body, or null with the HTTP status (0 = no connection).</summary>
        /// <summary>
        /// The latest release's tag (e.g. "v0.0.7") from github.com/&lt;repo&gt;/releases/latest, which redirects to the tag page.
        /// Unlike the API it has no 60-per-hour limit, so it is the fallback when the API says "rate limit". Null if unknown.
        /// </summary>
        public static string LatestTag(string repo)
        {
            try
            {
                var r = (HttpWebRequest)WebRequest.Create(UpdateCheck.DownloadBase.TrimEnd('/') + "/" + repo + "/releases/latest");
                r.UserAgent = UserAgent; r.Method = "HEAD"; r.AllowAutoRedirect = false; r.Timeout = 15000;
                using (var resp = (HttpWebResponse)r.GetResponse())
                {
                    var loc = resp.Headers["Location"] ?? "";
                    int i = loc.LastIndexOf("/tag/", StringComparison.Ordinal);
                    return i < 0 ? null : Uri.UnescapeDataString(loc.Substring(i + 5)).Trim('/');
                }
            }
            catch (Exception e) { Log.Write("net: latest tag " + repo + " -> " + e.Message); return null; }
        }

        public static string Get(string url, out int status, int timeoutMs = 15000)
        {
            status = 0;
            try
            {
                var r = (HttpWebRequest)WebRequest.Create(url);
                r.UserAgent = UserAgent; r.Accept = "application/vnd.github+json, application/json, */*";
                r.Timeout = r.ReadWriteTimeout = timeoutMs;
                r.AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate;
                using (var resp = (HttpWebResponse)r.GetResponse())
                using (var sr = new StreamReader(resp.GetResponseStream(), Encoding.UTF8))
                {
                    status = (int)resp.StatusCode;
                    return sr.ReadToEnd();
                }
            }
            catch (WebException e)
            {
                if (e.Response is HttpWebResponse hr) status = (int)hr.StatusCode;
                Log.Write("net: " + url + " -> " + (status == 0 ? e.Status.ToString() : status.ToString()));
                return null;
            }
            catch (Exception e) { Log.Write("net: " + url + " -> " + e.Message); return null; }
        }
    }

    public static class HubInfo
    {
        public static string Version
        {
            get { var v = typeof(HubInfo).Assembly.GetName().Version; return v.Major + "." + v.Minor + "." + v.Build; }
        }
    }
}
