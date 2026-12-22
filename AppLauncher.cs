using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

namespace IslandBar;

/// <summary>Aplikasi sumber musik: ikon, deteksi layanan web, membuka, dan menutupnya.</summary>
internal static class AppLauncher
{
    delegate bool EnumProc(IntPtr h, IntPtr l);
    [DllImport("user32.dll")] static extern bool EnumWindows(EnumProc cb, IntPtr l);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32.dll")] static extern bool IsIconic(IntPtr h);
    [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr h, int cmd);
    [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr h);
    [DllImport("user32.dll")] static extern bool PostMessage(IntPtr h, uint msg, IntPtr w, IntPtr l);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetWindowText(IntPtr h, StringBuilder sb, int max);

    [DllImport("user32.dll")] static extern IntPtr GetWindow(IntPtr h, uint cmd);
    [DllImport("user32.dll", EntryPoint = "GetWindowLongW")] static extern int GetWindowLong(IntPtr h, int idx);
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr h, StringBuilder sb, int max);
    [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr h, int attr, out int v, int size);
    [DllImport("kernel32.dll")] static extern IntPtr OpenProcess(uint access, bool inherit, uint pid);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern bool QueryFullProcessImageName(IntPtr h, uint flags, StringBuilder sb, ref uint size);
    [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);

    const uint WM_CLOSE = 0x0010;
    const int SW_RESTORE = 9;

    static readonly string[] Browsers = { "chrome", "msedge", "edge", "brave", "opera", "vivaldi", "firefox" };

    public static bool IsBrowserSource(string? id)
    {
        string low = (id ?? "").ToLowerInvariant();
        foreach (var b in Browsers) if (low.Contains(b)) return true;
        return false;
    }

    /// <summary>Nama layanan dari judul jendela browser yang memuat judul lagu ("" bila tidak ketemu).</summary>
    public static string DetectWebService(string? trackTitle)
    {
        if (string.IsNullOrWhiteSpace(trackTitle)) return "";
        foreach (var (_, title, _) in Windows())
        {
            if (!title.Contains(trackTitle, StringComparison.OrdinalIgnoreCase)) continue;
            string t = title.ToLowerInvariant();
            if (t.Contains("youtube music")) return "YouTube Music";
            if (t.Contains("spotify")) return "Spotify";
            if (t.Contains("soundcloud")) return "SoundCloud";
            if (t.Contains("apple music")) return "Apple Music";
            if (t.Contains("youtube")) return "YouTube";
        }
        return "";
    }

    public static Bitmap? GetIcon(string? app)
    {
        foreach (var p in Find(app))
        {
            try
            {
                string? path = p.MainModule?.FileName;
                if (string.IsNullOrEmpty(path)) continue;
                using var ic = Icon.ExtractAssociatedIcon(path);
                if (ic != null) return ic.ToBitmap();
            }
            catch { }
            finally { p.Dispose(); }
        }
        return null;
    }

    /// <summary>Tampilkan jendela aplikasi sumber di depan (untuk browser: jendela yang memuat lagu ini).</summary>
    public static void Activate(string? app, string? title, string? artist, string? logo, string service)
    {
        try
        {
            IntPtr h = FindWindow(app, title);
            if (h == IntPtr.Zero) return;
            if (IsIconic(h)) ShowWindow(h, SW_RESTORE);
            SetForegroundWindow(h);
        }
        catch { }
    }

    /// <summary>Tutup aplikasi pemutar. Tab browser biasa tidak ditutup (jendelanya berisi tab lain); jendela PWA ditutup.</summary>
    public static void CloseApp(string? app, string? title, string? artist, string? logo, string service)
    {
        try
        {
            if (IsBrowserSource(app))
            {
                if ((app ?? "").Contains("_crx_", StringComparison.OrdinalIgnoreCase) || logo == service)
                {
                    IntPtr h = FindWindow(app, title);
                    if (h != IntPtr.Zero) PostMessage(h, WM_CLOSE, IntPtr.Zero, IntPtr.Zero);
                }
                return;
            }
            var ps = Find(app);
            foreach (var p in ps) { try { p.CloseMainWindow(); } catch { } }
            Task.Delay(1500).ContinueWith(_ =>
            {
                foreach (var p in ps)
                {
                    try { if (!p.HasExited) p.Kill(); } catch { }
                    p.Dispose();
                }
            });
        }
        catch { }
    }


    /// <summary>Nama proses yang punya jendela terlihat (sedang berjalan).</summary>
    public static HashSet<string> RunningNames()
    {
        var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var seen = new Dictionary<uint, string>();
        foreach (var (_, _, pid) in Windows())
        {
            if (!seen.TryGetValue(pid, out var n))
            {
                try { using var p = Process.GetProcessById((int)pid); n = p.ProcessName; }
                catch { n = ""; }
                seen[pid] = n;
            }
            if (n.Length > 0) set.Add(n);
        }
        return set;
    }

    /// <summary>Tampilkan jendela proses bernama ini di depan; false bila tidak ada jendelanya.</summary>
    public static bool Focus(string procName)
    {
        try
        {
            IntPtr h = FindWindow(procName, null);
            if (h == IntPtr.Zero) return false;
            if (IsIconic(h)) ShowWindow(h, SW_RESTORE);
            SetForegroundWindow(h);
            return true;
        }
        catch { return false; }
    }


    public static IntPtr Foreground => GetForegroundWindow();

    static string? ProcPath(uint pid)
    {
        IntPtr h = OpenProcess(0x1000 /* PROCESS_QUERY_LIMITED_INFORMATION */, false, pid);
        if (h == IntPtr.Zero) return null;
        try
        {
            var sb = new StringBuilder(520);
            uint n = (uint)sb.Capacity;
            return QueryFullProcessImageName(h, 0, sb, ref n) ? sb.ToString() : null;
        }
        finally { CloseHandle(h); }
    }

    /// <summary>Aplikasi yang tampil di taskbar Windows: jendela utama terlihat, tanpa pemilik, tidak tersembunyi. Satu per proses.</summary>
    static List<(string Path, string Name, IntPtr Hwnd, string Key)>? _ra;
    static long _raAt;

    /// <summary>Daftar jendela berjalan terakhir bila masih segar (1,5 dtk), agar klik dan hover tidak menunggu pemindaian ulang.</summary>
    public static List<(string Path, string Name, IntPtr Hwnd, string Key)> RunningAppsFast()
        => _ra != null && Environment.TickCount64 - _raAt < 1500 ? _ra : RunningApps();

    public static List<(string Path, string Name, IntPtr Hwnd, string Key)> RunningApps()
    {
        var res = new List<(string, string, IntPtr, string)>();
        var keys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        uint self = (uint)Environment.ProcessId;
        var cls = new StringBuilder(128);
        foreach (var (h, title, pid) in Windows())
        {
            if (pid == self) continue;
            if (GetWindow(h, 4 /* GW_OWNER */) != IntPtr.Zero) continue;
            int ex = GetWindowLong(h, -20);
            if ((ex & 0x80) != 0 && (ex & 0x40000) == 0) continue;                      // jendela alat, kecuali yang menyatakan diri jendela aplikasi
            if (DwmGetWindowAttribute(h, 14 /* DWMWA_CLOAKED */, out int cloaked, sizeof(int)) == 0 && cloaked != 0) continue;
            cls.Clear();
            GetClassName(h, cls, cls.Capacity);
            string c = cls.ToString();
            if (c is "Progman" or "WorkerW" or "Shell_TrayWnd" or "Shell_SecondaryTrayWnd") continue;
            string? path = ProcPath(pid);
            if (path == null) continue;
            string name = System.IO.Path.GetFileNameWithoutExtension(path), key = path;
            if (name.Equals("ApplicationFrameHost", StringComparison.OrdinalIgnoreCase)) { key = "uwp:" + title; name = title; }
            if (!keys.Add(key)) continue;
            res.Add((path, name, h, key));
        }
        _ra = res; _raAt = Environment.TickCount64;
        return res;
    }

    /// <summary>Seperti klik ikon taskbar: jendela di depan diminimalkan, selain itu dimunculkan.</summary>
    public static void Toggle(IntPtr h)
    {
        try
        {
            if (h == IntPtr.Zero) return;
            if (GetForegroundWindow() == h && !IsIconic(h)) { ShowWindow(h, 6 /* SW_MINIMIZE */); return; }
            if (IsIconic(h)) ShowWindow(h, SW_RESTORE);
            SetForegroundWindow(h);
        }
        catch { }
    }

    /// <summary>Jendela utama aplikasi yang sedang berjalan menurut nama proses (kosong bila tidak berjalan).</summary>
    /// <summary>Semua jendela aplikasi (bertajuk, terlihat) milik proses bernama procName, untuk preview multi-jendela.</summary>
    public static List<IntPtr> WindowsOf(string procName)
    {
        var res = new List<IntPtr>();
        try
        {
            uint self = (uint)Environment.ProcessId;
            var cls = new StringBuilder(128);
            foreach (var (h, title, pid) in Windows())
            {
                if (pid == self || title.Length == 0) continue;
                if (GetWindow(h, 4 /* GW_OWNER */) != IntPtr.Zero) continue;
                int ex = GetWindowLong(h, -20);
                if ((ex & 0x80) != 0 && (ex & 0x40000) == 0) continue;
                if (DwmGetWindowAttribute(h, 14, out int cloaked, sizeof(int)) == 0 && cloaked != 0) continue;
                cls.Clear(); GetClassName(h, cls, cls.Capacity);
                if (cls.ToString() is "Progman" or "WorkerW" or "Shell_TrayWnd" or "Shell_SecondaryTrayWnd") continue;
                string? path = ProcPath(pid);
                if (path != null && string.Equals(System.IO.Path.GetFileNameWithoutExtension(path), procName, StringComparison.OrdinalIgnoreCase)) res.Add(h);
            }
        }
        catch { }
        return res;
    }

    public static IntPtr WindowOf(string procName)
    {
        try
        {
            foreach (var r in RunningAppsFast())
                if (string.Equals(System.IO.Path.GetFileNameWithoutExtension(r.Path), procName, StringComparison.OrdinalIgnoreCase)) return r.Hwnd;
        }
        catch { }
        return IntPtr.Zero;
    }

    /// <summary>Seperti <see cref="WindowOf(string)"/>, dengan cadangan: cocokkan nama tampilan (aplikasi Microsoft / Store tidak punya proses sendiri).</summary>
    public static IntPtr WindowOf(string procName, string name)
    {
        var h = WindowOf(procName);
        if (h != IntPtr.Zero || string.IsNullOrWhiteSpace(name)) return h;
        try
        {
            string n = name.Replace(" ", "");
            foreach (var r in RunningAppsFast())
            {
                string t = (r.Name ?? "").Replace(" ", "");
                if (t.Length > 0 && (t.Equals(n, StringComparison.OrdinalIgnoreCase) || t.Contains(n, StringComparison.OrdinalIgnoreCase) || n.Contains(t, StringComparison.OrdinalIgnoreCase))) return r.Hwnd;
            }
        }
        catch { }
        return IntPtr.Zero;
    }

    public static string TitleOf(IntPtr h)
    {
        try
        {
            if (h == IntPtr.Zero) return "";
            var sb = new StringBuilder(256);
            GetWindowText(h, sb, sb.Capacity);
            return sb.ToString();
        }
        catch { return ""; }
    }

    public static bool IsMinimized(IntPtr h) => h != IntPtr.Zero && IsIconic(h);

    public static void CloseWindow(IntPtr h)
    {
        if (h != IntPtr.Zero) PostMessage(h, WM_CLOSE, IntPtr.Zero, IntPtr.Zero);
    }

    // Pencarian

    static List<Process> Find(string? app)
    {
        var l = new List<Process>();
        if (string.IsNullOrWhiteSpace(app)) return l;
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var n in Names(app))
        {
            if (!seen.Add(n)) continue;
            try { l.AddRange(Process.GetProcessesByName(n)); } catch { }
            if (l.Count > 0) break;
        }
        return l;
    }

    static IEnumerable<string> Names(string id)
    {
        int bang = id.LastIndexOf('!');
        string tail = bang >= 0 ? id[(bang + 1)..] : id;
        if (tail.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) tail = tail[..^4];
        if (tail.Length == 0) yield break;
        yield return tail;
        int dot = tail.IndexOf('.');
        if (dot > 0) yield return tail[..dot];
        int last = tail.LastIndexOf('.');
        if (last >= 0 && last < tail.Length - 1) yield return tail[(last + 1)..];
        if (tail.StartsWith("edge", StringComparison.OrdinalIgnoreCase)) yield return "msedge";
    }

    static IntPtr FindWindow(string? app, string? title)
    {
        var pids = new HashSet<uint>();
        foreach (var p in Find(app)) { pids.Add((uint)p.Id); p.Dispose(); }
        if (pids.Count == 0) return IntPtr.Zero;
        IntPtr any = IntPtr.Zero;
        foreach (var (h, t, pid) in Windows())
        {
            if (!pids.Contains(pid)) continue;
            if (!string.IsNullOrWhiteSpace(title) && t.Contains(title, StringComparison.OrdinalIgnoreCase)) return h;
            if (any == IntPtr.Zero) any = h;
        }
        return any;
    }

    static List<(IntPtr H, string Title, uint Pid)> Windows()
    {
        var l = new List<(IntPtr, string, uint)>();
        var sb = new StringBuilder(512);
        EnumWindows((h, _) =>
        {
            if (!IsWindowVisible(h)) return true;
            sb.Clear();
            if (GetWindowText(h, sb, sb.Capacity) <= 0) return true;
            string t = sb.ToString();
            GetWindowThreadProcessId(h, out uint pid);
            l.Add((h, t, pid));
            return true;
        }, IntPtr.Zero);
        return l;
    }
}
