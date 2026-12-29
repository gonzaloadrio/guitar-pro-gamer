using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;

namespace GuitarProGamer
{
    public readonly record struct AsioDriverInfo(string Name, string Clsid, string Description);

    public enum AsioError : int
    {
        OK = 0,
        SUCCESS = 0x3f4847a0,
        NotPresent = -1000,
        HWMalfunction = -999,
        InvalidParameter = -998,
        InvalidMode = -997,
        SPNotAdvancing = -996,
        NoClock = -995,
        NoMemory = -994,
    }

    public static class AsioMessageSelector
    {
        public const int SelectorSupported = 1;
        public const int EngineVersion = 2;
        public const int ResetRequest = 3;
        public const int BufferSizeChange = 4;
        public const int ResyncRequest = 5;
        public const int LatenciesChanged = 6;
        public const int SupportsTimeInfo = 7;
        public const int Overload = 15;
    }

    [StructLayout(LayoutKind.Sequential, Pack = 4)]
    public struct AsioBufferInfo
    {
        public int IsInput;
        public int ChannelNum;
        public IntPtr Buffer0;
        public IntPtr Buffer1;
    }

    [StructLayout(LayoutKind.Sequential, Pack = 4)]
    public struct AsioCallbacks
    {
        public IntPtr BufferSwitch;
        public IntPtr SampleRateDidChange;
        public IntPtr AsioMessage;
        public IntPtr BufferSwitchTimeInfo;
    }

    internal static class AsioNative
    {
        public const uint COINIT_APARTMENTTHREADED = 0x2;
        public const uint CLSCTX_INPROC_SERVER = 0x1;
        public const uint PM_REMOVE = 0x0001;
        public const uint QS_ALLINPUT = 0x04FF;
        public const uint WAIT_OBJECT_0 = 0x00000000;
        public const uint WAIT_TIMEOUT = 0x00000102;

        const int KEY_READ = 0x20019;
        const int KEY_WOW64_64KEY = 0x0100;
        const int ERROR_SUCCESS = 0;
        const int ERROR_MORE_DATA = 234;
        const int ERROR_NO_MORE_ITEMS = 259;
        const uint REG_SZ = 1;
        const uint REG_EXPAND_SZ = 2;
        static readonly IntPtr HKEY_LOCAL_MACHINE = new(unchecked((int)0x80000002));

        public static bool IsSupported => OperatingSystem.IsWindows() && Environment.Is64BitProcess;

        [StructLayout(LayoutKind.Sequential)]
        public struct WinMsg
        {
            public IntPtr Hwnd;
            public uint Message;
            public IntPtr WParam;
            public IntPtr LParam;
            public uint Time;
            public int PtX;
            public int PtY;
        }

        [DllImport("advapi32.dll", CharSet = CharSet.Unicode)]
        static extern int RegOpenKeyExW(IntPtr hKey, string lpSubKey, int ulOptions, int samDesired, out IntPtr phkResult);

        [DllImport("advapi32.dll", CharSet = CharSet.Unicode)]
        static extern int RegEnumKeyExW(IntPtr hKey, uint dwIndex, char[] lpName, ref uint lpcchName, IntPtr lpReserved, IntPtr lpClass, IntPtr lpcchClass, out long lpftLastWriteTime);

        [DllImport("advapi32.dll", CharSet = CharSet.Unicode)]
        static extern int RegQueryValueExW(IntPtr hKey, string lpValueName, IntPtr lpReserved, out uint lpType, byte[] lpData, ref uint lpcbData);

        [DllImport("advapi32.dll")]
        static extern int RegCloseKey(IntPtr hKey);

        [DllImport("ole32.dll")]
        public static extern int CoInitializeEx(IntPtr pvReserved, uint dwCoInit);

        [DllImport("ole32.dll")]
        public static extern void CoUninitialize();

        [DllImport("ole32.dll", CharSet = CharSet.Unicode)]
        public static extern int CLSIDFromString(string lpsz, out Guid pclsid);

        [DllImport("ole32.dll")]
        public static extern int CoCreateInstance(ref Guid rclsid, IntPtr pUnkOuter, uint dwClsContext, ref Guid riid, out IntPtr ppv);

