using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using Creaps.Setup;

namespace Creaps.Pack
{
    static class Program
    {
        const string Usage =
@"creaps-pack - builds a Creaps Setup.exe

Usage:
  creaps-pack <manifest.json> [--source <folder>] [--out <file or folder>] [--stub <CreapsSetup.exe>]

  manifest.json   the app's manifest (see docs/INTEGRATION.md)
  --source        the app's publish folder (default: the manifest's ""source"", relative to the manifest)
  --out           output file, or a folder for <Name>-<version>-Setup.exe (default: Dist next to the manifest)
  --stub          use this installer stub instead of the one built into creaps-pack

Exit code 0 on success.";

        static readonly string[] DefaultExclude = { "*.pdb", "*.log", "*.old", "*.old.exe", "*.vshost.*" };

        static int Main(string[] argv)
        {
            try
            {
                if (argv.Length == 0 || argv.Contains("-h") || argv.Contains("--help") || argv.Contains("/?")) { Console.WriteLine(Usage); return argv.Length == 0 ? 1 : 0; }
                string manifestPath = null, source = null, outPath = null, stubPath = null;
                for (int i = 0; i < argv.Length; i++)
                {
                    switch (argv[i])
                    {
                        case "--source": source = argv[++i]; break;
                        case "--out": outPath = argv[++i]; break;
                        case "--stub": stubPath = argv[++i]; break;
                        default:
                            if (argv[i].StartsWith("-")) throw new ArgumentException("Unknown option: " + argv[i]);
                            manifestPath = argv[i]; break;
                    }
                }
                if (manifestPath == null) throw new ArgumentException("No manifest.json given.");
                return Pack(Path.GetFullPath(manifestPath), source, outPath, stubPath);
            }
            catch (Exception e)
            {
                Console.Error.WriteLine("ERROR: " + e.Message);
                return 1;
            }
        }

