using System.Diagnostics;
using NAudio.CoreAudioApi;

namespace IslandBar.Services;

/// <summary>
/// Volume untuk slider popup: volume aplikasi sumber musik bila sesinya ditemukan,
/// kalau tidak volume utama perangkat keluaran bawaan.
/// </summary>
internal sealed class VolumeService : IDisposable
{
    MMDeviceEnumerator? _en;
    MMDevice? _dev;
    string _target = "";
    readonly List<SimpleAudioVolume> _app = new();
    long _scanAt;

    public bool Open()
    {
        try
        {
            _en ??= new MMDeviceEnumerator();
            _dev?.Dispose();
            _dev = _en.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia);
            Scan();
            return true;
        }
        catch { _dev = null; return false; }
    }

    /// <summary>Aplikasi sumber (AUMID atau nama proses); kosong = volume utama.</summary>
    public void SetTarget(string? app)
    {
        _target = (app ?? "").ToLowerInvariant();
        Scan();
    }

    void Scan()
    {
        _app.Clear();
        _scanAt = Environment.TickCount64;
        if (_dev == null || _target.Length == 0) return;
        try
        {
            var mgr = _dev.AudioSessionManager;
            mgr.RefreshSessions();
            var ss = mgr.Sessions;
            for (int i = 0; i < ss.Count; i++)
            {
                var s = ss[i];
                string name;
                try { name = Process.GetProcessById((int)s.GetProcessID).ProcessName.ToLowerInvariant(); }
                catch { continue; }
                if (name.Length >= 3 && _target.Contains(name)) _app.Add(s.SimpleAudioVolume);
            }
        }
        catch { _app.Clear(); }
    }

    void Rescan()
    {
        if (_target.Length > 0 && (_app.Count == 0 || Environment.TickCount64 - _scanAt > 3000)) Scan();
    }

    public float Level
    {
        get
        {
            try
            {
                Rescan();
                if (_app.Count > 0) return _app[0].Volume;
                return _dev?.AudioEndpointVolume.MasterVolumeLevelScalar ?? 0f;
            }
            catch { _app.Clear(); return 0f; }
        }
    }

    public bool Muted
    {
        get
        {
            try
            {
                if (_app.Count > 0) return _app[0].Mute;
                return _dev?.AudioEndpointVolume.Mute ?? false;
            }
            catch { _app.Clear(); return false; }
        }
    }

    public void SetLevel(float v)
    {
        v = Math.Clamp(v, 0f, 1f);
        try
        {
            Rescan();
            if (_app.Count > 0)
            {
                foreach (var a in _app) { a.Volume = v; if (v > 0f && a.Mute) a.Mute = false; }
            }
            else if (_dev != null)
            {
                var e = _dev.AudioEndpointVolume;
                e.MasterVolumeLevelScalar = v;
                if (v > 0f && e.Mute) e.Mute = false;
            }
        }
        catch { _app.Clear(); }
    }

    public void ToggleMute()
    {
        try
        {
            if (_app.Count > 0) { bool m = !_app[0].Mute; foreach (var a in _app) a.Mute = m; }
            else if (_dev != null) _dev.AudioEndpointVolume.Mute = !_dev.AudioEndpointVolume.Mute;
        }
        catch { _app.Clear(); }
    }

    public void Close()
    {
        _app.Clear();
        try { _dev?.Dispose(); } catch { }
        _dev = null;
    }

    public void Dispose()
    {
        Close();
        try { _en?.Dispose(); } catch { }
        _en = null;
    }
}
