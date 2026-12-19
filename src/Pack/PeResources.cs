using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

namespace Creaps.Pack
{
    /// <summary>An .ico file split into its images.</summary>
    sealed class IconFile
    {
        public sealed class Image { public byte Width, Height, Colors; public ushort Planes, BitCount; public byte[] Data; }

        public static List<Image> Parse(byte[] ico)
        {
            using (var r = new BinaryReader(new MemoryStream(ico)))
            {
                if (r.ReadUInt16() != 0 || r.ReadUInt16() != 1) throw new InvalidDataException("The icon is not a valid .ico file.");
                int n = r.ReadUInt16();
                var list = new List<Image>();
                for (int i = 0; i < n; i++)
                {
                    var im = new Image { Width = r.ReadByte(), Height = r.ReadByte(), Colors = r.ReadByte() };
                    r.ReadByte();
                    im.Planes = r.ReadUInt16(); im.BitCount = r.ReadUInt16();
                    int size = r.ReadInt32(), offset = r.ReadInt32();
                    im.Data = new byte[size];
                    Buffer.BlockCopy(ico, offset, im.Data, 0, size);
                    list.Add(im);
                }
                if (list.Count == 0) throw new InvalidDataException("The icon file has no images.");
                return list;
            }
        }
    }

    /// <summary>Replaces the icon and version info of the stub exe (Win32 UpdateResource).</summary>
    static class PeResources
    {
        const int RT_ICON = 3, RT_GROUP_ICON = 14, RT_VERSION = 16;

        public static void Update(string exe, List<IconFile.Image> icons, byte[] version)
        {
            // What's there now, so the old icon can be removed completely.
            var old = new List<Tuple<int, IntPtr, ushort>>(); // type, name, lang
            IntPtr mod = LoadLibraryEx(exe, IntPtr.Zero, 0x2 /* LOAD_LIBRARY_AS_DATAFILE */);
            if (mod == IntPtr.Zero) throw new Win32Exception();
            try
            {
                foreach (var type in new[] { RT_ICON, RT_GROUP_ICON, RT_VERSION })
                {
                    EnumResourceNames(mod, (IntPtr)type, (h, t, name, l) =>
                    {
                        // Names here are integer IDs (.NET writes numeric resource IDs).
                        if (((long)name >> 16) == 0)
                            EnumResourceLanguages(h, t, name, (h2, t2, n2, lang, l2) => { old.Add(Tuple.Create(type, n2, lang)); return true; }, IntPtr.Zero);
                        return true;
                    }, IntPtr.Zero);
                }
            }
            finally { FreeLibrary(mod); }

            IntPtr u = BeginUpdateResource(exe, false);
            if (u == IntPtr.Zero) throw new Win32Exception();
            bool ok = false;
            try
            {
                foreach (var o in old)
                    if (!UpdateResource(u, (IntPtr)o.Item1, o.Item2, o.Item3, null, 0)) throw new Win32Exception();

                var group = new MemoryStream();
                var gw = new BinaryWriter(group);
                gw.Write((ushort)0); gw.Write((ushort)1); gw.Write((ushort)icons.Count);
                for (int i = 0; i < icons.Count; i++)
                {
                    var im = icons[i];
                    ushort id = (ushort)(i + 1);
                    if (!UpdateResource(u, (IntPtr)RT_ICON, (IntPtr)id, 0, im.Data, im.Data.Length)) throw new Win32Exception();
                    gw.Write(im.Width); gw.Write(im.Height); gw.Write(im.Colors); gw.Write((byte)0);
                    gw.Write(im.Planes); gw.Write(im.BitCount); gw.Write(im.Data.Length); gw.Write(id);
                }
                var g = group.ToArray();
                if (!UpdateResource(u, (IntPtr)RT_GROUP_ICON, (IntPtr)32512, 0, g, g.Length)) throw new Win32Exception();
                if (!UpdateResource(u, (IntPtr)RT_VERSION, (IntPtr)1, 0, version, version.Length)) throw new Win32Exception();
                ok = true;
            }
            finally
            {
                if (!EndUpdateResource(u, !ok) && ok) throw new Win32Exception();
            }
        }

