using System.Text;
using System.Xml;
using System.Xml.Linq;

namespace Creaps.Hub;

/// <summary>What a .app package says about itself (Contents/Info.plist).</summary>
public sealed class AppBundle
{
    public string Path, Id, Version, Executable, MinimumSystem;

    /// <summary>Null when there is no readable package at this path (a link is not followed).</summary>
    public static AppBundle Read(string path)
    {
        try
        {
            var d = new DirectoryInfo(path);
            var plist = System.IO.Path.Combine(path, "Contents", "Info.plist");
            if (!d.Exists || d.LinkTarget != null || !File.Exists(plist)) return null;
            var v = Values(File.ReadAllBytes(plist), plist);
            return new AppBundle
            {
                Path = path, Id = v.GetValueOrDefault("CFBundleIdentifier"), Version = v.GetValueOrDefault("CFBundleShortVersionString"),
                Executable = v.GetValueOrDefault("CFBundleExecutable"), MinimumSystem = v.GetValueOrDefault("LSMinimumSystemVersion"),
            };
        }
        catch (Exception e) { Log.Write("bundle: " + path + ": " + e.Message); return null; }
    }

    static Dictionary<string, string> Values(byte[] data, string file)
    {
        if (data.AsSpan().StartsWith("bplist"u8))
        {
            var (exit, xml) = Sys.Tool("/usr/bin/plutil", 20_000, "-convert", "xml1", "-o", "-", file);
            if (exit != 0) throw new InvalidDataException("binary Info.plist: " + xml);
            data = Encoding.UTF8.GetBytes(xml);
        }
        using var r = XmlReader.Create(new MemoryStream(data), new XmlReaderSettings { DtdProcessing = DtdProcessing.Ignore, XmlResolver = null });
        var dict = XDocument.Load(r).Root.Element("dict");
        return dict.Elements("key").Where(k => k.NextNode is not null).GroupBy(k => k.Value)
            .ToDictionary(g => g.Key, g => (g.First().ElementsAfterSelf().FirstOrDefault() is { Name.LocalName: "string" } s) ? s.Value : null);
    }

    public string ExecutablePath => System.IO.Path.Combine(Path, "Contents", "MacOS", Executable);

    /// <summary>Null when this is the expected app and can run here; otherwise the reason (for the log).</summary>
    public string Problem(string id, string version)
    {
        if (Id != id) return "bundle id is " + Id + ", expected " + id;
        if (Version != version) return "version is " + Version + ", expected " + version;
        if (string.IsNullOrEmpty(Executable) || Executable.IndexOfAny(new[] { '/', '\\' }) >= 0 || Executable.StartsWith('.') || !File.Exists(ExecutablePath)) return "no program inside";
        return null;
    }

    /// <summary>The processors its program was built for ("arm64", "x64"), or null when it isn't a Mac program (a script).</summary>
    public string[] Machines()
    {
        try
        {
            using var f = File.OpenRead(ExecutablePath);
            var b = new byte[4096]; int n = f.ReadAtLeast(b, b.Length, false);
            if (n < 8) return null;
            static string Name(uint cpu) => cpu == 0x0100000C ? "arm64" : cpu == 0x01000007 ? "x64" : "other";
            uint magic = System.Buffers.Binary.BinaryPrimitives.ReadUInt32LittleEndian(b);
            if (magic == 0xFEEDFACF) return new[] { Name(System.Buffers.Binary.BinaryPrimitives.ReadUInt32LittleEndian(b.AsSpan(4))) };
            // a universal program: a list of 20 or 32 byte entries, numbers the other way round
            uint fat = System.Buffers.Binary.BinaryPrimitives.ReadUInt32BigEndian(b);
            if (fat is not (0xCAFEBABE or 0xCAFEBABF)) return null;
            int count = (int)Math.Min(16, System.Buffers.Binary.BinaryPrimitives.ReadUInt32BigEndian(b.AsSpan(4))), size = fat == 0xCAFEBABF ? 32 : 20;
            return Enumerable.Range(0, count).Where(i => 8 + i * size + 4 <= n).Select(i => Name(System.Buffers.Binary.BinaryPrimitives.ReadUInt32BigEndian(b.AsSpan(8 + i * size)))).Distinct().ToArray();
        }
        catch (IOException) { return null; }
    }

    public bool TooNew => System.Version.TryParse(MinimumSystem, out var min) && OperatingSystem.IsMacOS() && Environment.OSVersion.Version < min;
}

/// <summary>What is installed: the app package in one of the Applications folders.</summary>
public sealed class InstalledInfo
{
    public string Version, Dir, Exe;
    /// <summary>Windows only (old per-user installs).</summary>
    public bool PerUser => false;
    /// <summary>macOS will block the next opening until the user allows the app.</summary>
    public bool NeedsApproval;
    /// <summary>The "downloaded" mark, or null.</summary>
    public string Mark;

    /// <summary>The app with this id: "Creaps.Tidy" is Tidy.app. A package of another maker with the same name is not ours.</summary>
    public static InstalledInfo Find(string id)
    {
        InstalledInfo best = null;
        foreach (var dir in Sys.AppFolders)
        {
            var b = AppBundle.Read(System.IO.Path.Combine(dir, id[(id.IndexOf('.') + 1)..] + ".app"));
            if (b == null || b.Id != id || string.IsNullOrEmpty(b.Version)) continue;
            if (best != null && Creaps.Updates.UpdateCheck.CompareVersions(b.Version, best.Version) <= 0) continue;
            best = new InstalledInfo { Version = b.Version, Dir = dir, Exe = b.Path };
        }
        if (best != null) best.Mark = Native.GetQuarantine(best.Exe);
        if (best != null) best.NeedsApproval = Sys.NeedsApproval(best.Exe, wait: false);
        return best;
    }
}
