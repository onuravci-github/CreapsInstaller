using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Creaps.Updates;
#if MAC
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using ImageSource = Avalonia.Media.IImage;
#else
using System.Windows.Media;
using System.Windows.Media.Imaging;
#endif

namespace Creaps.Hub
{
    /// <summary>A screenshot from the app's repository: a small copy for the strip, the full one for the lightbox. Cached on disk.</summary>
    public sealed class Screenshot : Notify
    {
        public string Url { get; }
        ImageSource thumb, full; bool thumbRequested, fullRequested, failed;
        public Screenshot(string url) { Url = url; }

        public ImageSource Thumb { get { if (!thumbRequested) { thumbRequested = true; Images.Load(Url, 560, i => { thumb = i; failed = i == null; Raise(nameof(Thumb)); Raise(nameof(Failed)); }); } return thumb; } }
        public ImageSource Full { get { if (!fullRequested) { fullRequested = true; Images.Load(Url, 0, i => { full = i; Raise(nameof(Full)); }); } return full; } }
        public bool Failed => failed;
    }

    public static class Images
    {
        static readonly SemaphoreSlim slots = new SemaphoreSlim(3);

        /// <summary>Loads the image (from the disk cache, else downloads it first) and calls back on the UI thread; null on failure.</summary>
        public static void Load(string url, int decodeWidth, Action<ImageSource> done)
        {
            Task.Run(async () =>
            {
                ImageSource img = null;
                try
                {
                    string file = Path.Combine(Paths.Images, Hash(url) + Path.GetExtension(new Uri(url).AbsolutePath));
                    if (!File.Exists(file))
                    {
                        await slots.WaitAsync();
                        try
                        {
                            if (!File.Exists(file))
                            {
                                string tmp = file + "." + Guid.NewGuid().ToString("N").Substring(0, 6) + ".part";
                                UpdateCheck.Download(url, tmp, Net.UserAgent, null, () => false);
                                if (File.Exists(file)) File.Delete(tmp); else File.Move(tmp, file);
                            }
                        }
                        finally { slots.Release(); }
                    }
                    img = Decode(file, decodeWidth);
                }
                catch (Exception e) { Log.Write("image: " + url + ": " + e.Message); }
                Notify.Ui(() => done(img));
            });
        }

#if MAC
        static ImageSource Decode(string file, int width)
        {
            using (var fs = File.OpenRead(file))
                return width > 0 ? Bitmap.DecodeToWidth(fs, width) : new Bitmap(fs);
        }

        /// <summary>Images built into the Hub (icons, posters).</summary>
        public static ImageSource Resource(string file)
        {
            try { using (var s = AssetLoader.Open(new Uri("avares://CreapsHub/Assets/" + file))) return new Bitmap(s); }
            catch { return null; }
        }
#else
        static ImageSource Decode(string file, int width)
        {
            var b = new BitmapImage();
            using (var fs = File.OpenRead(file))
            {
                b.BeginInit();
                b.CacheOption = BitmapCacheOption.OnLoad;
                b.StreamSource = fs;
                if (width > 0) b.DecodePixelWidth = width;
                b.EndInit();
            }
            b.Freeze();
            return b;
        }

        /// <summary>Images built into the Hub (icons, posters).</summary>
        public static ImageSource Resource(string file)
        {
            try
            {
                var b = new BitmapImage();
                b.BeginInit(); b.UriSource = new Uri("pack://application:,,,/Assets/" + file); b.CacheOption = BitmapCacheOption.OnLoad; b.EndInit(); b.Freeze();
                return b;
            }
            catch { return null; }
        }
#endif

        static string Hash(string s)
        {
            using (var sha = SHA1.Create())
                return BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(s))).Replace("-", "").Substring(0, 20).ToLowerInvariant();
        }
    }
}
