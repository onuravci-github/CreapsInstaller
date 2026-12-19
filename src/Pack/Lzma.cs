using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Security.Cryptography;
using SevenZip;

namespace Creaps.Pack
{
    /// <summary>The solid LZMA section of a setup: [5 property bytes][uncompressed length int64][LZMA stream].</summary>
    static class Lzma
    {
        /// <summary>Largest dictionary: 64 MB, like Inno Setup's and 7-Zip's "ultra". Smaller payloads use a smaller one.</summary>
        const int MaxDictionary = 64 << 20;

        /// <summary>Compresses the files, in this order, as one stream. Returns the SHA-256 of the uncompressed data.</summary>
        public static byte[] Compress(List<string> files, long total, Stream output)
        {
            int dict = 1 << 20;
            while (dict < total && dict < MaxDictionary) dict <<= 1;
            var enc = new SevenZip.Compression.LZMA.Encoder();
            enc.SetCoderProperties(
                new[] { CoderPropID.DictionarySize, CoderPropID.PosStateBits, CoderPropID.LitContextBits, CoderPropID.LitPosBits,
                        CoderPropID.Algorithm, CoderPropID.NumFastBytes, CoderPropID.MatchFinder, CoderPropID.EndMarker },
                new object[] { dict, 2, 3, 0, 2, FastBytes, "bt4", false });
            enc.WriteCoderProperties(output);
            output.Write(BitConverter.GetBytes(total), 0, 8);
            // The encoder writes byte by byte: buffer it (flushed, not disposed: that would close the output file).
            var buffered = new BufferedStream(output, 1 << 20);
            using (var input = new ConcatStream(files))
            {
                var progress = new Progress(total);
                enc.Code(input, buffered, -1, -1, progress);
                buffered.Flush();
                progress.Done();
                return input.Hash();
            }
        }

        /// <summary>Fast bytes, as in Inno Setup's "max". Measured on Alchemy (232 MB): 32/64/128 give 58.5/58.3/58.3 MB.</summary>
        const int FastBytes = 64;

        public static byte[] DecompressHash(Stream section)
        {
            var props = new byte[5]; var len = new byte[8];
            section.Read(props, 0, 5); section.Read(len, 0, 8);
            var dec = new SevenZip.Compression.LZMA.Decoder();
            dec.SetDecoderProperties(props);
            long packed = section.Length - 13;
            section = new BufferedStream(section, 1 << 20);   // the decoder reads byte by byte
            using (var sha = SHA256.Create())
            using (var hs = new CryptoStream(Stream.Null, sha, CryptoStreamMode.Write))
            {
                dec.Code(section, hs, packed, BitConverter.ToInt64(len, 0), null);
                hs.FlushFinalBlock();
                return sha.Hash;
            }
        }

        sealed class Progress : ICodeProgress
        {
            readonly long total; readonly Stopwatch sw = Stopwatch.StartNew(); long last;
            public Progress(long total) { this.total = total; }
            public void SetProgress(long inSize, long outSize)
            {
                if (sw.ElapsedMilliseconds - last < 500 || total <= 0) return;
                last = sw.ElapsedMilliseconds;
                Console.Write("\r  compressing {0,3}%  ({1:0.0} MB -> {2:0.0} MB)", inSize * 100 / total, inSize / 1048576.0, outSize / 1048576.0);
            }
            public void Done() { if (last > 0) Console.WriteLine(); }
        }

        /// <summary>Reads the files one after another as a single stream, hashing what it reads.</summary>
        sealed class ConcatStream : Stream
        {
            readonly List<string> files; int i = -1; Stream cur;
            readonly SHA256 sha = SHA256.Create();
            public ConcatStream(List<string> files) { this.files = files; }
            public byte[] Hash() { sha.TransformFinalBlock(new byte[0], 0, 0); return sha.Hash; }
            public override int Read(byte[] buffer, int offset, int count)
            {
                while (true)
                {
                    if (cur == null)
                    {
                        if (++i >= files.Count) return 0;
                        cur = new FileStream(files[i], FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 16);
                    }
                    int n = cur.Read(buffer, offset, count);
                    if (n > 0) { sha.TransformBlock(buffer, offset, n, null, 0); return n; }
                    cur.Dispose(); cur = null;
                }
            }
            protected override void Dispose(bool disposing) { if (disposing) { cur?.Dispose(); sha.Dispose(); } base.Dispose(disposing); }
            public override bool CanRead => true; public override bool CanSeek => false; public override bool CanWrite => false;
            public override long Length => throw new NotSupportedException();
            public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
            public override void Flush() { }
            public override long Seek(long o, SeekOrigin s) => throw new NotSupportedException();
            public override void SetLength(long v) => throw new NotSupportedException();
            public override void Write(byte[] b, int o, int c) => throw new NotSupportedException();
        }
    }
}
