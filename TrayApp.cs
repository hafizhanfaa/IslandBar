using Microsoft.Win32;

namespace IslandBar;

/// <summary>Ikon tray + menu, dan pemilik jendela island.</summary>
sealed class TrayApp : ApplicationContext
{
    const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    const string AppName = "IslandBar";

    readonly NotifyIcon _tray;
    readonly BarForm _bar;
    BarForm? _bar2;                        // bar monitor kedua (mode "Kedua monitor")
    readonly TrayMenu _menu;

    public TrayApp()
    {
        if (IsStartupEnabled()) RemoveStartupDelay();
        _bar = new BarForm();
        _menu = new TrayMenu(_bar, () => { _bar2?.Hide(); _bar.FadeOutThen(ExitThread); });

        _tray = new NotifyIcon
        {
            Icon = LoadIcon(),
            Text = "IslandBar",
            Visible = true
        };
        _tray.MouseUp += (_, e) =>
        {
            if (e.Button == MouseButtons.Left || e.Button == MouseButtons.Right) _menu.OpenAt(Cursor.Position);
        };

        _bar.Show();
        Settings.Changed += SyncMirror;
        SystemEvents.DisplaySettingsChanged += OnDisplays;
        SystemEvents.UserPreferenceChanged += OnPreference;
        SyncMirror();
    }

    void OnDisplays(object? s, EventArgs e)
    {
        try { _bar.BeginInvoke(new Action(SyncMirror)); } catch { }
    }

    // Windows berpindah mode gelap / terang saat jendela Pengaturan terbuka
    void OnPreference(object? s, UserPreferenceChangedEventArgs e)
    {
        if (e.Category != UserPreferenceCategory.General) return;
        try { _bar.BeginInvoke(new Action(Ui.ApplyTheme)); } catch { }
    }

    // Mode "Kedua monitor": bar kedua di monitor kedua (hanya bila monitor itu ada), dibuat / dibuang mengikuti pengaturan dan colok-cabut monitor
    void SyncMirror()
    {
        bool want = Settings.Monitor == 2 && Screen.AllScreens.Length > 1 && !_bar.IsDisposed;
        if (want && _bar2 == null)
        {
            _bar2 = new BarForm(null, _bar);
            _bar.Peer = _bar2;
            _bar2.Show();
        }
        else if (!want && _bar2 != null)
        {
            _bar.Peer = null;
            _bar2.Dispose();
            _bar2 = null;
        }
    }

    public void Cleanup()
    {
        _tray.Visible = false;
        _tray.Dispose();
        Settings.Changed -= SyncMirror;
        SystemEvents.DisplaySettingsChanged -= OnDisplays;
        SystemEvents.UserPreferenceChanged -= OnPreference;
        _menu.Dispose();
        _bar.Peer = null;
        _bar2?.Dispose();
        _bar.Dispose();
    }

    // Logo aplikasi (Assets/icon.ico, ditanam di exe); ukuran dipilih sesuai DPI tray
    static Icon LoadIcon()
    {
        try
        {
            using var st = typeof(TrayApp).Assembly.GetManifestResourceStream("icon.ico");
            if (st != null) return new Icon(st, SystemInformation.SmallIconSize);
        }
        catch { }
        return SystemIcons.Application;
    }

    internal static bool IsStartupEnabled()
    {
        using var k = Registry.CurrentUser.OpenSubKey(RunKey);
        return k?.GetValue(AppName) != null;
    }

    const string DelayKey = @"Software\Microsoft\Windows\CurrentVersion\Explorer\Serialize";
    const string DelayName = "StartupDelayInMSec";
    const string OwnKey = @"Software\IslandBar";
    const string DelayPrev = "StartupDelayPrev";           // nilai sebelum diubah ("none" = tidak ada); juga dibaca uninstall.bat

    // Windows menunda aplikasi startup ~10 detik setelah masuk; nilai 0 membuatnya langsung berjalan (berlaku untuk semua aplikasi startup akun ini)
    static void RemoveStartupDelay()
    {
        try
        {
            using var k = Registry.CurrentUser.CreateSubKey(DelayKey);
            object? old = k.GetValue(DelayName);
            if (old is int and 0 || (old != null && old is not int)) return;
            using (var own = Registry.CurrentUser.CreateSubKey(OwnKey))
                own.SetValue(DelayPrev, old is int v ? ((uint)v).ToString() : "none", RegistryValueKind.String);
            k.SetValue(DelayName, 0, RegistryValueKind.DWord);
        }
        catch { }
    }

    // Kembalikan jeda startup seperti semula, hanya bila IslandBar yang mengubahnya dan nilainya belum diubah lagi
    static void RestoreStartupDelay()
    {
        try
        {
            using var own = Registry.CurrentUser.OpenSubKey(OwnKey, writable: true);
            if (own?.GetValue(DelayPrev) is not string prev) return;
            using (var k = Registry.CurrentUser.OpenSubKey(DelayKey, writable: true))
                if (k?.GetValue(DelayName) is int and 0)
                {
                    if (uint.TryParse(prev, out uint v)) k.SetValue(DelayName, unchecked((int)v), RegistryValueKind.DWord);
                    else k.DeleteValue(DelayName, throwOnMissingValue: false);
                }
            own.DeleteValue(DelayPrev, throwOnMissingValue: false);
        }
        catch { }
    }

    internal static void SetStartup(bool on)
    {
        using var k = Registry.CurrentUser.OpenSubKey(RunKey, writable: true);
        if (k == null) return;
        if (on) { k.SetValue(AppName, $"\"{Environment.ProcessPath}\""); RemoveStartupDelay(); }
        else { k.DeleteValue(AppName, throwOnMissingValue: false); RestoreStartupDelay(); }
    }
}