        static int Pack(string manifestPath, string source, string outPath, string stubPath)
        {
            var sw = Stopwatch.StartNew();
            string baseDir = Path.GetDirectoryName(manifestPath);
            var m = Manifest.Parse(File.ReadAllText(manifestPath, Encoding.UTF8));

            source = Path.GetFullPath(Path.Combine(baseDir, source ?? m.Source ?? throw new ArgumentException("No source folder: give --source or set \"source\" in the manifest.")));
            if (!Directory.Exists(source)) throw new DirectoryNotFoundException("Source folder not found: " + source);
            if (!File.Exists(Path.Combine(source, m.Exe))) throw new FileNotFoundException("The app's exe is not in the source folder: " + Path.Combine(source, m.Exe));
            if (string.IsNullOrEmpty(m.Icon)) throw new ArgumentException("manifest: 'icon' is missing.");
            string iconPath = Path.GetFullPath(Path.Combine(baseDir, m.Icon));
            byte[] icon = File.ReadAllBytes(iconPath);
            var iconImages = IconFile.Parse(icon);

            var exclude = DefaultExclude.Concat(m.Exclude ?? new List<string>()).Select(Glob).ToList();
            // relative path in the install folder -> full source path
            var map = new SortedDictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            void Add(string folder, string target)
            {
                foreach (var f in Directory.GetFiles(folder, "*", SearchOption.AllDirectories))
                {
                    string r = f.Substring(folder.Length).TrimStart('\\');
                    if (exclude.Any(rx => rx.IsMatch(r.Replace('\\', '/')) || rx.IsMatch(Path.GetFileName(r)))) continue;
                    string dest = string.IsNullOrEmpty(target) ? r : Path.Combine(target.Replace('/', '\\').Trim('\\'), r);
                    if (map.ContainsKey(dest)) throw new ArgumentException("Two files would install to the same place: " + dest);
                    map[dest] = f;
                }
            }
            Add(source, null);
            foreach (var inc in m.Includes ?? new List<Manifest.Include>())
            {
                var dir = Path.GetFullPath(Path.Combine(baseDir, inc.Source ?? ""));
                if (!Directory.Exists(dir)) throw new DirectoryNotFoundException("Included folder not found: " + dir);
                Add(dir, inc.Target);
            }
            var files = map.Keys.ToList();
            if (files.Any(r => r.Equals("CreapsSetup.exe", StringComparison.OrdinalIgnoreCase) || r.Equals("CreapsSetup.json", StringComparison.OrdinalIgnoreCase)))
                throw new ArgumentException("The app may not ship CreapsSetup.exe/.json (the installer creates them).");
            long installed = files.Sum(r => new FileInfo(map[r]).Length);

            if (outPath == null) outPath = Path.Combine(baseDir, "Dist");
            string fileName = m.Name + "-" + m.Version + "-Setup.exe";
            if (Directory.Exists(outPath) || !outPath.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) outPath = Path.Combine(outPath, fileName);
            outPath = Path.GetFullPath(outPath);
            Directory.CreateDirectory(Path.GetDirectoryName(outPath));

            byte[] stub = stubPath != null ? File.ReadAllBytes(stubPath) : EmbeddedStub();

            // The manifest that travels inside the setup: no pack-only fields, the measured size added.
            var packed = Manifest.Parse(m.ToJson());
            packed.Source = null; packed.Exclude = null; packed.Includes = null; packed.Icon = "app.ico"; packed.InstalledBytes = installed;
            var engine = typeof(Program).Assembly.GetName().Version;
            packed.InstallerVersion = engine.Major + "." + engine.Minor + "." + engine.Build;

            string tmp = outPath + ".tmp";
            File.WriteAllBytes(tmp, stub);
            // Icon and version info first: rewriting resources drops anything appended after the PE image.
            PeResources.Update(tmp, iconImages, VersionInfo.Build(m.Name, m.Version, m.Name + " Setup", fileName));

            // Solid order: files of the same kind next to each other compress better.
            var entries = files
                .OrderBy(r => Path.GetExtension(r), StringComparer.OrdinalIgnoreCase)
                .ThenBy(r => Path.GetFileName(r), StringComparer.OrdinalIgnoreCase)
                .ThenBy(r => r, StringComparer.OrdinalIgnoreCase)
                .Select(r => new Payload.Entry { Path = r, Size = new FileInfo(map[r]).Length, LastWriteUtc = File.GetLastWriteTimeUtc(map[r]) })
                .ToList();

            byte[] meta;
            using (var ms = new MemoryStream())
            {
                using (var zip = new ZipArchive(ms, ZipArchiveMode.Create, true))
                {
                    Put(zip, Payload.ManifestEntry, Encoding.UTF8.GetBytes(packed.ToJson()));
                    Put(zip, Payload.IconEntry, icon);
                    Put(zip, Payload.IndexEntry, Encoding.UTF8.GetBytes(Payload.WriteIndex(entries)));
                }
                meta = ms.ToArray();
            }

            byte[] inputHash;
            long payloadOffset;
            using (var fs = new FileStream(tmp, FileMode.Open, FileAccess.ReadWrite))
            {
                fs.Seek(0, SeekOrigin.End);
                payloadOffset = fs.Position;
                fs.Write(BitConverter.GetBytes((long)meta.Length), 0, 8);
                fs.Write(meta, 0, meta.Length);
                inputHash = Lzma.Compress(entries.Select(e => map[e.Path]).ToList(), installed, fs);
                var t = Payload.Trailer(payloadOffset, fs.Length - payloadOffset);
                fs.Write(t, 0, t.Length);
            }
            if (File.Exists(outPath)) File.Delete(outPath);
            File.Move(tmp, outPath);

            // Self-check: decode everything again the way the installer will, and compare with the source files.
            Console.Write("  checking...");
            using (var fs = File.OpenRead(outPath))
            {
                if (!Payload.Locate(fs, out long off, out long len)) throw new InvalidDataException("Self-check failed: no payload found in the output.");
                var lb = new byte[8]; fs.Position = off; fs.Read(lb, 0, 8);
                long metaLen = BitConverter.ToInt64(lb, 0);
                using (var z = new ZipArchive(new SubStream(fs, off + 8, metaLen, false), ZipArchiveMode.Read, true))
                    if (z.GetEntry(Payload.ManifestEntry) == null || z.GetEntry(Payload.IndexEntry) == null) throw new InvalidDataException("Self-check failed: meta data missing.");
                var outHash = Lzma.DecompressHash(new SubStream(fs, off + 8 + metaLen, len - 8 - metaLen, false));
                if (!outHash.SequenceEqual(inputHash)) throw new InvalidDataException("Self-check failed: unpacked data differs from the source files.");
            }
            Console.WriteLine(" ok");

            // <file>.sha256 for GitHub Releases: lowercase hex, two spaces, file name (the sha256sum format).
            string hash;
            using (var sha = System.Security.Cryptography.SHA256.Create())
            using (var fs = File.OpenRead(outPath))
                hash = BitConverter.ToString(sha.ComputeHash(fs)).Replace("-", "").ToLowerInvariant();
            File.WriteAllText(outPath + ".sha256", hash + "  " + Path.GetFileName(outPath) + "\n", new UTF8Encoding(false));

            long size = new FileInfo(outPath).Length;
            Console.WriteLine("{0} {1}: {2} files, {3:0.0} MB installed -> {4} ({5:0.0} MB) + .sha256 in {6:0.0} s",
                m.Name, m.Version, files.Count, installed / 1048576.0, outPath, size / 1048576.0, sw.Elapsed.TotalSeconds);
            return 0;
        }

        static void Put(ZipArchive z, string name, byte[] data)
        {
            using (var s = z.CreateEntry(name, CompressionLevel.Optimal).Open()) s.Write(data, 0, data.Length);
        }

        static byte[] EmbeddedStub()
        {
            using (var s = Assembly.GetExecutingAssembly().GetManifestResourceStream("CreapsSetup.exe"))
            {
                if (s == null) throw new InvalidOperationException("This creaps-pack has no installer stub built in; pass --stub.");
                using (var ms = new MemoryStream()) { s.CopyTo(ms); return ms.ToArray(); }
            }
        }

        /// <summary>"*.pdb", "logs/*", "**/test/*" → regex over '/'-separated relative paths.</summary>
        static Regex Glob(string pattern)
        {
            var p = Regex.Escape(pattern.Replace('\\', '/')).Replace(@"\*\*/", "(.*/)?").Replace(@"\*", "[^/]*").Replace(@"\?", "[^/]");
            return new Regex("^" + p + "$", RegexOptions.IgnoreCase);
        }
    }
}
