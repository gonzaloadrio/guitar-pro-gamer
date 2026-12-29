using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Globalization;
using System.Threading;
using Godot;

namespace GuitarProGamer
{
    /// <summary>Steinberg ASIO SDK sample format codes (exact numeric values).</summary>
    public enum AsioSampleType : int
    {
        Int16MSB = 0,
        Int24MSB = 1,
        Int32MSB = 2,
        Float32MSB = 3,
        Float64MSB = 4,
        Int32MSB16 = 8,
        Int32MSB18 = 9,
        Int32MSB20 = 10,
        Int32MSB24 = 11,

        Int16LSB = 16,
        Int24LSB = 17,
        Int32LSB = 18,
        Float32LSB = 19,
        Float64LSB = 20,
        Int32LSB16 = 24,
        Int32LSB18 = 25,
        Int32LSB20 = 26,
        Int32LSB24 = 27,
    }

    public readonly record struct AsioChannelDesc(int Index, bool IsInput, string Name, AsioSampleType SampleType, int Group);

    public readonly record struct AsioChannelChoice(string Id, string Label, int Left, int Right)
    {
        public bool IsStereo => Right >= 0;

        static string FormatChannelName(IReadOnlyList<AsioChannelDesc> channels, int index)
        {
            string raw = index >= 0 && index < channels.Count ? channels[index].Name : "";
            return string.IsNullOrWhiteSpace(raw) ? $"Input {index + 1}" : raw.Trim();
        }

        public static List<AsioChannelChoice> BuildInputChoices(IReadOnlyList<AsioChannelDesc> channels)
        {
            var list = new List<AsioChannelChoice>();
            if (channels == null) return list;
            for (int i = 0; i < channels.Count; i++)
            {
                string id = i.ToString(CultureInfo.InvariantCulture);
                list.Add(new AsioChannelChoice(id, $"{i + 1}: {FormatChannelName(channels, i)}", i, -1));
            }
            for (int i = 0; i + 1 < channels.Count; i += 2)
            {
                list.Add(new AsioChannelChoice($"{i}+{i + 1}", I18n.F("%d + %d (stereo)", i + 1, i + 2), i, i + 1));
            }
            return list;
        }

        public static AsioChannelChoice Resolve(IReadOnlyList<AsioChannelDesc> channels, string spec)
        {
            if (channels == null || channels.Count == 0)
                return new AsioChannelChoice("0", "1", 0, -1);

            if (!string.IsNullOrWhiteSpace(spec))
            {
                string trimmed = spec.Trim();
                int plus = trimmed.IndexOf('+');
                if (plus > 0)
                {
                    if (int.TryParse(trimmed.AsSpan(0, plus), NumberStyles.Integer, CultureInfo.InvariantCulture, out int left) &&
                        int.TryParse(trimmed.AsSpan(plus + 1), NumberStyles.Integer, CultureInfo.InvariantCulture, out int right) &&
                        left >= 0 && left < channels.Count && right >= 0 && right < channels.Count && left != right)
                    {
                        return new AsioChannelChoice($"{left}+{right}", I18n.F("%d + %d (stereo)", left + 1, right + 1), left, right);
                    }
                }
                else if (int.TryParse(trimmed, NumberStyles.Integer, CultureInfo.InvariantCulture, out int idx) &&
                         idx >= 0 && idx < channels.Count)
                {
                    return new AsioChannelChoice(idx.ToString(CultureInfo.InvariantCulture), $"{idx + 1}: {FormatChannelName(channels, idx)}", idx, -1);
                }
            }

            return new AsioChannelChoice("0", $"1: {FormatChannelName(channels, 0)}", 0, -1);
        }

        public static List<AsioChannelChoice> BuildOutputChoices(IReadOnlyList<AsioChannelDesc> channels)
        {
            var list = new List<AsioChannelChoice>();
            if (channels == null || channels.Count == 0) return list;
            if (channels.Count == 1)
            {
                string name = string.IsNullOrWhiteSpace(channels[0].Name) ? "Output 1" : channels[0].Name.Trim();
                list.Add(new AsioChannelChoice("0", $"1: {name}", 0, -1));
                return list;
            }
            for (int i = 0; i + 1 < channels.Count; i += 2)
                list.Add(new AsioChannelChoice($"{i}+{i + 1}", I18n.F("%d + %d (stereo)", i + 1, i + 2), i, i + 1));
            return list;
        }

        public static AsioChannelChoice ResolveOutput(IReadOnlyList<AsioChannelDesc> channels, string spec)
        {
            if (channels == null || channels.Count == 0)
                return new AsioChannelChoice("0", "1", 0, -1);

            if (!string.IsNullOrWhiteSpace(spec))
            {
                string trimmed = spec.Trim();
                int plus = trimmed.IndexOf('+');
                if (plus > 0)
                {
                    if (int.TryParse(trimmed.AsSpan(0, plus), NumberStyles.Integer, CultureInfo.InvariantCulture, out int left) &&
                        int.TryParse(trimmed.AsSpan(plus + 1), NumberStyles.Integer, CultureInfo.InvariantCulture, out int right) &&
                        left >= 0 && left < channels.Count && right >= 0 && right < channels.Count && left != right)
                    {
                        return new AsioChannelChoice($"{left}+{right}", I18n.F("%d + %d (stereo)", left + 1, right + 1), left, right);
                    }
                }
                else if (int.TryParse(trimmed, NumberStyles.Integer, CultureInfo.InvariantCulture, out int idx) &&
                         idx >= 0 && idx < channels.Count)
                {
                    string name = string.IsNullOrWhiteSpace(channels[idx].Name) ? $"Output {idx + 1}" : channels[idx].Name.Trim();
                    return new AsioChannelChoice(idx.ToString(CultureInfo.InvariantCulture), $"{idx + 1}: {name}", idx, -1);
                }
            }

            if (channels.Count >= 2)
                return new AsioChannelChoice("0+1", I18n.F("%d + %d (stereo)", 1, 2), 0, 1);

            string name0 = string.IsNullOrWhiteSpace(channels[0].Name) ? "Output 1" : channels[0].Name.Trim();
            return new AsioChannelChoice("0", $"1: {name0}", 0, -1);
        }
    }

