using System.Runtime.InteropServices;

namespace IslandBar;

/// <summary>Win32 yang dipakai jendela popup lirik.</summary>
internal static class Native
{
    [StructLayout(LayoutKind.Sequential)] internal struct POINT { public int X, Y; }
    [StructLayout(LayoutKind.Sequential)] internal struct SIZE { public int cx, cy; }
    [StructLayout(LayoutKind.Sequential)]
    internal struct BLENDFUNCTION { public byte BlendOp, BlendFlags, SourceConstantAlpha, AlphaFormat; }
    [StructLayout(LayoutKind.Sequential)]
    internal struct BITMAPINFOHEADER
    {
        public uint biSize; public int biWidth, biHeight;
        public ushort biPlanes, biBitCount;
        public uint biCompression, biSizeImage;
        public int biXPelsPerMeter, biYPelsPerMeter;
        public uint biClrUsed, biClrImportant;
    }

    internal static readonly IntPtr HWND_TOPMOST = new(-1);
    internal const uint SWP_NOSIZE = 0x0001, SWP_NOMOVE = 0x0002, SWP_NOACTIVATE = 0x0010;

    [DllImport("user32.dll")] internal static extern bool ShowWindow(IntPtr hWnd, int cmd);
    [DllImport("user32.dll")] internal static extern bool SetWindowPos(IntPtr hWnd, IntPtr after, int x, int y, int cx, int cy, uint flags);
    [DllImport("user32.dll", SetLastError = true)]
    internal static extern bool UpdateLayeredWindow(IntPtr hwnd, IntPtr hdcDst, ref POINT pptDst, ref SIZE psize,
        IntPtr hdcSrc, ref POINT pptSrc, int crKey, ref BLENDFUNCTION pblend, int dwFlags);
    [DllImport("shell32.dll")] internal static extern int SHQueryUserNotificationState(out int state);

    /// <summary>True saat ada aplikasi fullscreen / mode presentasi (game, video layar penuh).</summary>
    internal static bool IsFullscreenAppRunning()
    {
        try { return SHQueryUserNotificationState(out int st) == 0 && (st == 2 || st == 3 || st == 4); }
        catch { return false; }
    }

    [DllImport("gdi32.dll")] internal static extern IntPtr CreateCompatibleDC(IntPtr hdc);
    [DllImport("gdi32.dll")] internal static extern IntPtr CreateDIBSection(IntPtr hdc, ref BITMAPINFOHEADER pbmi, uint usage,
        out IntPtr bits, IntPtr section, uint offset);
    [DllImport("gdi32.dll")] internal static extern IntPtr SelectObject(IntPtr hdc, IntPtr obj);
    [DllImport("gdi32.dll")] internal static extern bool DeleteObject(IntPtr obj);
    [DllImport("gdi32.dll")] internal static extern bool DeleteDC(IntPtr hdc);

    [DllImport("user32.dll", EntryPoint = "GetForegroundWindow")] static extern IntPtr FgWindow();
    [DllImport("user32.dll", EntryPoint = "GetWindowThreadProcessId")] static extern uint FgPid(IntPtr hWnd, out uint pid);

    static int _fgPid; static string _fgName = "";

    internal static string ForegroundName() { IsForegroundProcessIn(new[] { "\0" }); return _fgName ?? "?"; }

    /// <summary>True bila proses jendela latar depan termasuk names (huruf kecil, tanpa .exe).</summary>
    internal static bool IsForegroundProcessIn(string[] names)
    {
        if (names.Length == 0) return false;
        try
        {
            var h = FgWindow();
            if (h == IntPtr.Zero) return false;
            FgPid(h, out uint pid);
            if (pid == 0) return false;
            if ((int)pid != _fgPid)
            {
                using var p = System.Diagnostics.Process.GetProcessById((int)pid);
                _fgName = p.ProcessName.ToLowerInvariant();
                _fgPid = (int)pid;
            }
            foreach (var n in names)
            {
                string t = n.Trim().ToLowerInvariant();
                if (t.EndsWith(".exe")) t = t[..^4];
                if (t.Length > 0 && t == _fgName) return true;
            }
        }
        catch { }
        return false;
    }

    internal const int WM_HOTKEY = 0x0312;
    [DllImport("user32.dll")] internal static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);
    [DllImport("user32.dll")] internal static extern bool UnregisterHotKey(IntPtr hWnd, int id);
}