        [DllImport("user32.dll")]
        public static extern IntPtr GetDesktopWindow();

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        public static extern IntPtr CreateEventW(IntPtr lpEventAttributes, bool bManualReset, bool bInitialState, string lpName);

        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern bool SetEvent(IntPtr hEvent);

        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern bool CloseHandle(IntPtr hObject);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern uint MsgWaitForMultipleObjects(uint nCount, IntPtr[] pHandles, bool fWaitAll, uint dwMilliseconds, uint dwWakeMask);

        [DllImport("user32.dll")]
        public static extern bool PeekMessageW(out WinMsg lpMsg, IntPtr hWnd, uint wMsgFilterMin, uint wMsgFilterMax, uint wRemoveMsg);

        [DllImport("user32.dll")]
        public static extern bool TranslateMessage(ref WinMsg lpMsg);

        [DllImport("user32.dll")]
        public static extern IntPtr DispatchMessageW(ref WinMsg lpMsg);

        static string ReadRegString(IntPtr hKey, string valueName)
        {
            uint size = 512;
            var buf = new byte[size];
            int rc = RegQueryValueExW(hKey, valueName, IntPtr.Zero, out uint type, buf, ref size);
            if (rc == ERROR_MORE_DATA && size > 0 && size <= 65536)
            {
                buf = new byte[size];
                rc = RegQueryValueExW(hKey, valueName, IntPtr.Zero, out type, buf, ref size);
            }
            if (rc != ERROR_SUCCESS || (type != REG_SZ && type != REG_EXPAND_SZ) || size == 0) return "";
            int byteLen = (int)Math.Min(size, (uint)buf.Length);
            return Encoding.Unicode.GetString(buf, 0, byteLen).TrimEnd('\0').Trim();
        }

        public static AsioDriverInfo[] ListDrivers()
        {
            if (!IsSupported) return Array.Empty<AsioDriverInfo>();
            var list = new List<AsioDriverInfo>();
            if (RegOpenKeyExW(HKEY_LOCAL_MACHINE, @"SOFTWARE\ASIO", 0, KEY_READ | KEY_WOW64_64KEY, out IntPtr root) != ERROR_SUCCESS)
                return Array.Empty<AsioDriverInfo>();
            try
            {
                var nameBuf = new char[256];
                for (uint i = 0; ; i++)
                {
                    uint nameLen = (uint)nameBuf.Length;
                    int rc = RegEnumKeyExW(root, i, nameBuf, ref nameLen, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, out _);
                    if (rc == ERROR_NO_MORE_ITEMS) break;
                    if (rc != ERROR_SUCCESS) continue;
                    string subKeyName = new(nameBuf, 0, (int)nameLen);
                    if (RegOpenKeyExW(root, subKeyName, 0, KEY_READ | KEY_WOW64_64KEY, out IntPtr subKey) != ERROR_SUCCESS)
                        continue;
                    try
                    {
                        string clsid = ReadRegString(subKey, "CLSID");
                        if (string.IsNullOrEmpty(clsid)) continue;
                        string desc = ReadRegString(subKey, "Description");
                        string display = string.IsNullOrWhiteSpace(desc) ? subKeyName : desc;
                        list.Add(new AsioDriverInfo(display, clsid, string.IsNullOrWhiteSpace(desc) ? subKeyName : desc));
                    }
                    finally
                    {
                        RegCloseKey(subKey);
                    }
                }
            }
            finally
            {
                RegCloseKey(root);
            }
            list.Sort((a, b) => StringComparer.OrdinalIgnoreCase.Compare(a.Name, b.Name));
            return list.ToArray();
        }
    }