    /// <summary>Managed conversions between all 18 Steinberg ASIO sample formats and normalized float [-1, 1].</summary>
    public static class AsioSampleConvert
    {
        const float Inv16 = 1f / 32768f;
        const float Inv18 = 1f / 131072f;
        const float Inv20 = 1f / 524288f;
        const float Inv24 = 1f / 8388608f;
        const float Inv32 = 1f / 2147483648f;

        public static int BytesPerSample(AsioSampleType type) => type switch
        {
            AsioSampleType.Int16MSB or AsioSampleType.Int16LSB => 2,
            AsioSampleType.Int24MSB or AsioSampleType.Int24LSB => 3,
            AsioSampleType.Int32MSB or AsioSampleType.Int32LSB or
            AsioSampleType.Float32MSB or AsioSampleType.Float32LSB or
            AsioSampleType.Int32MSB16 or AsioSampleType.Int32MSB18 or
            AsioSampleType.Int32MSB20 or AsioSampleType.Int32MSB24 or
            AsioSampleType.Int32LSB16 or AsioSampleType.Int32LSB18 or
            AsioSampleType.Int32LSB20 or AsioSampleType.Int32LSB24 => 4,
            AsioSampleType.Float64MSB or AsioSampleType.Float64LSB => 8,
            _ => 0,
        };

        public static bool IsSupported(AsioSampleType type) => BytesPerSample(type) > 0;

