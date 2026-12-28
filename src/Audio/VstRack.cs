using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using Godot;
using OwnVST3Host;
using OwnVST3Host.NativeWindow;

namespace GuitarProGamer
{
    /// <summary>Serializable configuration of a single VST3 rack slot.</summary>
    public sealed class VstSlotConfig
    {
        public string Path = "";
        public string Name = "";
        public bool Enabled = true;
        public string StateB64 = "";
    }

    /// <summary>UI snapshot of a loaded or loading VST3 rack slot.</summary>
    public sealed class VstSlotInfo
    {
        public int Index;
        public string Id = "";
        public string Path = "";
        public string Name = "";
        public string Vendor = "";
        public bool Enabled;
        public bool Loading;
        public bool Ready;
        public string Error = "";
        public bool EditorOpen;
        public int LatencySamples;
    }

    /// <summary>Thread-safe, zero-allocation real-time chain of VST3 (and macOS AudioUnit) plugins.
    /// Audio callbacks read an immutable volatile snapshot and use pre-allocated ping-pong stereo buffers.</summary>
    public sealed class VstRack : IDisposable
    {
        sealed class Slot
        {
            public readonly string Id = Guid.NewGuid().ToString("N");
            public string Path = "", Name = "", Vendor = "", Error = "";
            public volatile bool Enabled = true;
            public volatile bool Loading;
            public volatile bool Disposed;
            public volatile bool StateDirty;
            public volatile ThreadedVst3Wrapper Wrapper;
            public VstEditorController Editor;
            public byte[] CachedState;
            public double SampleRate;
            public int MaxBlockSize;

            public bool IsReady => !Disposed && Wrapper is { IsReady: true };
            public bool IsEditorOpen => Editor is { IsOpen: true };
            public int LatencySamples => Wrapper?.LatencySamples ?? 0;

            public VstSlotInfo ToInfo(int index) => new()
            {
                Index = index,
                Id = Id,
                Path = Path,
                Name = Name,
                Vendor = Vendor,
                Enabled = Enabled,
                Loading = Loading,
                Ready = IsReady,
                Error = Error,
                EditorOpen = IsEditorOpen,
                LatencySamples = LatencySamples,
            };
        }

        static bool? _supported;
        public static bool IsSupported
        {
            get
            {
                if (_supported.HasValue) return _supported.Value;
                try { _supported = PluginScanner.IsSupported; }
                catch { _supported = false; }
                return _supported.Value;
            }
        }

        readonly object _gate = new();
        readonly List<Slot> _slots = new();
        Slot[] _active = Array.Empty<Slot>();
        volatile bool _bypassBaseAmp;
        volatile bool _disposed;

        double _sampleRate = 48000.0;
        int _maxBlockSize = 4096;
        double _lastBpm = 120.0;
        bool _lastPlaying;

        // Pre-allocated ping-pong stereo buffers touched ONLY on the audio thread (or before audio starts).
        float[] _pingL = new float[4096];
        float[] _pingR = new float[4096];
        float[] _pongL = new float[4096];
        float[] _pongR = new float[4096];
        readonly float[][] _inPair = new float[2][];
        readonly float[][] _outPair = new float[2][];

        int _version;
        public int Version => Volatile.Read(ref _version);
        public bool BypassBaseAmp { get => _bypassBaseAmp; set => _bypassBaseAmp = value; }
        public double SampleRate => Volatile.Read(ref _sampleRate);
        public int SlotCount { get { lock (_gate) return _slots.Count; } }

        public bool HasActiveSlots
        {
            get
            {
                var arr = Volatile.Read(ref _active);
                for (int i = 0; i < arr.Length; i++)
                    if (arr[i].Enabled && arr[i].IsReady) return true;
                return false;
            }
        }

        public int TotalLatencySamples
        {
            get
            {
                var arr = Volatile.Read(ref _active);
                int sum = 0;
                for (int i = 0; i < arr.Length; i++)
                    if (arr[i].Enabled && arr[i].IsReady) sum += Math.Max(0, arr[i].LatencySamples);
                return sum;
            }
        }

        public bool ConsumeAnyDirtyState()
        {
            bool any = false;
            lock (_gate)
            {
                for (int i = 0; i < _slots.Count; i++)
                {
                    if (_slots[i].StateDirty) { _slots[i].StateDirty = false; any = true; }
                }
            }
            return any;
        }

        public VstRack()
        {
            _inPair[0] = _pingL; _inPair[1] = _pingR;
            _outPair[0] = _pongL; _outPair[1] = _pongR;
        }

