using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace GuitarProGamer
{
    [StructLayout(LayoutKind.Sequential)]
    internal struct JackLatencyRange
    {
        public uint Min;
        public uint Max;
    }

    /// <summary>Dynamic loader for libjack.so.0 (works with native JACK2 and PipeWire's JACK bridge).</summary>
    internal static class JackNative
    {
        public const int JackNoStartServer = 0x01;
        public const ulong JackPortIsInput = 0x01;
        public const ulong JackPortIsOutput = 0x02;
        public const ulong JackPortIsPhysical = 0x04;
        public const string DefaultAudioType = "32 bit float mono audio";
        public const int CaptureLatencyMode = 0;
        public const int PlaybackLatencyMode = 1;

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] public delegate int ProcessCallback(uint nframes, IntPtr arg);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] public delegate int SampleRateCallback(uint nframes, IntPtr arg);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] public delegate int BufferSizeCallback(uint nframes, IntPtr arg);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] public delegate void ShutdownCallback(IntPtr arg);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate IntPtr ClientOpenFn([MarshalAs(UnmanagedType.LPUTF8Str)] string clientName, int options, out int status);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int ClientCloseFn(IntPtr client);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int ActivateFn(IntPtr client);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int DeactivateFn(IntPtr client);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int SetProcessCallbackFn(IntPtr client, ProcessCallback callback, IntPtr arg);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int SetSampleRateCallbackFn(IntPtr client, SampleRateCallback callback, IntPtr arg);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int SetBufferSizeCallbackFn(IntPtr client, BufferSizeCallback callback, IntPtr arg);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate void OnShutdownFn(IntPtr client, ShutdownCallback callback, IntPtr arg);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate IntPtr PortRegisterFn(IntPtr client, [MarshalAs(UnmanagedType.LPUTF8Str)] string portName, [MarshalAs(UnmanagedType.LPUTF8Str)] string portType, ulong flags, ulong bufferSize);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int PortUnregisterFn(IntPtr client, IntPtr port);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate IntPtr PortGetBufferFn(IntPtr port, uint nframes);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate IntPtr PortNameFn(IntPtr port);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate IntPtr GetPortsFn(IntPtr client, [MarshalAs(UnmanagedType.LPUTF8Str)] string portNamePattern, [MarshalAs(UnmanagedType.LPUTF8Str)] string typeNamePattern, ulong flags);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int ConnectFn(IntPtr client, [MarshalAs(UnmanagedType.LPUTF8Str)] string sourcePort, [MarshalAs(UnmanagedType.LPUTF8Str)] string destinationPort);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int DisconnectFn(IntPtr client, [MarshalAs(UnmanagedType.LPUTF8Str)] string sourcePort, [MarshalAs(UnmanagedType.LPUTF8Str)] string destinationPort);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate uint GetSampleRateFn(IntPtr client);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate uint GetBufferSizeFn(IntPtr client);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int SetBufferSizeFn(IntPtr client, uint nframes);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate void PortGetLatencyRangeFn(IntPtr port, int mode, out JackLatencyRange range);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate void FreeFn(IntPtr ptr);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate IntPtr GetEnvFn([MarshalAs(UnmanagedType.LPUTF8Str)] string name);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int SetEnvFn([MarshalAs(UnmanagedType.LPUTF8Str)] string name, [MarshalAs(UnmanagedType.LPUTF8Str)] string value, int overwrite);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int UnsetEnvFn([MarshalAs(UnmanagedType.LPUTF8Str)] string name);

        static readonly string[] Candidates =
        {
            "libjack.so.0",
            "/usr/lib64/pipewire-0.3/jack/libjack.so.0",
            "/usr/lib/x86_64-linux-gnu/pipewire-0.3/jack/libjack.so.0",
            "/usr/lib/pipewire-0.3/jack/libjack.so.0",
        };

        static readonly object LoadGate = new();
        static bool _tried;
        static IntPtr _lib;
        static bool _triedLibc;
        static GetEnvFn _getenv;
        static SetEnvFn _setenv;
        static UnsetEnvFn _unsetenv;

        static ClientOpenFn _clientOpen;
        static ClientCloseFn _clientClose;
        static ActivateFn _activate;
        static DeactivateFn _deactivate;
        static SetProcessCallbackFn _setProcessCallback;
        static SetSampleRateCallbackFn _setSampleRateCallback;
        static SetBufferSizeCallbackFn _setBufferSizeCallback;
        static OnShutdownFn _onShutdown;
        static PortRegisterFn _portRegister;
        static PortUnregisterFn _portUnregister;
        static PortGetBufferFn _portGetBuffer;
        static PortNameFn _portName;
        static GetPortsFn _getPorts;
        static ConnectFn _connect;
        static DisconnectFn _disconnect;
        static GetSampleRateFn _getSampleRate;
        static GetBufferSizeFn _getBufferSize;
        static SetBufferSizeFn _setBufferSize;
        static PortGetLatencyRangeFn _portGetLatencyRange;
        static FreeFn _free;

        public static bool IsSupported => OperatingSystem.IsLinux() && EnsureLoaded();

        static T Bind<T>(IntPtr lib, string name) where T : Delegate
        {
            IntPtr sym = NativeLibrary.GetExport(lib, name);
            return Marshal.GetDelegateForFunctionPointer<T>(sym);
        }

        static bool EnsureLoaded()
        {
            lock (LoadGate)
            {
                if (_tried) return _lib != IntPtr.Zero;
                _tried = true;
                if (!OperatingSystem.IsLinux()) return false;
                foreach (string candidate in Candidates)
                {
                    if (!NativeLibrary.TryLoad(candidate, out IntPtr handle)) continue;
                    try
                    {
                        _clientOpen = Bind<ClientOpenFn>(handle, "jack_client_open");
                        _clientClose = Bind<ClientCloseFn>(handle, "jack_client_close");
                        _activate = Bind<ActivateFn>(handle, "jack_activate");
                        _deactivate = Bind<DeactivateFn>(handle, "jack_deactivate");
                        _setProcessCallback = Bind<SetProcessCallbackFn>(handle, "jack_set_process_callback");
                        _setSampleRateCallback = Bind<SetSampleRateCallbackFn>(handle, "jack_set_sample_rate_callback");
                        _setBufferSizeCallback = Bind<SetBufferSizeCallbackFn>(handle, "jack_set_buffer_size_callback");
                        _onShutdown = Bind<OnShutdownFn>(handle, "jack_on_shutdown");
                        _portRegister = Bind<PortRegisterFn>(handle, "jack_port_register");
                        _portUnregister = Bind<PortUnregisterFn>(handle, "jack_port_unregister");
                        _portGetBuffer = Bind<PortGetBufferFn>(handle, "jack_port_get_buffer");
                        _portName = Bind<PortNameFn>(handle, "jack_port_name");
                        _getPorts = Bind<GetPortsFn>(handle, "jack_get_ports");
                        _connect = Bind<ConnectFn>(handle, "jack_connect");
                        _disconnect = Bind<DisconnectFn>(handle, "jack_disconnect");
                        _getSampleRate = Bind<GetSampleRateFn>(handle, "jack_get_sample_rate");
                        _getBufferSize = Bind<GetBufferSizeFn>(handle, "jack_get_buffer_size");
                        _setBufferSize = NativeLibrary.TryGetExport(handle, "jack_set_buffer_size", out IntPtr setBufSym)
                            ? Marshal.GetDelegateForFunctionPointer<SetBufferSizeFn>(setBufSym)
                            : null;
                        _portGetLatencyRange = Bind<PortGetLatencyRangeFn>(handle, "jack_port_get_latency_range");
                        _free = Bind<FreeFn>(handle, "jack_free");
                        _lib = handle;
                        return true;
                    }
                    catch
                    {
                        NativeLibrary.Free(handle);
                    }
                }
                return false;
            }
        }

        public static IntPtr ClientOpen(string name, int options, out int status)
        {
            status = -1;
            return EnsureLoaded() ? _clientOpen(name, options, out status) : IntPtr.Zero;
        }

        public static int ClientClose(IntPtr client) => _lib != IntPtr.Zero && client != IntPtr.Zero ? _clientClose(client) : 0;
        public static int Activate(IntPtr client) => _activate(client);
        public static int Deactivate(IntPtr client) => _deactivate(client);
        public static int SetProcessCallback(IntPtr client, ProcessCallback cb, IntPtr arg) => _setProcessCallback(client, cb, arg);
        public static int SetSampleRateCallback(IntPtr client, SampleRateCallback cb, IntPtr arg) => _setSampleRateCallback(client, cb, arg);
        public static int SetBufferSizeCallback(IntPtr client, BufferSizeCallback cb, IntPtr arg) => _setBufferSizeCallback(client, cb, arg);
        public static void OnShutdown(IntPtr client, ShutdownCallback cb, IntPtr arg) => _onShutdown(client, cb, arg);
        public static IntPtr PortRegister(IntPtr client, string name, ulong flags) => _portRegister(client, name, DefaultAudioType, flags, 0);
        public static int PortUnregister(IntPtr client, IntPtr port) => port != IntPtr.Zero ? _portUnregister(client, port) : 0;
        public static IntPtr PortGetBuffer(IntPtr port, uint nframes) => _portGetBuffer(port, nframes);
        public static string PortName(IntPtr port) => port != IntPtr.Zero ? (Marshal.PtrToStringUTF8(_portName(port)) ?? "") : "";
        public static int Connect(IntPtr client, string src, string dst) => _connect(client, src, dst);
        public static int Disconnect(IntPtr client, string src, string dst) => _disconnect(client, src, dst);
        public static uint GetSampleRate(IntPtr client) => _getSampleRate(client);
        public static uint GetBufferSize(IntPtr client) => _getBufferSize(client);
        public static int SetBufferSize(IntPtr client, uint nframes) => _setBufferSize != null && client != IntPtr.Zero ? _setBufferSize(client, nframes) : -1;
        public static void PortGetLatencyRange(IntPtr port, int mode, out JackLatencyRange range) => _portGetLatencyRange(port, mode, out range);

        static void EnsureLibcEnv()
        {
            if (_triedLibc) return;
            _triedLibc = true;
            if (!OperatingSystem.IsLinux()) return;
            foreach (string name in new[] { "libc.so.6", "libc" })
            {
                if (!NativeLibrary.TryLoad(name, out IntPtr h)) continue;
                try
                {
                    _getenv = Bind<GetEnvFn>(h, "getenv");
                    _setenv = Bind<SetEnvFn>(h, "setenv");
                    _unsetenv = Bind<UnsetEnvFn>(h, "unsetenv");
                    return;
                }
                catch { }
            }
        }

        // .NET's System.Environment.SetEnvironmentVariable only updates a managed cache on Linux
        // and does not call POSIX setenv(), so native libjack/pipewire-jack getenv() would miss it.
        public static string GetNativeEnv(string name)
        {
            EnsureLibcEnv();
            if (_getenv == null || string.IsNullOrEmpty(name)) return null;
            IntPtr p = _getenv(name);
            return p != IntPtr.Zero ? Marshal.PtrToStringUTF8(p) : null;
        }

        public static void SetNativeEnv(string name, string value)
        {
            EnsureLibcEnv();
            if (string.IsNullOrEmpty(name)) return;
            if (value == null) _unsetenv?.Invoke(name);
            else _setenv?.Invoke(name, value, 1);
        }

        public static string[] GetPorts(IntPtr client, string pattern, string typePattern, ulong flags)
        {
            if (_lib == IntPtr.Zero || client == IntPtr.Zero) return Array.Empty<string>();
            IntPtr ptr = _getPorts(client, pattern, typePattern, flags);
            if (ptr == IntPtr.Zero) return Array.Empty<string>();
            try
            {
                var list = new List<string>();
                int offset = 0;
                while (true)
                {
                    IntPtr strPtr = Marshal.ReadIntPtr(ptr, offset);
                    if (strPtr == IntPtr.Zero) break;
                    string s = Marshal.PtrToStringUTF8(strPtr);
                    if (!string.IsNullOrEmpty(s)) list.Add(s);
                    offset += IntPtr.Size;
                }
                return list.ToArray();
            }
            finally
            {
                _free(ptr);
            }
        }
    }
}
