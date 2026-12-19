using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace Creaps.Setup
{
    /// <summary>
    /// Layout of a packed Setup.exe (format 2):
    ///   [installer stub (PE)] [payload] [trailer, 32 bytes]
    /// payload = [meta zip length (int64)] [meta zip] [LZMA section]
    ///   meta zip: ".creaps/manifest.json", ".creaps/app.ico", ".creaps/payload.idx" (file list) - small, read at start-up
    ///   LZMA section: [5 LZMA property bytes] [uncompressed length (int64)] [one solid LZMA stream of all files, in index order]
    /// An installed CreapsSetup.exe has the same layout with ".creaps/files.txt" and no LZMA section.
    /// Trailer: "CREAPSPK" (8) | format version (int32) | reserved (int32) | payload offset (int64) | payload length (int64).
    /// </summary>
    public static class Payload
    {
        public const string MetaDir = ".creaps/";
        public const string ManifestEntry = ".creaps/manifest.json";
        public const string IconEntry = ".creaps/app.ico";
        public const string FilesEntry = ".creaps/files.txt";
        public const string IndexEntry = ".creaps/payload.idx";
        const int TrailerSize = 32;
        public const int FormatVersion = 2;
        static readonly byte[] Magic = Encoding.ASCII.GetBytes("CREAPSPK");

        public static byte[] Trailer(long payloadOffset, long payloadLength)
        {
            var t = new byte[TrailerSize];
            Buffer.BlockCopy(Magic, 0, t, 0, 8);
            Buffer.BlockCopy(BitConverter.GetBytes(FormatVersion), 0, t, 8, 4);
            Buffer.BlockCopy(BitConverter.GetBytes(payloadOffset), 0, t, 16, 8);
            Buffer.BlockCopy(BitConverter.GetBytes(payloadLength), 0, t, 24, 8);
            return t;
        }

        /// <summary>Finds the payload in a packed exe. Returns false for a bare stub.</summary>
        public static bool Locate(Stream s, out long offset, out long length)
        {
            offset = length = 0;
            if (s.Length < TrailerSize) return false;
            var t = new byte[TrailerSize];
            s.Seek(-TrailerSize, SeekOrigin.End);
            int n = 0;
            while (n < TrailerSize) { int r = s.Read(t, n, TrailerSize - n); if (r <= 0) return false; n += r; }
            for (int i = 0; i < 8; i++) if (t[i] != Magic[i]) return false;
            if (BitConverter.ToInt32(t, 8) != FormatVersion) throw new InvalidDataException("This setup file was made by another creaps-pack version.");
            offset = BitConverter.ToInt64(t, 16);
            length = BitConverter.ToInt64(t, 24);
            if (offset <= 0 || length < 8 || offset + length + TrailerSize != s.Length) throw new InvalidDataException("The setup file is damaged (payload size mismatch). Download it again.");
            return true;
        }

        /// <summary>One file of the solid stream.</summary>
        public sealed class Entry
        {
            /// <summary>Relative path, '\' separated.</summary>
            public string Path;
            public long Size;
            public DateTime LastWriteUtc;
        }

        /// <summary>payload.idx: one line per file, "size TAB lastWriteUtcTicks TAB path".</summary>
        public static string WriteIndex(IEnumerable<Entry> entries)
        {
            var sb = new StringBuilder();
            foreach (var e in entries)
                sb.Append(e.Size.ToString(CultureInfo.InvariantCulture)).Append('\t')
                  .Append(e.LastWriteUtc.Ticks.ToString(CultureInfo.InvariantCulture)).Append('\t')
                  .Append(e.Path).Append('\n');
            return sb.ToString();
        }

        public static List<Entry> ReadIndex(string text)
        {
            var list = new List<Entry>();
            foreach (var line in text.Split(new[] { '\n' }, StringSplitOptions.RemoveEmptyEntries))
            {
                var p = line.TrimEnd('\r').Split(new[] { '\t' }, 3);
                if (p.Length != 3) throw new InvalidDataException("The setup file's file list is damaged.");
                list.Add(new Entry
                {
                    Size = long.Parse(p[0], CultureInfo.InvariantCulture),
                    LastWriteUtc = new DateTime(long.Parse(p[1], CultureInfo.InvariantCulture), DateTimeKind.Utc),
                    Path = p[2],
                });
            }
            return list;
        }
    }

    /// <summary>A read-only window onto part of another stream.</summary>
    public sealed class SubStream : Stream
    {
        readonly Stream inner; readonly long start, length; readonly bool owns; long pos;
        public SubStream(Stream inner, long start, long length, bool ownsInner = true) { this.inner = inner; this.start = start; this.length = length; owns = ownsInner; }
        public override bool CanRead => true;
        public override bool CanSeek => true;
        public override bool CanWrite => false;
        public override long Length => length;
        public override long Position { get => pos; set => pos = value; }
        public override void Flush() { }
        public override int Read(byte[] buffer, int offset, int count)
        {
            long left = length - pos;
            if (left <= 0) return 0;
            if (count > left) count = (int)left;
            inner.Position = start + pos;
            int r = inner.Read(buffer, offset, count);
            pos += r;
            return r;
        }
        public override long Seek(long offset, SeekOrigin origin)
        {
            pos = origin == SeekOrigin.Begin ? offset : origin == SeekOrigin.Current ? pos + offset : length + offset;
            return pos;
        }
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        protected override void Dispose(bool disposing) { if (disposing && owns) inner.Dispose(); base.Dispose(disposing); }
    }
}