        void Publish()
        {
            Slot[] snap;
            lock (_gate) snap = _slots.ToArray();
            Volatile.Write(ref _active, snap);
            Interlocked.Increment(ref _version);
        }

        public List<VstSlotInfo> SnapshotInfo()
        {
            lock (_gate)
            {
                var list = new List<VstSlotInfo>(_slots.Count);
                for (int i = 0; i < _slots.Count; i++) list.Add(_slots[i].ToInfo(i));
                return list;
            }
        }

        // ---------------------------------------------------------------- discovery

        public static async Task<IReadOnlyList<PluginDescriptor>> ScanPluginsAsync(CancellationToken ct = default)
        {
            if (!IsSupported) return Array.Empty<PluginDescriptor>();
            try
            {
                var found = await PluginScanner.ScanAsync(PluginFormat.All, ScanMode.Fast, null, ct).ConfigureAwait(false);
                return found
                    .OrderBy(p => p.IsInstrument ? 1 : 0)
                    .ThenBy(p => p.Name, StringComparer.OrdinalIgnoreCase)
                    .ToList();
            }
            catch (Exception ex)
            {
                GD.PushWarning($"[vst3] plugin scan failed: {ex.Message}");
                return Array.Empty<PluginDescriptor>();
            }
        }

        public static string DefaultPluginName(string path)
        {
            if (string.IsNullOrWhiteSpace(path)) return "VST3";
            if (path.StartsWith("AudioUnit:", StringComparison.OrdinalIgnoreCase))
                return path.Substring("AudioUnit:".Length);
            string trimmed = path.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            string name = Path.GetFileNameWithoutExtension(trimmed);
            return string.IsNullOrEmpty(name) ? trimmed : name;
        }

        // ---------------------------------------------------------------- audio config & lifecycle

        /// <summary>Updates sample rate and max block size. Call on UI thread; reinitializes loaded plugins if needed.</summary>
        public void ConfigureAudio(double sampleRate, int blockSize)
        {
            if (sampleRate <= 0) sampleRate = 48000.0;
            int maxBlock = Math.Max(blockSize, 4096);
            bool rateChanged = Math.Abs(sampleRate - _sampleRate) > 1.0;
            bool blockGrew = maxBlock > _maxBlockSize;
            Volatile.Write(ref _sampleRate, sampleRate);
            _maxBlockSize = maxBlock;

            if (!rateChanged && !blockGrew) return;

            List<Slot> needReinit;
            lock (_gate)
            {
                needReinit = _slots.Where(s => !s.Disposed && !s.Loading && s.Wrapper != null &&
                    (Math.Abs(s.SampleRate - sampleRate) > 1.0 || maxBlock > s.MaxBlockSize)).ToList();
            }
            foreach (var s in needReinit) _ = ReinitializeSlotAsync(s, sampleRate, maxBlock);
        }

        async Task ReinitializeSlotAsync(Slot slot, double sampleRate, int maxBlock)
        {
            if (slot.Disposed || _disposed) return;
            var oldWrapper = slot.Wrapper;
            bool wasEditorOpen = slot.IsEditorOpen;
            if (slot.Editor != null)
            {
                try { slot.Editor.Dispose(); } catch { }
                slot.Editor = null;
            }
            slot.Loading = true;
            slot.Wrapper = null;
            Publish();

            if (oldWrapper != null)
            {
                try
                {
                    var st = await oldWrapper.GetStateAsync().ConfigureAwait(false);
                    if (st != null && st.Length > 0) slot.CachedState = st;
                }
                catch { }
                try { await oldWrapper.DisposeAsync().ConfigureAwait(false); } catch { }
            }

            if (slot.Disposed || _disposed) return;
            await LoadIntoSlotAsync(slot, sampleRate, maxBlock).ConfigureAwait(false);
            if (wasEditorOpen && slot.IsReady && !slot.Disposed)
                Callable.From(() => _ = OpenEditorForSlotAsync(slot)).CallDeferred();
        }

        public async Task<VstSlotInfo> AddPluginAsync(string path, string displayName = "", bool enabled = true, byte[] initialState = null)
        {
            if (_disposed || string.IsNullOrWhiteSpace(path)) return null;
            var slot = new Slot
            {
                Path = path,
                Name = string.IsNullOrWhiteSpace(displayName) ? DefaultPluginName(path) : displayName,
                Enabled = enabled,
                Loading = true,
                CachedState = initialState,
            };
            lock (_gate) _slots.Add(slot);
            Publish();

            await LoadIntoSlotAsync(slot, _sampleRate, _maxBlockSize).ConfigureAwait(false);
            lock (_gate)
            {
                int idx = _slots.IndexOf(slot);
                return idx >= 0 ? slot.ToInfo(idx) : null;
            }
        }