        delegate bool EnumResNameProc(IntPtr hModule, IntPtr type, IntPtr name, IntPtr param);
        delegate bool EnumResLangProc(IntPtr hModule, IntPtr type, IntPtr name, ushort lang, IntPtr param);

        [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)] static extern IntPtr LoadLibraryEx(string file, IntPtr h, uint flags);
        [DllImport("kernel32.dll")] static extern bool FreeLibrary(IntPtr h);
        [DllImport("kernel32.dll", SetLastError = true)] static extern bool EnumResourceNames(IntPtr h, IntPtr type, EnumResNameProc cb, IntPtr p);
        [DllImport("kernel32.dll", SetLastError = true)] static extern bool EnumResourceLanguages(IntPtr h, IntPtr type, IntPtr name, EnumResLangProc cb, IntPtr p);
        [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)] static extern IntPtr BeginUpdateResource(string file, bool deleteExisting);
        [DllImport("kernel32.dll", SetLastError = true)] static extern bool UpdateResource(IntPtr h, IntPtr type, IntPtr name, ushort lang, byte[] data, int size);
        [DllImport("kernel32.dll", SetLastError = true)] static extern bool EndUpdateResource(IntPtr h, bool discard);
    }

    /// <summary>Builds a VS_VERSIONINFO resource (what Explorer's Details tab and Task Manager show).</summary>
    static class VersionInfo
    {
        public static byte[] Build(string product, string version, string description, string fileName)
        {
            var v = Version.Parse(version.Split('-')[0]);
            int major = v.Major, minor = v.Minor, build = Math.Max(0, v.Build), rev = Math.Max(0, v.Revision);
            var strings = new[]
            {
                new[] { "CompanyName", "Creaps" },
                new[] { "FileDescription", description },
                new[] { "FileVersion", version },
                new[] { "InternalName", product + " Setup" },
                new[] { "LegalCopyright", "© 2026 Onur AVCI" },
                new[] { "OriginalFilename", fileName },
                new[] { "ProductName", product },
                new[] { "ProductVersion", version },
            };

            var fixedInfo = new MemoryStream();
            var f = new BinaryWriter(fixedInfo);
            f.Write(0xFEEF04BD); f.Write(0x00010000);
            f.Write((major << 16) | minor); f.Write((build << 16) | rev);
            f.Write((major << 16) | minor); f.Write((build << 16) | rev);
            f.Write(0x3F); f.Write(0); f.Write(0x00040004); f.Write(1); f.Write(0); f.Write(0); f.Write(0);

            var stringNodes = new List<byte[]>();
            foreach (var s in strings) stringNodes.Add(Node(s[0], 1, Encoding.Unicode.GetBytes(s[1] + "\0"), (s[1].Length + 1), null));
            var table = Node("040904b0", 1, null, 0, stringNodes);
            var sfi = Node("StringFileInfo", 1, null, 0, new List<byte[]> { table });
            var translation = Node("Translation", 0, BitConverter.GetBytes(0x04B00409), 4, null);
            var vfi = Node("VarFileInfo", 1, null, 0, new List<byte[]> { translation });
            return Node("VS_VERSION_INFO", 0, fixedInfo.ToArray(), (int)fixedInfo.Length, new List<byte[]> { sfi, vfi });
        }

        /// <summary>One version-info block: wLength, wValueLength, wType, key, padding, value, padding, children.</summary>
        static byte[] Node(string key, ushort type, byte[] value, int valueLength, List<byte[]> children)
        {
            var ms = new MemoryStream();
            var w = new BinaryWriter(ms);
            w.Write((ushort)0); w.Write((ushort)valueLength); w.Write(type);
            w.Write(Encoding.Unicode.GetBytes(key + "\0"));
            Pad(w);
            if (value != null) { w.Write(value); Pad(w); }
            if (children != null) foreach (var c in children) { w.Write(c); Pad(w); }
            var b = ms.ToArray();
            // wLength excludes trailing padding after the last child.
            int len = b.Length;
            BitConverter.GetBytes((ushort)len).CopyTo(b, 0);
            return b;
        }

        static void Pad(BinaryWriter w) { while (w.BaseStream.Position % 4 != 0) w.Write((byte)0); }
    }
}