        public static void ReadToFloat(AsioSampleType type, byte[] src, float[] dst, int frames)
        {
            int bps = BytesPerSample(type);
            if (bps == 0 || frames <= 0 || src == null || dst == null) return;
            int n = Math.Min(frames, Math.Min(dst.Length, src.Length / bps));
            var span = src.AsSpan();

            switch (type)
            {
                case AsioSampleType.Int16LSB:
                    for (int i = 0; i < n; i++)
                        dst[i] = BinaryPrimitives.ReadInt16LittleEndian(span.Slice(i * 2, 2)) * Inv16;
                    break;
                case AsioSampleType.Int16MSB:
                    for (int i = 0; i < n; i++)
                        dst[i] = BinaryPrimitives.ReadInt16BigEndian(span.Slice(i * 2, 2)) * Inv16;
                    break;
                case AsioSampleType.Int24LSB:
                    for (int i = 0, o = 0; i < n; i++, o += 3)
                        dst[i] = ((src[o] << 8) | (src[o + 1] << 16) | (src[o + 2] << 24)) * Inv32;
                    break;
                case AsioSampleType.Int24MSB:
                    for (int i = 0, o = 0; i < n; i++, o += 3)
                        dst[i] = ((src[o + 2] << 8) | (src[o + 1] << 16) | (src[o] << 24)) * Inv32;
                    break;
                case AsioSampleType.Int32LSB:
                    for (int i = 0; i < n; i++)
                        dst[i] = BinaryPrimitives.ReadInt32LittleEndian(span.Slice(i * 4, 4)) * Inv32;
                    break;
                case AsioSampleType.Int32MSB:
                    for (int i = 0; i < n; i++)
                        dst[i] = BinaryPrimitives.ReadInt32BigEndian(span.Slice(i * 4, 4)) * Inv32;
                    break;
                case AsioSampleType.Float32LSB:
                    for (int i = 0; i < n; i++)
                        dst[i] = BinaryPrimitives.ReadSingleLittleEndian(span.Slice(i * 4, 4));
                    break;
                case AsioSampleType.Float32MSB:
                    for (int i = 0; i < n; i++)
                        dst[i] = BinaryPrimitives.ReadSingleBigEndian(span.Slice(i * 4, 4));
                    break;
                case AsioSampleType.Float64LSB:
                    for (int i = 0; i < n; i++)
                        dst[i] = (float)BinaryPrimitives.ReadDoubleLittleEndian(span.Slice(i * 8, 8));
                    break;
                case AsioSampleType.Float64MSB:
                    for (int i = 0; i < n; i++)
                        dst[i] = (float)BinaryPrimitives.ReadDoubleBigEndian(span.Slice(i * 8, 8));
                    break;
                case AsioSampleType.Int32LSB16:
                    for (int i = 0; i < n; i++)
                        dst[i] = ((BinaryPrimitives.ReadInt32LittleEndian(span.Slice(i * 4, 4)) << 16) >> 16) * Inv16;
                    break;
                case AsioSampleType.Int32MSB16:
                    for (int i = 0; i < n; i++)
                        dst[i] = ((BinaryPrimitives.ReadInt32BigEndian(span.Slice(i * 4, 4)) << 16) >> 16) * Inv16;
                    break;
                case AsioSampleType.Int32LSB18:
                    for (int i = 0; i < n; i++)
                        dst[i] = ((BinaryPrimitives.ReadInt32LittleEndian(span.Slice(i * 4, 4)) << 14) >> 14) * Inv18;
                    break;
                case AsioSampleType.Int32MSB18:
                    for (int i = 0; i < n; i++)
                        dst[i] = ((BinaryPrimitives.ReadInt32BigEndian(span.Slice(i * 4, 4)) << 14) >> 14) * Inv18;
                    break;
                case AsioSampleType.Int32LSB20:
                    for (int i = 0; i < n; i++)
                        dst[i] = ((BinaryPrimitives.ReadInt32LittleEndian(span.Slice(i * 4, 4)) << 12) >> 12) * Inv20;
                    break;
                case AsioSampleType.Int32MSB20:
                    for (int i = 0; i < n; i++)
                        dst[i] = ((BinaryPrimitives.ReadInt32BigEndian(span.Slice(i * 4, 4)) << 12) >> 12) * Inv20;
                    break;
                case AsioSampleType.Int32LSB24:
                    for (int i = 0; i < n; i++)
                        dst[i] = ((BinaryPrimitives.ReadInt32LittleEndian(span.Slice(i * 4, 4)) << 8) >> 8) * Inv24;
                    break;
                case AsioSampleType.Int32MSB24:
                    for (int i = 0; i < n; i++)
                        dst[i] = ((BinaryPrimitives.ReadInt32BigEndian(span.Slice(i * 4, 4)) << 8) >> 8) * Inv24;
                    break;
            }
        }

        static double ClampUnit(float value)
        {
            if (!float.IsFinite(value)) return 0.0;
            return Math.Clamp((double)value, -1.0, 1.0);
        }

        static int ScaleSigned(float value, double halfRange)
        {
            double scaled = Math.Round(ClampUnit(value) * halfRange);
            return (int)Math.Clamp(scaled, -halfRange, halfRange - 1.0);
        }

