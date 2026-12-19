using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Threading;

namespace Creaps.Setup.Engine
{
    /// <summary>The payload appended to this exe: manifest, icon, the file list and the app's files (one solid LZMA stream).</summary>
    public sealed class Package : IDisposable
    {
        public string ExePath { get; }
        public Manifest Manifest { get; }
        public byte[] Icon { get; }
        /// <summary>Relative paths of the installed files (installed CreapsSetup.exe copies only).</summary>
        public List<string> InstalledFiles { get; }
        /// <summary>The app's files, in the order of the LZMA stream (empty for an installed copy).</summary>
        public List<Payload.Entry> Files { get; } = new List<Payload.Entry>();
        readonly long payloadOffset, lzmaOffset, lzmaLength;

        Package(string exe, Stream fs, long offset, long length)
        {
            ExePath = exe; payloadOffset = offset;
            var lenBytes = new byte[8];
            fs.Position = offset;
            if (fs.Read(lenBytes, 0, 8) != 8) throw new InvalidDataException("The setup file is damaged.");
            long metaLen = BitConverter.ToInt64(lenBytes, 0);
            if (metaLen <= 0 || metaLen > length - 8) throw new InvalidDataException("The setup file is damaged.");
            lzmaOffset = offset + 8 + metaLen;
            lzmaLength = length - 8 - metaLen;

            using (var zip = new ZipArchive(new SubStream(fs, offset + 8, metaLen, ownsInner: false), ZipArchiveMode.Read))
            {
                var me = zip.GetEntry(Payload.ManifestEntry) ?? throw new InvalidDataException("The setup file has no manifest.");
                Manifest = Manifest.Parse(ReadText(me));
                var ie = zip.GetEntry(Payload.IconEntry);
                if (ie != null) using (var s = ie.Open()) using (var ms = new MemoryStream()) { s.CopyTo(ms); Icon = ms.ToArray(); }
                var fe = zip.GetEntry(Payload.FilesEntry);
                if (fe != null) InstalledFiles = ReadText(fe).Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries).ToList();
                var xe = zip.GetEntry(Payload.IndexEntry);
                if (xe != null) Files = Payload.ReadIndex(ReadText(xe));
            }
            if (Files.Count > 0 && lzmaLength < 13) throw new InvalidDataException("The setup file is damaged (no data).");
        }

        static string ReadText(ZipArchiveEntry e)
        {
            using (var r = new StreamReader(e.Open(), Encoding.UTF8)) return r.ReadToEnd();
        }

