using System.Runtime.InteropServices;

namespace IslandBar;

/// <summary>
/// Mengetahui kapan jari menyentuh dan lepas dari touchpad (Raw Input, precision touchpad), supaya satu sentuhan bisa dibedakan dari
/// ekor inersianya. Hanya waktu laporan yang dipakai; posisi jari tidak dibaca. Aktif selama popup terbuka.
/// </summary>
internal static class Touchpad
{
    public const int WM_INPUT = 0x00FF;
    const int LiftMs = 60;                      // selama disentuh touchpad melapor tiap ±8 ms; jeda lebih lama dari ini = jari sudah diangkat
    const uint RIDEV_REMOVE = 0x1, RIDEV_INPUTSINK = 0x100;

    [StructLayout(LayoutKind.Sequential)]
    struct RAWINPUTDEVICE { public ushort UsagePage, Usage; public uint Flags; public IntPtr Target; }

    [DllImport("user32.dll", SetLastError = true)]
    static extern bool RegisterRawInputDevices([In] RAWINPUTDEVICE[] devices, uint count, uint size);
    [DllImport("user32.dll")] static extern int GetMessageTime();

    static IntPtr _owner;
    static int _last;
    static bool _any;

    /// <summary>Nomor sentuhan; bertambah tiap kali jari menyentuh lagi setelah diangkat.</summary>
    public static int Session { get; private set; }

    /// <summary>true bila gulir saat ini berasal dari touchpad yang laporannya terbaca (termasuk ekor inersianya).</summary>
    public static bool Recent => _any && unchecked(Environment.TickCount - _last) < 4000;

    public static void Listen(IntPtr hwnd)
    {
        if (_owner == hwnd) return;
        if (Register(RIDEV_INPUTSINK, hwnd)) _owner = hwnd;
    }

    public static void Stop(IntPtr hwnd)
    {
        if (_owner != hwnd || hwnd == IntPtr.Zero) return;           // popup lain sudah mengambil alih
        _owner = IntPtr.Zero;
        Register(RIDEV_REMOVE, IntPtr.Zero);
    }

    static bool Register(uint flags, IntPtr target)
    {
        try
        {
            var d = new[] { new RAWINPUTDEVICE { UsagePage = 0x0D, Usage = 0x05, Flags = flags, Target = target } };
            return RegisterRawInputDevices(d, 1, (uint)Marshal.SizeOf<RAWINPUTDEVICE>());
        }
        catch { return false; }
    }

    /// <summary>Dipanggil untuk tiap WM_INPUT.</summary>
    public static void OnReport()
    {
        int t = GetMessageTime();
        if (!_any || unchecked(t - _last) > LiftMs) Session++;
        _last = t;
        _any = true;
    }
}
