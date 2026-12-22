using System.Runtime.InteropServices;
using System.Text;

namespace IslandBar;

// Deteksi jendela latar depan yang benar-benar menutupi seluruh monitor (game / video layar penuh).
// Jendela yang hanya dimaksimalkan berhenti di atas taskbar sehingga tidak dihitung.
internal static class FsProbe
{
    [StructLayout(LayoutKind.Sequential)] struct RECT { public int L, T, R, B; }
    [StructLayout(LayoutKind.Sequential)] struct MONITORINFO { public int cbSize; public RECT rcMonitor, rcWork; public uint dwFlags; }

    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out RECT r);
    [DllImport("user32.dll")] static extern IntPtr MonitorFromWindow(IntPtr h, uint flags);
    [DllImport("user32.dll")] static extern bool GetMonitorInfo(IntPtr mon, ref MONITORINFO mi);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32.dll")] static extern bool IsIconic(IntPtr h);
    [DllImport("user32.dll")] static extern bool IsZoomed(IntPtr h);
    [DllImport("user32.dll", EntryPoint = "GetWindowLongW")] static extern int GetStyle(IntPtr h, int index);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr h, StringBuilder sb, int max);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);

    [DllImport("user32.dll")] static extern IntPtr GetWindow(IntPtr h, uint cmd);
    [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr h, int attr, out int val, int size);

    static readonly string[] ShellClasses =
    {
        "Progman", "WorkerW", "Shell_TrayWnd", "Shell_SecondaryTrayWnd", "NotifyIconOverflowWindow",
        "TopLevelWindowForOverflowXamlIsland", "XamlExplorerHostIslandWindow", "Windows.UI.Core.CoreWindow"
    };

    // barMonitor = monitor tempat bar tampil (0 = tidak dibatasi). Game layar penuh di monitor LAIN tidak menyembunyikan bar.
    internal static bool ForegroundOnBarMonitor(IntPtr barMonitor)
    {
        try { var h = GetForegroundWindow(); return barMonitor == IntPtr.Zero || h == IntPtr.Zero || MonitorFromWindow(h, 2) == barMonitor; }
        catch { return true; }
    }

    internal static bool ForegroundCoversScreen(IntPtr barMonitor = default)
    {
        try
        {
            var h = GetForegroundWindow();
            if (h == IntPtr.Zero || !IsWindowVisible(h) || IsIconic(h)) return false;
            GetWindowThreadProcessId(h, out uint pid);
            if (pid == (uint)Environment.ProcessId) return false;
            var sb = new StringBuilder(64);
            GetClassName(h, sb, sb.Capacity);
            if (Array.IndexOf(ShellClasses, sb.ToString()) >= 0) return false;
            if (!GetWindowRect(h, out var r)) return false;
            var mi = new MONITORINFO { cbSize = Marshal.SizeOf<MONITORINFO>() };
            var mon = MonitorFromWindow(h, 2);
            if (barMonitor != IntPtr.Zero && mon != barMonitor) return false;
            if (!GetMonitorInfo(mon, ref mi)) return false;
            bool covers = r.L <= mi.rcMonitor.L && r.T <= mi.rcMonitor.T && r.R >= mi.rcMonitor.R && r.B >= mi.rcMonitor.B;
            if (!covers) return false;
            bool caption = (GetStyle(h, -16) & 0x00C00000) == 0x00C00000;
            return !(caption && IsZoomed(h));                       // maksimal biasa dengan taskbar disembunyikan otomatis: bukan layar penuh
        }
        catch { return false; }
    }

    // Ada jendela lain (bukan milik kita / shell, tidak transparan, tidak ter-cloak) di atas taskbar dalam urutan z yang menutupi seluruh
    // area taskbar: taskbar tidak terlihat, jadi bar ikut disembunyikan.
    internal static bool TaskbarOccluded(IntPtr tb)
    {
        try
        {
            if (tb == IntPtr.Zero || !GetWindowRect(tb, out var tr)) return false;
            if (tr.R <= tr.L || tr.B <= tr.T) return false;
            var fg = GetForegroundWindow();
            if (fg == IntPtr.Zero) return false;
            var h = GetWindow(tb, 3);                                   // GW_HWNDPREV: naik ke jendela di atasnya
            for (int n = 0; h != IntPtr.Zero && n < 400; n++, h = GetWindow(h, 3))
            {
                if (h != fg) continue;                                  // hanya jendela latar depan: panel tray / jam / Wi-Fi (flyout shell) bukan penutup
                if (!IsWindowVisible(h) || IsIconic(h)) continue;
                if (!GetWindowRect(h, out var r)) continue;
                if (r.L > tr.L || r.T > tr.T || r.R < tr.R || r.B < tr.B) continue;
                if ((GetStyle(h, -20) & 0x20) != 0) continue;           // WS_EX_TRANSPARENT: lolos klik, bukan penutup
                if (DwmGetWindowAttribute(h, 14, out int cloaked, 4) == 0 && cloaked != 0) continue;
                GetWindowThreadProcessId(h, out uint pid);
                if (pid == (uint)Environment.ProcessId || IsShellProcess(pid)) continue;
                var sb = new StringBuilder(64);
                GetClassName(h, sb, sb.Capacity);
                if (Array.IndexOf(ShellClasses, sb.ToString()) >= 0) continue;
                return true;
            }
        }
        catch { }
        return false;
    }

    static readonly string[] ShellProcs = { "explorer", "shellexperiencehost", "startmenuexperiencehost", "searchhost", "searchapp", "textinputhost", "lockapp", "applicationframehost", "dwm" };
    static readonly Dictionary<uint, bool> ShellPid = new();
    static bool IsShellProcess(uint pid)
    {
        if (ShellPid.TryGetValue(pid, out var v)) return v;
        bool r = false;
        try { using var p = System.Diagnostics.Process.GetProcessById((int)pid); r = Array.IndexOf(ShellProcs, p.ProcessName.ToLowerInvariant()) >= 0; } catch { }
        if (ShellPid.Count > 256) ShellPid.Clear();
        ShellPid[pid] = r;
        return r;
    }
}
