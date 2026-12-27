using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace GuitarProGamer
{
    // Only the UI thread changes the lists. Workers enumerate files or own a
    // detached batch, publishing the final status after all result fields.
    internal sealed class ConversionQueue
    {
        internal enum State { Pending, Working, Done, Error, Cancelled }

        internal sealed class Job(string path)
        {
            public readonly string Path = path;
            public volatile State Status;
            public volatile float Progress;
            public volatile string Text = "";
            public string OutFile;
        }

        static readonly HashSet<string> SystemPackages = new(StringComparer.OrdinalIgnoreCase)
        {
            "audio.psarc", "cache.psarc", "crowd.psarc", "gears.psarc", "songs.psarc", "xbox360.psarc", "dlc.psarc"
        };
        readonly Dictionary<string, Job> _latest = new(OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal);
        readonly List<Job> _jobs = new();
        List<Job> _pending = new();
        readonly Queue<string[]> _requests = new();
        BlockingCollection<string> _found;
        CancellationTokenSource _stopScan;
        Task _scan, _conversion;
        volatile bool _cancel;
        volatile int _done, _failed, _processed;

        public IReadOnlyList<Job> Jobs => _jobs;
        public int Pending => _pending.Count;
        public bool Scanning => _scan != null;
        public bool Running => _conversion != null;
        public int Total { get; private set; }
        public int Processed => _processed;
        public int Done => _done;
        public int Failed => _failed;
        public volatile string ScanError = "";

        public void Add(string[] paths)
        {
            _requests.Enqueue(paths);
            if (!Scanning) { ScanError = ""; BeginScan(); }
        }

        void BeginScan()
        {
            var paths = _requests.Dequeue();
            _stopScan = new();
            var token = _stopScan.Token;
            var found = _found = new(1024);
            _scan = Task.Run(() =>
            {
                foreach (string path in paths)
                {
                    token.ThrowIfCancellationRequested();
                    try
                    {
                        if (Directory.Exists(path))
                        {
                            var options = new EnumerationOptions
                            {
                                RecurseSubdirectories = true, IgnoreInaccessible = true,
                                AttributesToSkip = FileAttributes.ReparsePoint
                            };
                            // Check cancellation even in Steam folders with no matching packages.
                            foreach (string file in Directory.EnumerateFiles(Path.GetFullPath(path), "*", options))
                            {
                                token.ThrowIfCancellationRequested();
                                if (file.EndsWith(".psarc", StringComparison.OrdinalIgnoreCase) && !SystemPackages.Contains(Path.GetFileName(file)))
                                    found.Add(file, token);
                            }
                        }
                        else if (path.EndsWith(".psarc", StringComparison.OrdinalIgnoreCase))
                            found.Add(Path.GetFullPath(path), token);
                    }
                    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
                    {
                        ScanError = ex.Message;
                    }
                }
            }, token);
        }

        // Bound the amount of work per frame even when thousands of results arrive together.
        public bool Poll()
        {
            if (Scanning)
            {
                for (int i = 0; i < 512 && _found.TryTake(out string path); i++)
                {
                    if (_stopScan.IsCancellationRequested) continue;
                    if (_latest.TryGetValue(path, out var old) && old.Status is State.Pending or State.Working) continue;
                    var job = new Job(path);
                    _latest[path] = job;
                    _jobs.Add(job);
                    _pending.Add(job);
                }
                if (_scan.IsCompleted && _found.Count == 0)
                {
                    if (_scan.IsFaulted) ScanError = _scan.Exception.GetBaseException().Message;
                    _found.Dispose();
                    _stopScan.Dispose();
                    _scan = null;
                    if (_requests.Count > 0) BeginScan();
                }
            }
            if (_conversion is not { IsCompleted: true }) return false;
            _conversion = null;
            return _done > 0;
        }

        public void Start(string output, bool audio)
        {
            if (Running || Scanning || Pending == 0) return;
            var batch = _pending;
            _pending = new();
            _cancel = false;
            Total = batch.Count;
            _done = _failed = _processed = 0;
            _conversion = Task.Run(() =>
            {
                var converter = new RsConverter { OutDir = output, ConvertAudio = audio, Cancelled = () => _cancel };
                foreach (var job in batch)
                {
                    if (_cancel) { job.Status = State.Cancelled; continue; }
                    job.Status = State.Working;
                    converter.Report = (fraction, text) => { job.Progress = (float)fraction; job.Text = text; };
                    string err;
                    try { err = converter.Convert(job.Path); }
                    catch (Exception e) { err = e.Message; }
                    if (err == "")
                    {
                        job.OutFile = converter.OutFile;
                        job.Progress = 1;
                        job.Text = converter.Warnings.Count == 0 ? "" : string.Join(" ", converter.Warnings);
                        job.Status = State.Done;
                        _done++;
                    }
                    else if (err == "cancelled") job.Status = State.Cancelled;
                    else { job.Text = err; job.Status = State.Error; _failed++; }
                    _processed++;
                }
            });
        }

        public void Cancel()
        {
            _requests.Clear();
            if (Scanning) _stopScan.Cancel();
            _cancel = true;
        }

        public void Clear()
        {
            if (Running || Scanning) return;
            _latest.Clear();
            _jobs.Clear();
            _pending.Clear();
            ScanError = "";
            Total = _done = _failed = _processed = 0;
        }
    }
}