    /// <summary>Raw Win64 COM vtable wrapper for Steinberg's IASIO interface.</summary>
    internal sealed class AsioNativeDriver : IDisposable
    {
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate uint ReleaseDelegate(IntPtr self);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int InitDelegate(IntPtr self, IntPtr sysHandle);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate void GetDriverNameDelegate(IntPtr self, IntPtr name);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int GetDriverVersionDelegate(IntPtr self);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate void GetErrorMessageDelegate(IntPtr self, IntPtr msg);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int StartDelegate(IntPtr self);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int StopDelegate(IntPtr self);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int GetChannelsDelegate(IntPtr self, out int inputs, out int outputs);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int GetLatenciesDelegate(IntPtr self, out int inputLatency, out int outputLatency);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int GetBufferSizeDelegate(IntPtr self, out int minSize, out int maxSize, out int preferredSize, out int granularity);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int CanSampleRateDelegate(IntPtr self, double sampleRate);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int GetSampleRateDelegate(IntPtr self, out double sampleRate);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int SetSampleRateDelegate(IntPtr self, double sampleRate);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int GetChannelInfoDelegate(IntPtr self, IntPtr info52);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int CreateBuffersDelegate(IntPtr self, IntPtr bufferInfos, int numChannels, int bufferSize, IntPtr callbacks);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int DisposeBuffersDelegate(IntPtr self);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int ControlPanelDelegate(IntPtr self);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int OutputReadyDelegate(IntPtr self);

        IntPtr _comPtr;
        IntPtr _textBuf;
        IntPtr _channelInfoBuf;
        bool _disposed;

        readonly ReleaseDelegate _release;
        readonly InitDelegate _init;
        readonly GetDriverNameDelegate _getDriverName;
        readonly GetDriverVersionDelegate _getDriverVersion;
        readonly GetErrorMessageDelegate _getErrorMessage;
        readonly StartDelegate _start;
        readonly StopDelegate _stop;
        readonly GetChannelsDelegate _getChannels;
        readonly GetLatenciesDelegate _getLatencies;
        readonly GetBufferSizeDelegate _getBufferSize;
        readonly CanSampleRateDelegate _canSampleRate;
        readonly GetSampleRateDelegate _getSampleRate;
        readonly SetSampleRateDelegate _setSampleRate;
        readonly GetChannelInfoDelegate _getChannelInfo;
        readonly CreateBuffersDelegate _createBuffers;
        readonly DisposeBuffersDelegate _disposeBuffers;
        readonly ControlPanelDelegate _controlPanel;
        readonly OutputReadyDelegate _outputReady;

        AsioNativeDriver(IntPtr comPtr)
        {
            _comPtr = comPtr;
            IntPtr vtable = Marshal.ReadIntPtr(comPtr);
            _release = Bind<ReleaseDelegate>(vtable, 2);
            _init = Bind<InitDelegate>(vtable, 3);
            _getDriverName = Bind<GetDriverNameDelegate>(vtable, 4);
            _getDriverVersion = Bind<GetDriverVersionDelegate>(vtable, 5);
            _getErrorMessage = Bind<GetErrorMessageDelegate>(vtable, 6);
            _start = Bind<StartDelegate>(vtable, 7);
            _stop = Bind<StopDelegate>(vtable, 8);
            _getChannels = Bind<GetChannelsDelegate>(vtable, 9);
            _getLatencies = Bind<GetLatenciesDelegate>(vtable, 10);
            _getBufferSize = Bind<GetBufferSizeDelegate>(vtable, 11);
            _canSampleRate = Bind<CanSampleRateDelegate>(vtable, 12);
            _getSampleRate = Bind<GetSampleRateDelegate>(vtable, 13);
            _setSampleRate = Bind<SetSampleRateDelegate>(vtable, 14);
            _getChannelInfo = Bind<GetChannelInfoDelegate>(vtable, 18);
            _createBuffers = Bind<CreateBuffersDelegate>(vtable, 19);
            _disposeBuffers = Bind<DisposeBuffersDelegate>(vtable, 20);
            _controlPanel = Bind<ControlPanelDelegate>(vtable, 21);
            _outputReady = Bind<OutputReadyDelegate>(vtable, 23);

            _textBuf = Marshal.AllocHGlobal(256);
            _channelInfoBuf = Marshal.AllocHGlobal(52);
        }

        static T Bind<T>(IntPtr vtable, int slot) where T : Delegate
            => Marshal.GetDelegateForFunctionPointer<T>(Marshal.ReadIntPtr(vtable, slot * IntPtr.Size));

