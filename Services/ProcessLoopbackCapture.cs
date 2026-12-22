using System.Runtime.InteropServices;

namespace IslandBar.Services;

/// <summary>
/// Menangkap audio HANYA dari satu aplikasi (beserta proses anaknya) lewat WASAPI
/// "process loopback" (Windows 11 / Windows 10 build 20348 ke atas).
/// Melempar exception jika tidak didukung; pemanggil lalu memakai loopback sistem.
/// </summary>
internal sealed class ProcessLoopbackCapture : IDisposable
{
    public const int SampleRate = 48000;

    readonly int _pid;
    readonly Action<float[], float[], int> _onStereo;
    IAudioClient? _client;
    IAudioCaptureClient? _capture;
    AutoResetEvent? _ev;
    Thread? _thread;
    volatile bool _running;

    public ProcessLoopbackCapture(int pid, Action<float[], float[], int> onStereo)
    {
        _pid = pid;
        _onStereo = onStereo;
    }

    public void Start()
    {
        IntPtr blob = Marshal.AllocHGlobal(12);
        IntPtr pv = Marshal.AllocHGlobal(24);
        IntPtr fmt = Marshal.AllocHGlobal(18);
        try
        {
            // AUDIOCLIENT_ACTIVATION_PARAMS
            Marshal.WriteInt32(blob, 0, 1);      // PROCESS_LOOPBACK
            Marshal.WriteInt32(blob, 4, _pid);   // proses target
            Marshal.WriteInt32(blob, 8, 0);      // INCLUDE_TARGET_PROCESS_TREE

            // PROPVARIANT (VT_BLOB)
            Marshal.WriteInt64(pv, 0, 0);
            Marshal.WriteInt64(pv, 8, 0);
            Marshal.WriteInt64(pv, 16, 0);
            Marshal.WriteInt16(pv, 0, 0x41);
            Marshal.WriteInt32(pv, 8, 12);
            Marshal.WriteIntPtr(pv, 16, blob);

            var handler = new Handler();
            var iid = typeof(IAudioClient).GUID;
            ActivateAudioInterfaceAsync("VAD\\Process_Loopback", ref iid, pv, handler, out _);
            if (!handler.Done.WaitOne(5000)) throw new TimeoutException("Aktivasi audio timeout");
            if (handler.Hr != 0 || handler.Client == null)
                throw new InvalidOperationException($"Aktivasi gagal 0x{handler.Hr:X}");
            _client = handler.Client;

            // WAVEFORMATEX: PCM 16-bit stereo 48 kHz
            Marshal.WriteInt16(fmt, 0, 1);
            Marshal.WriteInt16(fmt, 2, 2);
            Marshal.WriteInt32(fmt, 4, SampleRate);
            Marshal.WriteInt32(fmt, 8, SampleRate * 4);
            Marshal.WriteInt16(fmt, 12, 4);
            Marshal.WriteInt16(fmt, 14, 16);
            Marshal.WriteInt16(fmt, 16, 0);

            // LOOPBACK | EVENTCALLBACK | AUTOCONVERTPCM | SRC_DEFAULT_QUALITY
            const uint flags = 0x00020000u | 0x00040000u | 0x80000000u | 0x08000000u;
            Marshal.ThrowExceptionForHR(_client.Initialize(0, flags, 2_000_000, 0, fmt, IntPtr.Zero));

            _ev = new AutoResetEvent(false);
            Marshal.ThrowExceptionForHR(_client.SetEventHandle(_ev.SafeWaitHandle.DangerousGetHandle()));

            var iidCap = typeof(IAudioCaptureClient).GUID;
            Marshal.ThrowExceptionForHR(_client.GetService(ref iidCap, out var cap));
            _capture = (IAudioCaptureClient)cap;

            Marshal.ThrowExceptionForHR(_client.Start());
            _running = true;
            _thread = new Thread(Loop) { IsBackground = true, Name = "ProcessLoopback" };
            _thread.Start();
        }
        finally
        {
            Marshal.FreeHGlobal(fmt);
            Marshal.FreeHGlobal(pv);
            Marshal.FreeHGlobal(blob);
        }
    }

