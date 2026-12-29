using System;
using System.IO;
using Ww2Ogg.Core;

namespace GuitarProGamer
{
    /// <summary>Pure-C# Wwise Vorbis (.wem) to standard Ogg Vorbis (.ogg) repackager backed by Ww2Ogg.Core.</summary>
    internal static class WemDecoder
    {
        public static bool TryConvertToOgg(Stream wemStream, string oggPath, out string error, Func<bool> cancelled = null)
        {
            error = "";
            if (wemStream == null || !wemStream.CanSeek)
            {
                error = "WEM stream must be readable and seekable.";
                return false;
            }

            (string name, CodebookLibrary codebooks, bool inline, bool fullSetup)[] attempts;
            try
            {
                attempts = new[]
                {
                    ("aoTuV", CodebookLibrary.AoTuV, false, false),
                    ("default", CodebookLibrary.Default, false, false),
                    ("inline", new CodebookLibrary(), true, false),
                    ("full-setup", new CodebookLibrary(), true, true),
                };
            }
            catch (Exception ex) when (ex is WemException or IOException)
            {
                error = ex.Message;
                return false;
            }

            string lastErr = "Unsupported WEM audio format.";
            foreach (var (name, codebooks, inline, fullSetup) in attempts)
            {
                if (cancelled?.Invoke() == true)
                {
                    error = "cancelled";
                    return false;
                }

                try
                {
                    wemStream.Position = 0;
                    using var mem = new MemoryStream();
                    var converter = new WwiseRiffVorbis(wemStream, codebooks, inlineCodebooks: inline, fullSetup: fullSetup);
                    converter.GenerateOgg(mem);
                    if (mem.Length < 64)
                    {
                        lastErr = $"{name}: output Ogg stream too short.";
                        continue;
                    }
                    VorbisValidator.Validate(mem);
                    mem.Position = 0;
                    using (var outFile = File.Create(oggPath))
                        mem.CopyTo(outFile);
                    return true;
                }
                catch (Exception ex) when (ex is WemException or IOException or InvalidDataException or ArgumentException or IndexOutOfRangeException)
                {
                    lastErr = $"{name}: {ex.Message}";
                    try { if (File.Exists(oggPath)) File.Delete(oggPath); } catch { }
                }
            }

            error = lastErr;
            return false;
        }
    }
}