        /// <summary>Opens the payload of an exe, or returns null for a bare stub.</summary>
        public static Package Open(string exe)
        {
            using (var fs = new FileStream(exe, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            {
                if (!Payload.Locate(fs, out long off, out long len)) return null;
                return new Package(exe, fs, off, len);
            }
        }

        public long AppBytes => Manifest.InstalledBytes > 0 ? Manifest.InstalledBytes : Files.Sum(e => e.Size);

        /// <summary>
        /// Unpacks every file under root. pathFor maps a relative path to the full target path (and refuses bad ones);
        /// progress gets the bytes written so far. Files are written while the LZMA stream is decoded, nothing is held in memory.
        /// </summary>
        public void Extract(Func<string, string> pathFor, Action<long> progress, CancellationToken ct)
        {
            if (Files.Count == 0) return;
            using (var fs = new FileStream(ExePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1 << 16))
            {
                fs.Position = lzmaOffset;
                var props = new byte[5]; var len = new byte[8];
                if (fs.Read(props, 0, 5) != 5 || fs.Read(len, 0, 8) != 8) throw new InvalidDataException("The setup file is damaged.");
                long total = BitConverter.ToInt64(len, 0);
                if (total != Files.Sum(f => f.Size)) throw new InvalidDataException("The setup file is damaged (size mismatch).");
                var decoder = new SevenZip.Compression.LZMA.Decoder();
                decoder.SetDecoderProperties(props);
                // The LZMA decoder reads byte by byte: a large buffer in front keeps that fast.
                using (var input = new BufferedStream(new SubStream(fs, lzmaOffset + 13, lzmaLength - 13, ownsInner: false), 1 << 20))
                using (var output = new SplitStream(Files, pathFor, progress, ct))
                {
                    decoder.Code(input, output, input.Length, total, null);
                    output.Finish();
                }
            }
        }

        /// <summary>The installer program itself (everything before the payload).</summary>
        public byte[] ReadStub()
        {
            var buf = new byte[payloadOffset];
            using (var fs = new FileStream(ExePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            {
                int n = 0;
                while (n < buf.Length) { int r = fs.Read(buf, n, buf.Length - n); if (r <= 0) throw new EndOfStreamException(); n += r; }
            }
            return buf;
        }

        /// <summary>Writes the small installed copy (CreapsSetup.exe): this stub plus manifest, icon and the list of installed files.</summary>
        public void WriteUninstaller(string path, IEnumerable<string> files)
        {
            byte[] stub = ReadStub();
            byte[] zipBytes;
            using (var ms = new MemoryStream())
            {
                using (var z = new ZipArchive(ms, ZipArchiveMode.Create, true))
                {
                    Put(z, Payload.ManifestEntry, Encoding.UTF8.GetBytes(Manifest.ToJson()));
                    if (Icon != null) Put(z, Payload.IconEntry, Icon);
                    Put(z, Payload.FilesEntry, Encoding.UTF8.GetBytes(string.Join("\n", files)));
                }
                zipBytes = ms.ToArray();
            }
            using (var fs = File.Create(path))
            {
                fs.Write(stub, 0, stub.Length);
                fs.Write(BitConverter.GetBytes((long)zipBytes.Length), 0, 8);
                fs.Write(zipBytes, 0, zipBytes.Length);
                var t = Payload.Trailer(stub.Length, 8 + zipBytes.Length);
                fs.Write(t, 0, t.Length);
            }
        }

        static void Put(ZipArchive z, string name, byte[] data)
        {
            using (var s = z.CreateEntry(name, CompressionLevel.Optimal).Open()) s.Write(data, 0, data.Length);
        }

        public void Dispose() { }

        /// <summary>Receives the decoded solid stream and cuts it into the files of the index.</summary>
        sealed class SplitStream : Stream
        {
            readonly List<Payload.Entry> files;
            readonly Func<string, string> pathFor;
            readonly Action<long> progress;
            readonly CancellationToken ct;
            int index = -1;
            long left, written;
            FileStream current;
            string currentPath;

            public SplitStream(List<Payload.Entry> files, Func<string, string> pathFor, Action<long> progress, CancellationToken ct)
            {
                this.files = files; this.pathFor = pathFor; this.progress = progress; this.ct = ct;
                Next();
            }

            void Next()
            {
                CloseCurrent();
                while (++index < files.Count)
                {
                    var e = files[index];
                    currentPath = pathFor(e.Path);
                    Directory.CreateDirectory(Path.GetDirectoryName(currentPath));
                    current = new FileStream(currentPath, FileMode.Create, FileAccess.Write, FileShare.None, 1 << 16);
                    left = e.Size;
                    if (left > 0) return;
                    CloseCurrent();   // empty file: done already
                }
            }

            void CloseCurrent()
            {
                if (current == null) return;
                current.Dispose();
                current = null;
                File.SetLastWriteTimeUtc(currentPath, files[index].LastWriteUtc);
            }

            public override void Write(byte[] buffer, int offset, int count)
            {
                ct.ThrowIfCancellationRequested();
                while (count > 0)
                {
                    if (current == null) throw new InvalidDataException("The setup file is damaged (more data than files).");
                    int n = (int)Math.Min(count, left);
                    current.Write(buffer, offset, n);
                    offset += n; count -= n; left -= n; written += n;
                    if (left == 0) Next();
                }
                progress?.Invoke(written);
            }

            public void Finish()
            {
                if (index < files.Count || current != null) throw new InvalidDataException("The setup file is damaged (data ends early).");
            }

            protected override void Dispose(bool disposing) { if (disposing) CloseCurrent(); base.Dispose(disposing); }
            public override bool CanRead => false;
            public override bool CanSeek => false;
            public override bool CanWrite => true;
            public override long Length => written;
            public override long Position { get => written; set => throw new NotSupportedException(); }
            public override void Flush() { }
            public override int Read(byte[] b, int o, int c) => throw new NotSupportedException();
            public override long Seek(long o, SeekOrigin s) => throw new NotSupportedException();
            public override void SetLength(long v) => throw new NotSupportedException();
        }
    }
}
