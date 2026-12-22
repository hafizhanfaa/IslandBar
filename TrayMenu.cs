using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;

namespace IslandBar;

/// <summary>
/// Menu klik-kanan ikon tray, digambar sendiri (bukan ContextMenuStrip): kartu gelap bersudut bulat dengan cahaya lavender,
/// header berisi logo spektrum (bergoyang saat musik diputar) + lagu yang sedang diputar, baris bersorot halus,
/// switch pil untuk "Mulai bersama Windows", dan tombol Keluar bernuansa merah muda.
/// Menutup sendiri saat kehilangan fokus / Esc. Timer animasi hanya hidup selama menu terbuka.
/// </summary>
sealed class TrayMenu : Form
{
    // Ukuran (DIP)
    const float W = 288, H = 232, Pad = 8, ItemH = 42;
    const int ItemSettings = 0, ItemStartup = 1, ItemExit = 2;

    readonly Func<bool> _getStartup;
    readonly Action<bool> _setStartup;
    readonly Action _openSettings, _exit;
    readonly Func<(string Title, string Artist, bool Playing)?> _now;
    long _tT;
    readonly FrameTimer _t = new() { Interval = 1 };

    float _s = 1f, _swPos;
    int _hot = -1;
    bool _startup;
    double _phase;
    long _hiddenAt;
    (string Title, string Artist, bool Playing)? _np;
    readonly float[] _hv = new float[3];

    public TrayMenu(Func<bool> getStartup, Action<bool> setStartup, Action openSettings, Action exit,
                    Func<(string Title, string Artist, bool Playing)?> now)
    {
        _getStartup = getStartup; _setStartup = setStartup; _openSettings = openSettings; _exit = exit; _now = now;

        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.Manual;
        AutoScaleMode = AutoScaleMode.None;
        TopMost = true;
        DoubleBuffered = true;
        BackColor = Ui.Bg;
        Text = "IslandBar";
        Size = new Size(10, 10);

        _t.Tick += (_, _) =>
        {
            float dt = Motion.Dt(ref _tT), k = Motion.K(0.30f, dt);
            _phase += 0.05 * dt;
            for (int i = 0; i < 3; i++) _hv[i] += ((_hot == i ? 1f : 0f) - _hv[i]) * k;
            _swPos += ((_startup ? 1f : 0f) - _swPos) * k;
            Invalidate();
        };
    }

    protected override CreateParams CreateParams
    {
        get
        {
            var cp = base.CreateParams;
            cp.ExStyle |= 0x80;                                  // WS_EX_TOOLWINDOW: tidak muncul di Alt+Tab
            if (!Ui.IsWin11) cp.ClassStyle |= 0x20000;           // CS_DROPSHADOW (Windows 10); Windows 11 memakai bayangan DWM
            return cp;
        }
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        if (Ui.IsWin11)
        {
            Ui.Dwm(Handle, 33, 2);                               // sudut bulat
            Ui.Dwm(Handle, 34, Ui.Cref(Ui.Line));                // warna tepi
        }
    }

    // Buka / tutup
    public void OpenAt(Point cursor)
    {
        if (Environment.TickCount64 - _hiddenAt < 250) return;    // klik ikon saat menu terbuka = menutup (bukan membuka lagi)

        _s = Math.Max(1f, DeviceDpi / 96f);
        _np = _now();
        _startup = _getStartup();
        _swPos = _startup ? 1f : 0f;
        _hot = -1;
        Array.Clear(_hv);

        int w = (int)Math.Round(W * _s), h = (int)Math.Round(H * _s), m = (int)Math.Round(8 * _s);
        var wa = Screen.FromPoint(cursor).WorkingArea;
        int x = Math.Clamp(cursor.X - w / 2, wa.Left + m, Math.Max(wa.Left + m, wa.Right - w - m));
        int y = cursor.Y > wa.Bottom ? wa.Bottom - h - m
              : cursor.Y < wa.Top ? wa.Top + m
              : Math.Clamp(cursor.Y - h, wa.Top + m, Math.Max(wa.Top + m, wa.Bottom - h - m));
        Bounds = new Rectangle(x, y, w, h);

        if (!Ui.IsWin11)                                         // Windows 10: bulatkan sudut dengan region
        {
            var old = Region;
            using var p = Ui.Round(new RectangleF(0, 0, w, h), 14 * _s);
            Region = new Region(p);
            old?.Dispose();
        }

        Show();
        Activate();
        SetForegroundWindow(Handle);
        _t.Start();
    }

    protected override void OnDeactivate(EventArgs e)
    {
        base.OnDeactivate(e);
        Hide();
    }

    protected override void OnVisibleChanged(EventArgs e)
    {
        base.OnVisibleChanged(e);
        if (!Visible) { _t.Stop(); _hiddenAt = Environment.TickCount64; }
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (keyData == Keys.Escape) { Hide(); return true; }
        return base.ProcessCmdKey(ref msg, keyData);
    }