        async Task LoadIntoSlotAsync(Slot slot, double sampleRate, int maxBlock)
        {
            if (!IsSupported)
            {
                slot.Error = "VST3 host unavailable";
                slot.Loading = false;
                Publish();
                return;
            }
            ThreadedVst3Wrapper w = null;
            try
            {
                w = new ThreadedVst3Wrapper();
                bool loaded = await w.LoadPluginAsync(slot.Path).ConfigureAwait(false);
                if (!loaded || w.State == VstPluginState.Error || slot.Disposed || _disposed)
                {
                    slot.Error = "Could not load plugin";
                    await w.DisposeAsync().ConfigureAwait(false);
                    slot.Loading = false;
                    Publish();
                    return;
                }
                bool ready = await w.InitializeAsync(sampleRate, maxBlock).ConfigureAwait(false);
                if (!ready || !w.IsReady || slot.Disposed || _disposed)
                {
                    slot.Error = "Could not initialize plugin";
                    await w.DisposeAsync().ConfigureAwait(false);
                    slot.Loading = false;
                    Publish();
                    return;
                }
                if (slot.CachedState != null && slot.CachedState.Length > 0)
                {
                    try { await w.SetStateAsync(slot.CachedState).ConfigureAwait(false); }
                    catch { }
                }
                try
                {
                    string n = await w.GetNameAsync().ConfigureAwait(false);
                    if (!string.IsNullOrWhiteSpace(n)) slot.Name = n;
                    string v = await w.GetVendorAsync().ConfigureAwait(false);
                    if (!string.IsNullOrWhiteSpace(v)) slot.Vendor = v;
                }
                catch { }

                w.SetBypass(!slot.Enabled);
                w.SetTempo(_lastBpm);
                w.SetTransportState(_lastPlaying);
                w.PluginEvent += (_, ev) =>
                {
                    if (ev.Type is HostEventType.ParameterEdited or HostEventType.StateDirty or HostEventType.EditorClosed)
                    {
                        slot.StateDirty = true;
                        Interlocked.Increment(ref _version);
                    }
                    else if (ev.Type == HostEventType.LatencyChanged)
                    {
                        Interlocked.Increment(ref _version);
                    }
                };

                slot.SampleRate = sampleRate;
                slot.MaxBlockSize = maxBlock;
                slot.Error = "";
                slot.Wrapper = w;
                slot.Loading = false;
                Publish();
                GD.Print($"[vst3] loaded '{slot.Name}' ({slot.Vendor}) rate={sampleRate:F0} Hz lat={w.LatencySamples} smp");
            }
            catch (Exception ex)
            {
                slot.Error = ex.Message;
                slot.Loading = false;
                if (w != null) { try { await w.DisposeAsync().ConfigureAwait(false); } catch { } }
                Publish();
                GD.PushWarning($"[vst3] failed loading '{slot.Path}': {ex.Message}");
            }
        }

        public async Task RemoveSlotAsync(string id)
        {
            Slot target = null;
            lock (_gate)
            {
                int idx = _slots.FindIndex(s => s.Id == id);
                if (idx >= 0) { target = _slots[idx]; _slots.RemoveAt(idx); }
            }
            if (target == null) return;
            target.Disposed = true;
            Publish();
            await DisposeSlotAsync(target).ConfigureAwait(false);
        }

        public void MoveSlot(string id, int delta)
        {
            if (delta == 0) return;
            lock (_gate)
            {
                int idx = _slots.FindIndex(s => s.Id == id);
                int dst = idx + delta;
                if (idx < 0 || dst < 0 || dst >= _slots.Count) return;
                (_slots[idx], _slots[dst]) = (_slots[dst], _slots[idx]);
            }
            Publish();
        }

        public void SetSlotEnabled(string id, bool enabled)
        {
            Slot target = null;
            lock (_gate) target = _slots.FirstOrDefault(s => s.Id == id);
            if (target == null) return;
            target.Enabled = enabled;
            target.Wrapper?.SetBypass(!enabled);
            Interlocked.Increment(ref _version);
        }