        public static AsioNativeDriver Create(string clsidString, out string error)
        {
            error = "";
            if (!AsioNative.IsSupported)
            {
                error = "ASIO is only supported on 64-bit Windows.";
                return null;
            }
            int hr = AsioNative.CLSIDFromString(clsidString, out Guid clsid);
            if (hr < 0)
            {
                error = $"Invalid ASIO CLSID '{clsidString}' (0x{hr:X8}).";
                return null;
            }
            // Per Steinberg's ASIO COM contract, rclsid and riid are identical.
            hr = AsioNative.CoCreateInstance(ref clsid, IntPtr.Zero, AsioNative.CLSCTX_INPROC_SERVER, ref clsid, out IntPtr comPtr);
            if (hr < 0 || comPtr == IntPtr.Zero)
            {
                error = $"CoCreateInstance failed (0x{hr:X8}).";
                return null;
            }
            return new AsioNativeDriver(comPtr);
        }

        static string ReadAscii(IntPtr ptr, int maxLen)
        {
            int len = 0;
            while (len < maxLen && Marshal.ReadByte(ptr, len) != 0) len++;
            if (len == 0) return "";
            var bytes = new byte[len];
            Marshal.Copy(ptr, bytes, 0, len);
            return Encoding.ASCII.GetString(bytes).Trim();
        }

        public bool Init(IntPtr sysHandle) => _init(_comPtr, sysHandle) != 0;

        public string GetDriverName()
        {
            Marshal.WriteByte(_textBuf, 0);
            _getDriverName(_comPtr, _textBuf);
            return ReadAscii(_textBuf, 32);
        }

        public int GetDriverVersion() => _getDriverVersion(_comPtr);

        public string GetErrorMessage()
        {
            Marshal.WriteByte(_textBuf, 0);
            _getErrorMessage(_comPtr, _textBuf);
            return ReadAscii(_textBuf, 124);
        }

        public int Start() => _start(_comPtr);
        public int Stop() => _stop(_comPtr);
        public int GetChannels(out int inputs, out int outputs) => _getChannels(_comPtr, out inputs, out outputs);
        public int GetLatencies(out int inputLatency, out int outputLatency) => _getLatencies(_comPtr, out inputLatency, out outputLatency);
        public int GetBufferSize(out int minSize, out int maxSize, out int preferredSize, out int granularity)
            => _getBufferSize(_comPtr, out minSize, out maxSize, out preferredSize, out granularity);
        public int CanSampleRate(double sampleRate) => _canSampleRate(_comPtr, sampleRate);
        public int GetSampleRate(out double sampleRate) => _getSampleRate(_comPtr, out sampleRate);
        public int SetSampleRate(double sampleRate) => _setSampleRate(_comPtr, sampleRate);

        public int GetChannelInfo(int channel, bool isInput, out AsioChannelDesc desc)
        {
            for (int i = 0; i < 52; i++) Marshal.WriteByte(_channelInfoBuf, i, 0);
            Marshal.WriteInt32(_channelInfoBuf, 0, channel);
            Marshal.WriteInt32(_channelInfoBuf, 4, isInput ? 1 : 0);
            int err = _getChannelInfo(_comPtr, _channelInfoBuf);
            if (err != (int)AsioError.OK)
            {
                desc = default;
                return err;
            }
            int group = Marshal.ReadInt32(_channelInfoBuf, 12);
            var sampleType = (AsioSampleType)Marshal.ReadInt32(_channelInfoBuf, 16);
            string name = ReadAscii(IntPtr.Add(_channelInfoBuf, 20), 32);
            desc = new AsioChannelDesc(channel, isInput, name, sampleType, group);
            return err;
        }

        public int CreateBuffers(IntPtr bufferInfos, int numChannels, int bufferSize, IntPtr callbacks)
            => _createBuffers(_comPtr, bufferInfos, numChannels, bufferSize, callbacks);
        public int DisposeBuffers() => _disposeBuffers(_comPtr);
        public int ControlPanel() => _controlPanel(_comPtr);
        public int OutputReady() => _outputReady(_comPtr);

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            if (_comPtr != IntPtr.Zero)
            {
                try { _release(_comPtr); } catch { }
                _comPtr = IntPtr.Zero;
            }
            if (_textBuf != IntPtr.Zero) { Marshal.FreeHGlobal(_textBuf); _textBuf = IntPtr.Zero; }
            if (_channelInfoBuf != IntPtr.Zero) { Marshal.FreeHGlobal(_channelInfoBuf); _channelInfoBuf = IntPtr.Zero; }
        }
    }
}