    void Loop()
    {
        var left = new float[4096];
        var right = new float[4096];
        var pcm = new short[8192];
        while (_running)
        {
            _ev!.WaitOne(100);
            try
            {
                while (_running && _capture!.GetNextPacketSize(out uint n) == 0 && n > 0)
                {
                    if (_capture.GetBuffer(out IntPtr p, out uint frames, out uint flags, out _, out _) != 0) break;
                    int f = (int)frames;
                    if (left.Length < f) { left = new float[f]; right = new float[f]; }

                    if ((flags & 2) != 0) { Array.Clear(left, 0, f); Array.Clear(right, 0, f); } // AUDCLNT_BUFFERFLAGS_SILENT
                    else
                    {
                        // satu kali salin blok (lebih murah daripada ReadInt16 per sampel)
                        if (pcm.Length < f * 2) pcm = new short[f * 2];
                        Marshal.Copy(p, pcm, 0, f * 2);
                        for (int i = 0; i < f; i++)
                        {
                            left[i] = pcm[i * 2] / 32768f;
                            right[i] = pcm[i * 2 + 1] / 32768f;
                        }
                    }
                    _capture.ReleaseBuffer(frames);
                    _onStereo(left, right, f);
                }
            }
            catch { }
        }
    }

    public void Dispose()
    {
        _running = false;
        try { _thread?.Join(500); } catch { }
        try { _client?.Stop(); } catch { }
        try { if (_capture != null) Marshal.ReleaseComObject(_capture); } catch { }
        try { if (_client != null) Marshal.ReleaseComObject(_client); } catch { }
        _ev?.Dispose();
        _capture = null; _client = null;
    }

    // Interop
    [DllImport("Mmdevapi.dll", ExactSpelling = true, PreserveSig = false)]
    static extern void ActivateAudioInterfaceAsync(
        [MarshalAs(UnmanagedType.LPWStr)] string deviceInterfacePath,
        ref Guid riid, IntPtr activationParams,
        IActivateAudioInterfaceCompletionHandler completionHandler,
        out IActivateAudioInterfaceAsyncOperation operation);

    [ComVisible(true), ClassInterface(ClassInterfaceType.None)]
    sealed class Handler : IActivateAudioInterfaceCompletionHandler, IAgileObject
    {
        public readonly ManualResetEvent Done = new(false);
        public int Hr;
        public IAudioClient? Client;

        public void ActivateCompleted(IActivateAudioInterfaceAsyncOperation op)
        {
            try
            {
                op.GetActivateResult(out Hr, out var obj);
                Client = obj as IAudioClient;
            }
            catch { Hr = -1; }
            finally { Done.Set(); }
        }
    }
}

[ComImport, Guid("94ea2b94-e9cc-49e0-c0ff-ee64ca8f5b90"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IAgileObject { }

[ComImport, Guid("72A22D78-CDE4-431D-B8CC-843A71199B6D"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IActivateAudioInterfaceAsyncOperation
{
    void GetActivateResult(out int activateResult, [MarshalAs(UnmanagedType.IUnknown)] out object activatedInterface);
}

[ComImport, Guid("41D949AB-9862-444A-80F6-C261334DA5EB"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IActivateAudioInterfaceCompletionHandler
{
    void ActivateCompleted(IActivateAudioInterfaceAsyncOperation activateOperation);
}

[ComImport, Guid("1CB9AD4C-DBFA-4c32-B178-C2F568A703B2"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IAudioClient
{
    [PreserveSig] int Initialize(int shareMode, uint streamFlags, long hnsBufferDuration, long hnsPeriodicity, IntPtr pFormat, IntPtr audioSessionGuid);
    [PreserveSig] int GetBufferSize(out uint numBufferFrames);
    [PreserveSig] int GetStreamLatency(out long latency);
    [PreserveSig] int GetCurrentPadding(out uint numPaddingFrames);
    [PreserveSig] int IsFormatSupported(int shareMode, IntPtr pFormat, out IntPtr closestMatch);
    [PreserveSig] int GetMixFormat(out IntPtr deviceFormat);
    [PreserveSig] int GetDevicePeriod(out long defaultPeriod, out long minimumPeriod);
    [PreserveSig] int Start();
    [PreserveSig] int Stop();
    [PreserveSig] int Reset();
    [PreserveSig] int SetEventHandle(IntPtr eventHandle);
    [PreserveSig] int GetService(ref Guid riid, [MarshalAs(UnmanagedType.IUnknown)] out object service);
}

[ComImport, Guid("C8ADBD64-E71E-48a0-A4DE-185C395CD317"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IAudioCaptureClient
{
    [PreserveSig] int GetBuffer(out IntPtr data, out uint numFramesToRead, out uint flags, out ulong devicePosition, out ulong qpcPosition);
    [PreserveSig] int ReleaseBuffer(uint numFramesRead);
    [PreserveSig] int GetNextPacketSize(out uint numFramesInNextPacket);
}
