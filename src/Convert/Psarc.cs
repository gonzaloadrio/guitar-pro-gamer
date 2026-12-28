using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using System.Text;

namespace GuitarProGamer
{
    /// <summary>.psarc file reader (custom songs / CDLC). 32-byte header, table of contents (AES-256 CFB), block size table
    /// and the data in zlib-compressed blocks. The index key is the well-known public one used by the whole ecosystem.</summary>
    public class Psarc
    {
        static readonly byte[] Key =
        {
            0xC5, 0x3D, 0xB2, 0x38, 0x70, 0xA1, 0xA2, 0xF7, 0x1C, 0xAE, 0x64, 0x06, 0x1F, 0xDD, 0x0E, 0x11,
            0x57, 0x30, 0x9D, 0xC8, 0x52, 0x04, 0xD4, 0xC5, 0xBF, 0xDF, 0x25, 0x09, 0x0D, 0xF2, 0x57, 0x2C
        };

        public string Path = "";
        public string[] Names = Array.Empty<string>();
        FileStream _f;
        int _blockSize = 65536;
        readonly List<(long zindex, long length, long offset)> _entries = new();
        readonly List<int> _sizes = new();
        readonly Dictionary<string, int> _index = new();

        static long U32(byte[] b, int o) => ((long)b[o] << 24) | ((long)b[o + 1] << 16) | ((long)b[o + 2] << 8) | b[o + 3];
        static long U40(byte[] b, int o) => ((long)b[o] << 32) | ((long)b[o + 1] << 24) | ((long)b[o + 2] << 16) | ((long)b[o + 3] << 8) | b[o + 4];

        /// <summary>Opens the file and reads the index. Returns "" if all is well or an error message.</summary>
        public string Open(string path)
        {
            Path = path;
            try { _f = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read); }
            catch { return I18n.T("Could not open the file."); }
            var head = new byte[32];
            if (_f.Read(head, 0, 32) < 32 || Encoding.ASCII.GetString(head, 0, 4) != "PSAR") return I18n.T("Not a valid .psarc file.");
            string comp = Encoding.ASCII.GetString(head, 8, 4);
            if (comp != "zlib") return I18n.F("This .psarc uses “%s” compression (only zlib is supported).", comp);
            long tocLen = U32(head, 12), entSize = U32(head, 16), nEnt = U32(head, 20);
            _blockSize = (int)U32(head, 24);
            long flags = U32(head, 28);
            if (tocLen < 32 || entSize < 30 || nEnt <= 0) return I18n.T("Damaged .psarc header.");
            var toc = new byte[tocLen - 32];
            if (_f.Read(toc, 0, toc.Length) != toc.Length) return I18n.T("The file is incomplete.");
            if ((flags & 4) != 0) toc = CfbDecrypt(toc);
            _entries.Clear();
            for (int i = 0; i < nEnt; i++)
            {
                int o = (int)(i * entSize);
                _entries.Add((U32(toc, o + 16), U40(toc, o + 20), U40(toc, o + 25)));
            }
            int tabStart = (int)(nEnt * entSize);
            int bsz = _blockSize <= 65536 ? 2 : (_blockSize <= 16777216 ? 3 : 4);
            _sizes.Clear();
            for (int k = tabStart; k + bsz <= toc.Length; k += bsz)
            {
                int v = 0;
                for (int j = 0; j < bsz; j++) v = (v << 8) | toc[k + j];
                _sizes.Add(v);
            }
            var rawNames = ReadEntry(0);
            if (rawNames.Length == 0) return I18n.T("Could not read the .psarc file list.");
            Names = Encoding.UTF8.GetString(rawNames).Split('\n', StringSplitOptions.RemoveEmptyEntries);
            _index.Clear();
            for (int i = 0; i < Names.Length; i++) _index[Names[i]] = i + 1;
            return "";
        }

        public bool Has(string name) => _index.ContainsKey(name);
        public List<string> Find(string prefix, string suffix) => Names.Where(n => n.StartsWith(prefix) && n.EndsWith(suffix)).ToList();
        public byte[] Read(string name) => _index.TryGetValue(name, out var i) ? ReadEntry(i) : Array.Empty<byte>();
        public long SizeOf(string name) => _index.TryGetValue(name, out var i) ? _entries[i].length : 0;
        public void Close() { _f?.Dispose(); _f = null; }

        byte[] ReadEntry(int i)
        {
            if (i < 0 || i >= _entries.Count || _entries[i].length > Array.MaxLength) return Array.Empty<byte>();
            using var output = new MemoryStream((int)Math.Min(_entries[i].length, 1024 * 1024));
            if (!CopyEntry(i, output, null)) return Array.Empty<byte>();
            return output.Capacity == output.Length ? output.GetBuffer() : output.ToArray();
        }

        // Audio can be tens of MB. Write it directly to the decoder's input
        // file, keeping only the current block and its decompressed data.
        internal bool CopyTo(string name, Stream output, Func<bool> cancelled) =>
            _index.TryGetValue(name, out int i) && i < _entries.Count && CopyEntry(i, output, cancelled);

        bool CopyEntry(int i, Stream output, Func<bool> cancelled)
        {
            var (zi, remaining, offset) = _entries[i];
            _f.Seek(offset, SeekOrigin.Begin);
            byte[] block = Array.Empty<byte>();
            using var decoded = new MemoryStream();
            while (remaining > 0)
            {
                if (zi >= _sizes.Count || cancelled?.Invoke() == true) return false;
                int size = _sizes[(int)zi++];
                if (size == 0) size = _blockSize;
                if (size <= 0) return false;
                if (block.Length < size) block = new byte[size];
                int got = _f.ReadAtLeast(block.AsSpan(0, size), size, throwOnEndOfStream: false);
                if (got == 0) return false;
                ReadOnlySpan<byte> chunk = block.AsSpan(0, got);
                // Raw blocks can happen to start with a zlib header.
                if (got >= 2 && block[0] == 0x78 && ((block[0] << 8) | block[1]) % 31 == 0)
                {
                    try
                    {
                        using var zs = new ZLibStream(new MemoryStream(block, 0, got), CompressionMode.Decompress);
                        decoded.SetLength(0);
                        zs.CopyTo(decoded);
                        if (decoded.Length > 0) chunk = decoded.GetBuffer().AsSpan(0, (int)decoded.Length);
                    }
                    catch (InvalidDataException) { }
                }
                int take = (int)Math.Min(remaining, chunk.Length);
                output.Write(chunk[..take]);
                remaining -= take;
            }
            return true;
        }

        /// <summary>AES-256 in CFB mode (128-bit blocks, zero IV), decryption, using only ECB.</summary>
        static byte[] CfbDecrypt(byte[] data)
        {
            using var aes = Aes.Create();
            aes.Key = Key;
            var o = new byte[data.Length];
            var prev = new byte[16];
            for (int i = 0; i < data.Length; i += 16)
            {
                var ks = aes.EncryptEcb(prev, PaddingMode.None);
                int n = Math.Min(16, data.Length - i);
                for (int j = 0; j < n; j++) o[i + j] = (byte)(data[i + j] ^ ks[j]);
                if (n == 16) { prev = new byte[16]; Array.Copy(data, i, prev, 0, 16); }
            }
            return o;
        }
    }
}
