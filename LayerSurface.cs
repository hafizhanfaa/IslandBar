using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using static IslandBar.Native;

namespace IslandBar;

/// <summary>Kanvas ARGB berpremultiply untuk jendela berlapis (UpdateLayeredWindow); DIB dipakai ulang selama muat.</summary>
internal sealed class LayerSurface : IDisposable
{
    IntPtr _dc, _dib, _old, _bits;
    int _capW, _capH;
    Bitmap? _bmp;

    public int W { get; private set; }
    public int H { get; private set; }
    public Graphics? G { get; private set; }
    public Bitmap? Bitmap => _bmp;

    public void Resize(int w, int h)
    {
        w = Math.Max(1, w); h = Math.Max(1, h);
        if (G != null && w == W && h == H) return;
        G?.Dispose(); _bmp?.Dispose(); G = null; _bmp = null;
        if (_dib == IntPtr.Zero || w > _capW || h > _capH)
        {
            FreeDib();
            _capW = w + 64; _capH = h;
            var bi = new BITMAPINFOHEADER
            {
                biSize = (uint)Marshal.SizeOf<BITMAPINFOHEADER>(),
                biWidth = _capW,
                biHeight = -_capH,
                biPlanes = 1,
                biBitCount = 32
            };
            _dc = CreateCompatibleDC(IntPtr.Zero);
            _dib = CreateDIBSection(_dc, ref bi, 0, out _bits, IntPtr.Zero, 0);
            _old = SelectObject(_dc, _dib);
        }
        _bmp = new Bitmap(w, h, _capW * 4, PixelFormat.Format32bppPArgb, _bits);
        G = Graphics.FromImage(_bmp);
        Ui.Quality(G);
        W = w; H = h;
        Clear();
    }

    /// <summary>Hampir transparan (alfa 1) agar seluruh jendela tetap menerima mouse.</summary>
    public void Clear()
    {
        if (G == null) return;
        G.CompositingMode = CompositingMode.SourceCopy;
        G.Clear(Color.FromArgb(1, 0, 0, 0));
        G.CompositingMode = CompositingMode.SourceOver;
    }

    public void Push(IntPtr hwnd, int x, int y, byte alpha = 255)
    {
        if (G == null || hwnd == IntPtr.Zero) return;
        var dst = new POINT { X = x, Y = y };
        var size = new SIZE { cx = W, cy = H };
        var src = new POINT();
        var bf = new BLENDFUNCTION { BlendOp = 0, BlendFlags = 0, SourceConstantAlpha = alpha, AlphaFormat = 1 };
        UpdateLayeredWindow(hwnd, IntPtr.Zero, ref dst, ref size, _dc, ref src, 0, ref bf, 2 /* ULW_ALPHA */);
    }

    void FreeDib()
    {
        if (_dc != IntPtr.Zero)
        {
            SelectObject(_dc, _old);
            if (_dib != IntPtr.Zero) DeleteObject(_dib);
            DeleteDC(_dc);
        }
        _dc = _dib = _old = _bits = IntPtr.Zero;
        _capW = _capH = 0;
    }

    public void Dispose()
    {
        G?.Dispose(); G = null;
        _bmp?.Dispose(); _bmp = null;
        FreeDib();
    }
}