        /// <summary>Opens or closes the plugin's native GUI window. Must be called on the UI thread.</summary>
        public async Task ToggleEditorAsync(string id)
        {
            Slot target = null;
            lock (_gate) target = _slots.FirstOrDefault(s => s.Id == id);
            if (target == null || !target.IsReady) return;
            if (target.IsEditorOpen)
            {
                try { target.Editor.CloseEditor(); } catch { }
                try
                {
                    var st = await target.Wrapper.GetStateAsync().ConfigureAwait(false);
                    if (st != null && st.Length > 0) target.CachedState = st;
                }
                catch { }
                target.StateDirty = true;
                Interlocked.Increment(ref _version);
                return;
            }
            await OpenEditorForSlotAsync(target);
        }

        async Task OpenEditorForSlotAsync(Slot target)
        {
            var w = target.Wrapper;
            if (w == null || !w.IsReady || target.Disposed) return;
            try
            {
                target.Editor?.Dispose();
                target.Editor = new VstEditorController(w);
                await target.Editor.OpenEditorAsync(target.Name);
                Interlocked.Increment(ref _version);
            }
            catch (Exception ex)
            {
                GD.PushWarning($"[vst3] open editor '{target.Name}' failed: {ex.Message}");
                try { target.Editor?.Dispose(); } catch { }
                target.Editor = null;
                Interlocked.Increment(ref _version);
            }
        }

        /// <summary>Lock-free transport sync (BPM + play state) for tempo-synced delays and modulation.</summary>
        public void SetTransport(double bpm, bool playing)
        {
            bpm = Math.Clamp(bpm, 20.0, 360.0);
            bool bpmChanged = Math.Abs(bpm - _lastBpm) > 0.25;
            bool playChanged = playing != _lastPlaying;
            if (!bpmChanged && !playChanged) return;
            _lastBpm = bpm;
            _lastPlaying = playing;
            var arr = Volatile.Read(ref _active);
            for (int i = 0; i < arr.Length; i++)
            {
                var w = arr[i].Wrapper;
                if (w == null || !w.IsReady) continue;
                if (bpmChanged) w.SetTempo(bpm);
                if (playChanged) w.SetTransportState(playing);
            }
        }

        // ---------------------------------------------------------------- persistence

        public async Task<List<VstSlotConfig>> CaptureConfigsAsync()
        {
            List<Slot> copy;
            lock (_gate) copy = _slots.ToList();
            var result = new List<VstSlotConfig>(copy.Count);
            foreach (var s in copy)
            {
                byte[] st = s.CachedState;
                var w = s.Wrapper;
                if (w != null && w.IsReady && !s.Disposed)
                {
                    try
                    {
                        var live = await w.GetStateAsync().ConfigureAwait(false);
                        if (live != null && live.Length > 0) { st = live; s.CachedState = live; }
                    }
                    catch { }
                }
                result.Add(new VstSlotConfig
                {
                    Path = s.Path,
                    Name = s.Name,
                    Enabled = s.Enabled,
                    StateB64 = st != null && st.Length > 0 ? Convert.ToBase64String(st) : "",
                });
            }
            return result;
        }

        /// <summary>Synchronous snapshot using latest cached plugin states (safe for fast app shutdown).</summary>
        public List<VstSlotConfig> CaptureCachedConfigs()
        {
            lock (_gate)
            {
                return _slots.Select(s => new VstSlotConfig
                {
                    Path = s.Path,
                    Name = s.Name,
                    Enabled = s.Enabled,
                    StateB64 = s.CachedState != null && s.CachedState.Length > 0 ? Convert.ToBase64String(s.CachedState) : "",
                }).ToList();
            }
        }

        public async Task LoadConfigsAsync(List<VstSlotConfig> configs)
        {
            await ClearAsync().ConfigureAwait(false);
            if (configs == null || configs.Count == 0 || _disposed) return;
            foreach (var c in configs)
            {
                if (_disposed || string.IsNullOrWhiteSpace(c.Path)) continue;
                byte[] state = null;
                if (!string.IsNullOrEmpty(c.StateB64))
                {
                    try { state = Convert.FromBase64String(c.StateB64); } catch { state = null; }
                }
                await AddPluginAsync(c.Path, c.Name, c.Enabled, state).ConfigureAwait(false);
            }
        }

        public async Task ClearAsync()
        {
            List<Slot> old;
            lock (_gate)
            {
                old = _slots.ToList();
                _slots.Clear();
            }
            foreach (var s in old) s.Disposed = true;
            Publish();
            foreach (var s in old) await DisposeSlotAsync(s).ConfigureAwait(false);
        }

