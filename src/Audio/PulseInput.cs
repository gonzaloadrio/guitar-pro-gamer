using System;
using System.Diagnostics;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace GuitarProGamer
{
    // On Linux the server can restore a different capture source from the one
    // requested by Godot. Never change the system default or another client's stream.
    internal static class PulseInput
    {
        const string Pactl = "/usr/bin/pactl";
        public static bool Available => System.IO.File.Exists(Pactl);

        internal static (uint index, uint source)? FindCapture(string json, int pid)
        {
            using var doc = JsonDocument.Parse(json);
            foreach (var stream in doc.RootElement.EnumerateArray())
            {
                if (!stream.TryGetProperty("properties", out var props) ||
                    !props.TryGetProperty("application.process.id", out var id) || id.ToString() != pid.ToString()) continue;
                return (stream.GetProperty("index").GetUInt32(), stream.GetProperty("source").GetUInt32());
            }
            return null;
        }

        static async Task<string> Run(CancellationToken token, params string[] args)
        {
            token.ThrowIfCancellationRequested();
            using var proc = new Process();
            proc.StartInfo = new ProcessStartInfo(Pactl) { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true };
            foreach (var arg in args) proc.StartInfo.ArgumentList.Add(arg);
            proc.Start();
            using var registration = token.Register(() => { try { proc.Kill(); } catch (InvalidOperationException) { } });
            var output = proc.StandardOutput.ReadToEndAsync(token);
            var errors = proc.StandardError.ReadToEndAsync(token);
            await proc.WaitForExitAsync(token);
            if (proc.ExitCode != 0) throw new InvalidOperationException((await errors).Trim());
            return await output;
        }

        public static async Task<(bool? verified, string message)> Route(string name, CancellationToken token)
        {
            bool mismatch = false;
            try
            {
                // Wait for the driver to finish opening the stream before inspecting it.
                await Task.Delay(300, token);
                using var sources = JsonDocument.Parse(await Run(token, "-f", "json", "list", "sources"));
                var target = sources.RootElement.EnumerateArray().FirstOrDefault(s => s.GetProperty("name").GetString() == name);
                if (target.ValueKind == JsonValueKind.Undefined) return (false, "source unavailable");
                uint wanted = target.GetProperty("index").GetUInt32();
                for (int attempt = 0; attempt < 5; attempt++)
                {
                    var stream = FindCapture(await Run(token, "-f", "json", "list", "source-outputs"), Environment.ProcessId);
                    if (stream is { } current)
                    {
                        if (current.source == wanted) return (true, $"stream {current.index} verified on source {wanted}");
                        mismatch = true;
                        await Run(token, "move-source-output", current.index.ToString(), name);
                    }
                    await Task.Delay(160, token);
                }
                return (false, "selected capture source could not be verified");
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                // Older Pulse installations may lack pactl or JSON support.
                return (mismatch ? false : null, ex.Message);
            }
        }
    }
}
