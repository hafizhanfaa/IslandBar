using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;

namespace IslandBar;

/// <summary>
/// Menu klik ikon tray, digambar sendiri (bukan ContextMenuStrip): logo + nama (dan lagu bila ada musik), Pengaturan,
/// "Mulai bersama Windows", lalu Keluar, dipisah garis tipis. Hanya warna netral, gelap atau terang sesuai tema. Menutup sendiri saat kehilangan fokus / Esc.
/// Bisa dipakai dengan keyboard (panah atau Tab untuk berpindah, Enter / Spasi untuk memilih). Timer animasi hanya hidup selama menu terbuka.
/// </summary>
sealed class TrayMenu : Form
{
    // Ukuran (DIP)
    const float W = 276, Pad = 8, HeadH = 66, RowH = 42, Gap = 13;       // Gap = ruang garis pemisah
    const int Open = 0, Startup = 1, Exit = 2, Count = 3;

    readonly BarForm _bar;
    readonly Action _exit;
    readonly FrameTimer _t = new() { Interval = 1 };
    readonly float[] _hv = new float[Count];

    float _s = 1f, _startPos, _openP;
    int _hot = -1, _kb = -1;
    bool _startup;
    double _phase;
    long _hiddenAt, _tT, _openT0;
    int _top;                                                        // posisi atas akhir (px); saat membuka menu naik ke sini
    (string Title, string Artist, bool Playing)? _np;