        public static void WriteFromFloat(AsioSampleType type, float[] src, byte[] dst, int frames)
        {
            int bps = BytesPerSample(type);
            if (bps == 0 || frames <= 0 || src == null || dst == null) return;
            int n = Math.Min(frames, Math.Min(src.Length, dst.Length / bps));
            var span = dst.AsSpan();

            switch (type)
            {
                case AsioSampleType.Int16LSB:
                    for (int i = 0; i < n; i++)
                        BinaryPrimitives.WriteInt16LittleEndian(span.Slice(i * 2, 2), (short)ScaleSigned(src[i], 32768.0));
                    break;
                case AsioSampleType.Int16MSB:
                    for (int i = 0; i < n; i++)
                        BinaryPrimitives.WriteInt16BigEndian(span.Slice(i * 2, 2), (short)ScaleSigned(src[i], 32768.0));
                    break;
                case AsioSampleType.Int24LSB:
                    for (int i = 0, o = 0; i < n; i++, o += 3)
                    {
                        int v = ScaleSigned(src[i], 8388608.0);
                        dst[o] = (byte)(v & 0xFF);
                        dst[o + 1] = (byte)((v >> 8) & 0xFF);
                        dst[o + 2] = (byte)((v >> 16) & 0xFF);
                    }
                    break;
                case AsioSampleType.Int24MSB:
                    for (int i = 0, o = 0; i < n; i++, o += 3)
                    {
                        int v = ScaleSigned(src[i], 8388608.0);
                        dst[o] = (byte)((v >> 16) & 0xFF);
                        dst[o + 1] = (byte)((v >> 8) & 0xFF);
                        dst[o + 2] = (byte)(v & 0xFF);
                    }
                    break;
                case AsioSampleType.Int32LSB:
                    for (int i = 0; i < n; i++)
                        BinaryPrimitives.WriteInt32LittleEndian(span.Slice(i * 4, 4), ScaleSigned(src[i], 2147483648.0));
                    break;
                case AsioSampleType.Int32MSB:
                    for (int i = 0; i < n; i++)
                        BinaryPrimitives.WriteInt32BigEndian(span.Slice(i * 4, 4), ScaleSigned(src[i], 2147483648.0));
                    break;
                case AsioSampleType.Float32LSB:
                    for (int i = 0; i < n; i++)
                        BinaryPrimitives.WriteSingleLittleEndian(span.Slice(i * 4, 4), (float)ClampUnit(src[i]));
                    break;
                case AsioSampleType.Float32MSB:
                    for (int i = 0; i < n; i++)
                        BinaryPrimitives.WriteSingleBigEndian(span.Slice(i * 4, 4), (float)ClampUnit(src[i]));
                    break;
                case AsioSampleType.Float64LSB:
                    for (int i = 0; i < n; i++)
                        BinaryPrimitives.WriteDoubleLittleEndian(span.Slice(i * 8, 8), ClampUnit(src[i]));
                    break;
                case AsioSampleType.Float64MSB:
                    for (int i = 0; i < n; i++)
                        BinaryPrimitives.WriteDoubleBigEndian(span.Slice(i * 8, 8), ClampUnit(src[i]));
                    break;
                case AsioSampleType.Int32LSB16:
                    for (int i = 0; i < n; i++)
                        BinaryPrimitives.WriteInt32LittleEndian(span.Slice(i * 4, 4), ScaleSigned(src[i], 32768.0));
                    break;
                case AsioSampleType.Int32MSB16:
                    for (int i = 0; i < n; i++)
                        BinaryPrimitives.WriteInt32BigEndian(span.Slice(i * 4, 4), ScaleSigned(src[i], 32768.0));
                    break;
                case AsioSampleType.Int32LSB18:
                    for (int i = 0; i < n; i++)
                        BinaryPrimitives.WriteInt32LittleEndian(span.Slice(i * 4, 4), ScaleSigned(src[i], 131072.0));
                    break;
                case AsioSampleType.Int32MSB18:
                    for (int i = 0; i < n; i++)
                        BinaryPrimitives.WriteInt32BigEndian(span.Slice(i * 4, 4), ScaleSigned(src[i], 131072.0));
                    break;
                case AsioSampleType.Int32LSB20:
                    for (int i = 0; i < n; i++)
                        BinaryPrimitives.WriteInt32LittleEndian(span.Slice(i * 4, 4), ScaleSigned(src[i], 524288.0));
                    break;
                case AsioSampleType.Int32MSB20:
                    for (int i = 0; i < n; i++)
                        BinaryPrimitives.WriteInt32BigEndian(span.Slice(i * 4, 4), ScaleSigned(src[i], 524288.0));
                    break;
                case AsioSampleType.Int32LSB24:
                    for (int i = 0; i < n; i++)
                        BinaryPrimitives.WriteInt32LittleEndian(span.Slice(i * 4, 4), ScaleSigned(src[i], 8388608.0));
                    break;
                case AsioSampleType.Int32MSB24:
                    for (int i = 0; i < n; i++)
                        BinaryPrimitives.WriteInt32BigEndian(span.Slice(i * 4, 4), ScaleSigned(src[i], 8388608.0));
                    break;
            }
        }
    }