        public static JsonArray ToJson(IEnumerable<VstSlotConfig> configs)
        {
            var arr = new JsonArray();
            if (configs == null) return arr;
            foreach (var c in configs)
            {
                if (string.IsNullOrWhiteSpace(c.Path)) continue;
                var o = new JsonObject
                {
                    ["path"] = c.Path,
                    ["name"] = c.Name ?? "",
                    ["enabled"] = c.Enabled,
                };
                if (!string.IsNullOrEmpty(c.StateB64)) o["state"] = c.StateB64;
                arr.Add(o);
            }
            return arr;
        }

        public static List<VstSlotConfig> FromJson(JsonNode node)
        {
            var list = new List<VstSlotConfig>();
            if (node is not JsonArray arr) return list;
            foreach (var item in arr)
            {
                if (item is not JsonObject o) continue;
                string path = o["path"]?.ToString() ?? "";
                if (string.IsNullOrWhiteSpace(path)) continue;
                bool enabled = o["enabled"] == null || (o["enabled"].AsValue().TryGetValue<bool>(out bool b) ? b : true);
                list.Add(new VstSlotConfig
                {
                    Path = path,
                    Name = o["name"]?.ToString() ?? DefaultPluginName(path),
                    Enabled = enabled,
                    StateB64 = o["state"]?.ToString() ?? "",
                });
            }
            return list;
        }

        // ---------------------------------------------------------------- real-time audio thread

        /// <summary>Processes stereo buffers in-place through all enabled ready plugins.
        /// Allocation-free and lock-free on the audio thread. Returns true if at least one plugin processed audio.</summary>
        public bool Process(float[] ioL, float[] ioR, int frames)
        {
            if (frames <= 0 || ioL == null) return false;
            var arr = Volatile.Read(ref _active);
            if (arr.Length == 0) return false;

            bool any = false;
            for (int i = 0; i < arr.Length; i++)
                if (arr[i].Enabled && arr[i].IsReady) { any = true; break; }
            if (!any) return false;

            if (_pingL.Length < frames)
            {
                int sz = Math.Max(frames, 4096);
                _pingL = new float[sz]; _pingR = new float[sz];
                _pongL = new float[sz]; _pongR = new float[sz];
                _inPair[0] = _pingL; _inPair[1] = _pingR;
                _outPair[0] = _pongL; _outPair[1] = _pongR;
            }

            Array.Copy(ioL, 0, _pingL, 0, frames);
            if (ioR != null) Array.Copy(ioR, 0, _pingR, 0, frames);
            else Array.Copy(ioL, 0, _pingR, 0, frames);

            float[][] curIn = _inPair;
            float[][] curOut = _outPair;
            bool processedAny = false;

            for (int i = 0; i < arr.Length; i++)
            {
                var slot = arr[i];
                if (!slot.Enabled) continue;
                var w = slot.Wrapper;
                if (w == null || !w.IsReady) continue;
                if (w.ProcessAudio(curIn, curOut, 2, frames))
                {
                    (curIn, curOut) = (curOut, curIn);
                    processedAny = true;
                }
            }

            if (!processedAny) return false;

            float[] resL = curIn[0], resR = curIn[1];
            if (ioR != null)
            {
                for (int i = 0; i < frames; i++)
                {
                    float l = resL[i], r = resR[i];
                    ioL[i] = float.IsFinite(l) ? l : 0f;
                    ioR[i] = float.IsFinite(r) ? r : 0f;
                }
            }
            else
            {
                for (int i = 0; i < frames; i++)
                {
                    float m = (resL[i] + resR[i]) * 0.5f;
                    ioL[i] = float.IsFinite(m) ? m : 0f;
                }
            }
            return true;
        }

        // ---------------------------------------------------------------- cleanup

        static async Task DisposeSlotAsync(Slot s)
        {
            if (s.Editor != null)
            {
                try { s.Editor.Dispose(); } catch { }
                s.Editor = null;
            }
            var w = s.Wrapper;
            s.Wrapper = null;
            if (w != null)
            {
                try { await w.DisposeAsync().ConfigureAwait(false); } catch { }
            }
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            List<Slot> all;
            lock (_gate)
            {
                all = _slots.ToList();
                _slots.Clear();
            }
            foreach (var s in all) s.Disposed = true;
            Volatile.Write(ref _active, Array.Empty<Slot>());
            foreach (var s in all)
            {
                if (s.Editor != null) { try { s.Editor.Dispose(); } catch { } s.Editor = null; }
                var w = s.Wrapper;
                s.Wrapper = null;
                if (w != null) { try { w.Dispose(); } catch { } }
            }
        }
    }
}