    public TrayMenu(BarForm bar, Action exit)
    {
        _bar = bar; _exit = exit;

        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.Manual;
        AutoScaleMode = AutoScaleMode.None;
        TopMost = true;
        DoubleBuffered = true;
        BackColor = Ui.Bg;
        Text = "IslandBar";
        Size = new Size(10, 10);
        _t.Tick += (_, _) => Frame();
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

    void Frame()
    {
        float dt = Motion.Dt(ref _tT), k = Motion.K(0.30f, dt);
        _phase += 0.05 * dt;
        for (int i = 0; i < Count; i++) _hv[i] += ((_hot == i ? 1f : 0f) - _hv[i]) * k;
        _startPos += ((_startup ? 1f : 0f) - _startPos) * k;
        _np = _bar.NowPlaying;

        if (_openP < 1f)                                         // membuka: memudar masuk sambil naik sedikit
        {
            _openP = Motion.Reduced ? 1f : Math.Clamp((Motion.Now - _openT0) / 170f, 0f, 1f);
            float e = Motion.EaseOut(_openP);
            Opacity = e;
            Top = _top + (int)Math.Round((1f - e) * 12 * _s);
        }
        Invalidate();
    }

    // Buka / tutup
    public void OpenAt(Point cursor)
    {
        if (Environment.TickCount64 - _hiddenAt < 250) return;    // klik ikon saat menu terbuka = menutup (bukan membuka lagi)

        Ui.ApplyTheme();
        BackColor = Ui.Bg;
        if (Ui.IsWin11 && IsHandleCreated) Ui.Dwm(Handle, 34, Ui.Cref(Ui.Line));
        _s = Math.Max(1f, DeviceDpi / 96f);
        _np = _bar.NowPlaying;
        _startup = TrayApp.IsStartupEnabled();
        _startPos = _startup ? 1f : 0f;
        _hot = -1; _kb = -1;
        Array.Clear(_hv);

        int w = (int)Math.Round(W * _s), h = (int)Math.Round(PanelH * _s), m = (int)Math.Round(8 * _s);
        var wa = Screen.FromPoint(cursor).WorkingArea;
        int x = Math.Clamp(cursor.X - w / 2, wa.Left + m, Math.Max(wa.Left + m, wa.Right - w - m));
        int y = cursor.Y > wa.Bottom ? wa.Bottom - h - m
              : cursor.Y < wa.Top ? wa.Top + m
              : Math.Clamp(cursor.Y - h, wa.Top + m, Math.Max(wa.Top + m, wa.Bottom - h - m));
        _top = y;
        _openP = 0f; _openT0 = Motion.Now;
        Opacity = Motion.Reduced ? 1 : 0;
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

    // Tata letak (DIP, lalu dikali skala)
    const float PanelH = HeadH + Gap / 2 + 2 * RowH + Gap + RowH + Pad;
    RectangleF R(float x, float y, float w, float h) => new(x * _s, y * _s, w * _s, h * _s);
    RectangleF Zone(int id) => R(Pad, HeadH + Gap / 2 + id * RowH + (id == Exit ? Gap : 0), W - 2 * Pad, RowH);

    int Hit(Point p)
    {
        for (int i = 0; i < Count; i++) if (Zone(i).Contains(p)) return i;
        return -1;
    }

    // Gambar
    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        Ui.Quality(g);
        float s = _s, w = Width, h = Height;
        g.Clear(Ui.Bg);

        PaintHead(g, s, w);
        using (var lp = new Pen(Ui.Line, 1f))
        {
            float y1 = (float)Math.Round(HeadH * s) + 0.5f, y2 = (float)Math.Round((HeadH + Gap + 2 * RowH) * s) + 0.5f;
            g.DrawLine(lp, 18 * s, y1, w - 18 * s, y1);
            g.DrawLine(lp, 18 * s, y2, w - 18 * s, y2);
        }
        PaintRow(g, Open, Glyph.Sliders, Tr.T("Pengaturan", "Settings"));
        PaintRow(g, Startup, Glyph.Bolt, Tr.T("Mulai bersama Windows", "Start with Windows"));
        PaintRow(g, Exit, Glyph.Power, Tr.T("Keluar", "Exit"));
        var st = Zone(Startup);
        Ui.Switch(g, st.Right - 10 * s - 42 * s, st.Y + (st.Height - 24 * s) / 2, s, _startPos, _hv[Startup] > 0.3f);

        if (_kb >= 0)                                            // cincin fokus keyboard
        {
            using var fp = Ui.Round(RectangleF.Inflate(Zone(_kb), -1.5f * s, -1.5f * s), 7 * s);
            using var fpen = new Pen(Ui.Accent, Math.Max(1.5f, 2 * s));
            g.DrawPath(fpen, fp);
        }

        if (!Ui.IsWin11)                                         // tepi tipis (Windows 10 tanpa DWM)
        {
            using var bp = new Pen(Ui.Line, Math.Max(1f, s));
            using var path = Ui.Round(new RectangleF(0.5f, 0.5f, w - 1, h - 1), 14 * s);
            g.DrawPath(bp, path);
        }
    }

    // Kepala: logo, nama, dan lagu yang sedang diputar (bila ada)
    void PaintHead(Graphics g, float s, float w)
    {
        Ui.Logo(g, 18 * s, (HeadH - 34) / 2 * s, 34 * s, _phase, _np is { Playing: true });
        float tx = 64 * s, tw = w - tx - 18 * s;
        using var tb = new SolidBrush(Ui.Text);
        if (_np is not { } n)
        {
            g.DrawString("IslandBar", Ui.F(16 * s, true), tb, new RectangleF(tx, 0, tw, HeadH * s), Ui.LeftMid);
            return;
        }
        using var db = new SolidBrush(Ui.Dim);
        g.DrawString("IslandBar", Ui.F(15 * s, true), tb, new RectangleF(tx, 13 * s, tw, 21 * s), Ui.LeftMid);
        string np = (n.Playing ? "" : Tr.T("Dijeda: ", "Paused: ")) + (string.IsNullOrWhiteSpace(n.Artist) ? n.Title : $"{n.Title}, {n.Artist}");
        g.DrawString(np, Ui.F(12.5f * s), db, new RectangleF(tx, 34 * s, tw, 18 * s), Ui.LeftMid);
    }

    void PaintRow(Graphics g, int id, Glyph glyph, string label)
    {
        float s = _s, hv = _hv[id];
        var r = Zone(id);
        if (hv > 0.01f)
        {
            using var hp = Ui.Round(r, 8 * s);
            using var hb = new SolidBrush(Ui.Veil((int)(17 * hv)));
            g.FillPath(hb, hp);
        }
        Ui.Icon(g, glyph, r.X + 22 * s, r.Y + r.Height / 2, s * 0.92f, Ui.Mix(Ui.Dim, Ui.Text, hv));
        using var tb = new SolidBrush(Ui.Text);
        g.DrawString(label, Ui.F(14 * s), tb, new RectangleF(r.X + 46 * s, r.Y, r.Width - 46 * s - (id == Startup ? 60 : 12) * s, r.Height), Ui.LeftMid);
    }

    // Aksi
    void Do(int id)
    {
        if (id == Startup)
        {
            _startup = !_startup;
            TrayApp.SetStartup(_startup);
            return;
        }
        Hide();
        BeginInvoke(new Action(() => { if (id == Open) SettingsForm.ShowSingle(); else _exit(); }));
    }

    // Mouse
    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        _kb = -1;
        int i = Hit(e.Location);
        if (i == _hot) return;
        _hot = i;
        Cursor = i >= 0 ? Cursors.Hand : Cursors.Default;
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
        int i = Hit(e.Location);
        if (i >= 0) Do(i);
    }

    // Keyboard
    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        switch (keyData)
        {
            case Keys.Escape: Hide(); return true;
            case Keys.Down: case Keys.Right: case Keys.Tab: MoveKb(1); return true;
            case Keys.Up: case Keys.Left: case Keys.Shift | Keys.Tab: MoveKb(-1); return true;
            case Keys.Enter: case Keys.Space: if (_kb >= 0) Do(_kb); return true;
        }
        return base.ProcessCmdKey(ref msg, keyData);
    }

    void MoveKb(int dir)
    {
        _kb = _kb < 0 ? (dir > 0 ? 0 : Count - 1) : (_kb + dir + Count) % Count;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) _t.Dispose();
        base.Dispose(disposing);
    }

    [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr hWnd);
}