    // Tata letak
    RectangleF ItemRect(int i)
    {
        float y = i switch { ItemSettings => 82f, ItemStartup => 124f, _ => 182f };
        return new RectangleF(Pad * _s, y * _s, (W - 2 * Pad) * _s, ItemH * _s);
    }

    int HitItem(Point p)
    {
        for (int i = 0; i < 3; i++) if (ItemRect(i).Contains(p)) return i;
        return -1;
    }

    // Gambar
    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        Ui.Quality(g);
        float s = _s, w = Width, h = Height;
        g.Clear(Ui.Bg);

        // cahaya lavender lembut di sudut kiri atas
        using (var gp = new GraphicsPath())
        {
            gp.AddEllipse(-90 * s, -120 * s, 320 * s, 250 * s);
            using var pg = new PathGradientBrush(gp)
            {
                CenterColor = Ui.Alpha(Ui.Accent, 46),
                SurroundColors = new[] { Color.FromArgb(0, Ui.Accent) }
            };
            g.FillPath(pg, gp);
        }

        // header: logo spektrum + nama + lagu yang diputar
        float lh = 28 * s, lx = 20 * s, ly = 18 * s;
        bool playing = _np is { Playing: true };
        Ui.Logo(g, lx, ly, lh, _phase, playing);
        float tx = lx + Ui.LogoWidth(lh) + 14 * s, tw = w - tx - 18 * s;
        using (var tb = new SolidBrush(Ui.Text))
            g.DrawString("IslandBar", Ui.F(16 * s, true), tb, new RectangleF(tx, 15 * s, tw, 22 * s), Ui.LeftMid);

        string np = _np is { } n
            ? (n.Playing ? "" : "Dijeda · ") + (string.IsNullOrWhiteSpace(n.Artist) ? n.Title : $"{n.Title} — {n.Artist}")
            : "Belum ada musik diputar";
        using (var db = new SolidBrush(playing ? Ui.Mix(Ui.Dim, Ui.Accent, 0.55f) : Ui.Dim))
            g.DrawString(np, Ui.F(12 * s), db, new RectangleF(tx, 38 * s, tw, 18 * s), Ui.LeftMid);

        using (var lp = new Pen(Ui.Line, Math.Max(1f, s)))
        {
            g.DrawLine(lp, 18 * s, 70 * s, w - 18 * s, 70 * s);
            g.DrawLine(lp, 18 * s, 172 * s, w - 18 * s, 172 * s);
        }

        // baris
        DrawItem(g, ItemSettings, "Pengaturan", Glyph.Sliders, false);
        DrawItem(g, ItemStartup, "Mulai bersama Windows", Glyph.Bolt, true);
        DrawItem(g, ItemExit, "Keluar", Glyph.Power, false);

        // tepi tipis (Windows 10 tanpa DWM)
        if (!Ui.IsWin11)
        {
            using var bp = new Pen(Ui.Line, Math.Max(1f, s));
            using var path = Ui.Round(new RectangleF(0.5f, 0.5f, w - 1, h - 1), 14 * s);
            g.DrawPath(bp, path);
        }
    }

    void DrawItem(Graphics g, int i, string label, Glyph glyph, bool hasSwitch)
    {
        float s = _s, hv = _hv[i];
        var r = ItemRect(i);
        bool exit = i == ItemExit;
        var tint = exit ? Ui.Danger : Color.White;

        if (hv > 0.01f)
        {
            using var hp = Ui.Round(r, 12 * s);
            using var hb = new SolidBrush(Ui.Alpha(tint, (int)((exit ? 34 : 16) * hv)));
            g.FillPath(hb, hp);
        }

        var ic = exit ? Ui.Danger : Ui.Mix(Ui.Dim, Ui.Accent, hv);
        Ui.Icon(g, glyph, r.X + 24 * s, r.Y + r.Height / 2, s, ic);

        var tc = exit ? Ui.Mix(Ui.Text, Ui.Danger, 0.35f + 0.65f * hv) : Ui.Text;
        float right = hasSwitch ? 66 * s : 14 * s;
        using (var tb = new SolidBrush(tc))
            g.DrawString(label, Ui.F(14 * s), tb, new RectangleF(r.X + 48 * s, r.Y, r.Width - 48 * s - right, r.Height), Ui.LeftMid);

        if (hasSwitch)
            Ui.Switch(g, r.Right - 14 * s - 42 * s, r.Y + (r.Height - 24 * s) / 2, s, _swPos, hv > 0.3f);
    }

    // Mouse
    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        int i = HitItem(e.Location);
        if (i != _hot) { _hot = i; Cursor = i >= 0 ? Cursors.Hand : Cursors.Default; }
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        _hot = -1;
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if (e.Button != MouseButtons.Left) return;
        int i = HitItem(e.Location);
        if (i < 0) return;

        if (i == ItemStartup)
        {
            _startup = !_startup;
            _setStartup(_startup);
            return;
        }
        Hide();
        BeginInvoke(new Action(() => { if (i == ItemSettings) _openSettings(); else _exit(); }));
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) _t.Dispose();
        base.Dispose(disposing);
    }

    [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr hWnd);
}