    /// <summary>Lock-free single-producer / single-consumer ring buffer for stereo audio frames.</summary>
    public sealed class AsioRingBuffer
    {
        readonly Vector2[] _buf;
        readonly int _mask;
        int _read;
        int _write;
        long _dropped;

        public AsioRingBuffer(int capacity = 16384)
        {
            int cap = 1;
            int minCap = Math.Max(capacity, 1);
            while (cap < minCap) cap <<= 1;
            _buf = new Vector2[cap];
            _mask = cap - 1;
        }

        public int Capacity => _buf.Length;
        public int Available => Math.Max(0, Volatile.Read(ref _write) - Volatile.Read(ref _read));
        public long Dropped => Interlocked.Read(ref _dropped);

        public void WriteStereo(Vector2[] frames, int count)
        {
            if (frames == null || count <= 0) return;
            int n = Math.Min(count, frames.Length);
            int w = Volatile.Read(ref _write);
            int r = Volatile.Read(ref _read);
            int free = _buf.Length - (w - r);
            if (free <= 0)
            {
                Interlocked.Add(ref _dropped, n);
                return;
            }
            int toWrite = Math.Min(n, free);
            for (int i = 0; i < toWrite; i++)
                _buf[(w + i) & _mask] = frames[i];
            Volatile.Write(ref _write, w + toWrite);
            if (toWrite < n) Interlocked.Add(ref _dropped, n - toWrite);
        }

        public void WriteMono(float[] mono, int count)
        {
            if (mono == null || count <= 0) return;
            int n = Math.Min(count, mono.Length);
            int w = Volatile.Read(ref _write);
            int r = Volatile.Read(ref _read);
            int free = _buf.Length - (w - r);
            if (free <= 0)
            {
                Interlocked.Add(ref _dropped, n);
                return;
            }
            int toWrite = Math.Min(n, free);
            for (int i = 0; i < toWrite; i++)
            {
                float s = mono[i];
                _buf[(w + i) & _mask] = new Vector2(s, s);
            }
            Volatile.Write(ref _write, w + toWrite);
            if (toWrite < n) Interlocked.Add(ref _dropped, n - toWrite);
        }

        public void WriteStereo(float[] left, float[] right, int count)
        {
            if (left == null || right == null || count <= 0) return;
            int n = Math.Min(count, Math.Min(left.Length, right.Length));
            int w = Volatile.Read(ref _write);
            int r = Volatile.Read(ref _read);
            int free = _buf.Length - (w - r);
            if (free <= 0)
            {
                Interlocked.Add(ref _dropped, n);
                return;
            }
            int toWrite = Math.Min(n, free);
            for (int i = 0; i < toWrite; i++)
                _buf[(w + i) & _mask] = new Vector2(left[i], right[i]);
            Volatile.Write(ref _write, w + toWrite);
            if (toWrite < n) Interlocked.Add(ref _dropped, n - toWrite);
        }

        public int Read(Vector2[] dst, int maxCount)
        {
            if (dst == null || maxCount <= 0) return 0;
            int r = Volatile.Read(ref _read);
            int w = Volatile.Read(ref _write);
            int avail = w - r;
            if (avail <= 0) return 0;
            int toRead = Math.Min(Math.Min(maxCount, dst.Length), avail);
            for (int i = 0; i < toRead; i++)
                dst[i] = _buf[(r + i) & _mask];
            Volatile.Write(ref _read, r + toRead);
            return toRead;
        }

        public int Read(Vector2[] dst) => Read(dst, dst?.Length ?? 0);

        public void Clear()
        {
            Volatile.Write(ref _read, Volatile.Read(ref _write));
            Interlocked.Exchange(ref _dropped, 0);
        }
    }
}
