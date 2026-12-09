using Gestrel.Platform.Windows.Native;

namespace Gestrel.Platform.Windows.Overlay;

/// <summary>A click-through, top-most layered window backed by a 32-bit premultiplied DIB.</summary>
internal sealed unsafe class LayeredSurface : NativeWindow
{
    private nint _dc;
    private nint _bitmap;
    private nint _oldBitmap;

    public LayeredSurface()
        : base("GestrelOverlay",
            Win32.WS_EX_LAYERED | Win32.WS_EX_TRANSPARENT | Win32.WS_EX_TOPMOST | Win32.WS_EX_TOOLWINDOW | Win32.WS_EX_NOACTIVATE,
            Win32.WS_POPUP, 0, 0, 1, 1)
    {
    }

    public int X { get; private set; }

    public int Y { get; private set; }

    public int Width { get; private set; }

    public int Height { get; private set; }

    public uint* Pixels { get; private set; }

    public nint DeviceContext => _dc;

    public bool HasBuffer => Pixels != null;

    public bool Visible { get; private set; }

    /// <summary>Allocates (or reuses) a cleared buffer of the given physical-pixel bounds.</summary>
    public void Allocate(int x, int y, int width, int height)
    {
        if (HasBuffer && width == Width && height == Height)
        {
            X = x;
            Y = y;
            Clear();
            return;
        }

        Release();
        X = x;
        Y = y;
        Width = Math.Max(1, width);
        Height = Math.Max(1, height);
        var screen = User32.GetDC(0);
        _dc = Gdi32.CreateCompatibleDC(screen);
        User32.ReleaseDC(0, screen);
        var bih = new BITMAPINFOHEADER
        {
            biSize = (uint)sizeof(BITMAPINFOHEADER),
            biWidth = Width,
            biHeight = -Height, // top-down
            biPlanes = 1,
            biBitCount = 32,
            biCompression = Win32.BI_RGB,
        };
        void* bits;
        _bitmap = Gdi32.CreateDIBSection(_dc, &bih, Win32.DIB_RGB_COLORS, &bits, 0, 0);
        if (_bitmap == 0)
        {
            Release();
            return;
        }

        _oldBitmap = Gdi32.SelectObject(_dc, _bitmap);
        Pixels = (uint*)bits; // CreateDIBSection zero-fills: fully transparent
    }

    public void Clear()
    {
        if (HasBuffer) new Span<uint>(Pixels, Width * Height).Clear();
    }

    /// <summary>Pushes the buffer to the screen. The whole surface is uploaded; callers throttle.</summary>
    public void Present()
    {
        if (!HasBuffer) return;
        Gdi32.GdiFlush();
        var dst = new POINT { X = X, Y = Y };
        var size = new SIZE { cx = Width, cy = Height };
        var src = new POINT();
        var blend = new BLENDFUNCTION { BlendOp = Win32.AC_SRC_OVER, SourceConstantAlpha = 255, AlphaFormat = Win32.AC_SRC_ALPHA };
        User32.UpdateLayeredWindow(Handle, 0, &dst, &size, _dc, &src, 0, &blend, Win32.ULW_ALPHA);
        if (!Visible)
        {
            User32.SetWindowPos(Handle, Win32.HWND_TOPMOST, 0, 0, 0, 0,
                Win32.SWP_NOMOVE | Win32.SWP_NOSIZE | Win32.SWP_NOACTIVATE | Win32.SWP_SHOWWINDOW);
            Visible = true;
        }
    }

    /// <summary>Moves an already-presented layered window without re-uploading its bitmap.</summary>
    public void MoveTo(int x, int y)
    {
        if (!Visible || (X == x && Y == y)) return;
        X = x;
        Y = y;
        User32.SetWindowPos(Handle, 0, x, y, 0, 0, Win32.SWP_NOSIZE | Win32.SWP_NOZORDER | Win32.SWP_NOACTIVATE);
    }

    public void Hide()
    {
        if (Visible)
        {
            User32.SetWindowPos(Handle, 0, 0, 0, 0, 0,
                Win32.SWP_NOMOVE | Win32.SWP_NOSIZE | Win32.SWP_NOZORDER | Win32.SWP_NOACTIVATE | Win32.SWP_HIDEWINDOW);
        }

        Visible = false;
    }

    /// <summary>Frees the bitmap so the idle daemon does not hold screen-sized buffers (NFR-05).</summary>
    public void Release()
    {
        if (_dc != 0)
        {
            if (_oldBitmap != 0) Gdi32.SelectObject(_dc, _oldBitmap);
            Gdi32.DeleteDC(_dc);
        }

        if (_bitmap != 0) Gdi32.DeleteObject(_bitmap);
        _dc = 0;
        _bitmap = 0;
        _oldBitmap = 0;
        Pixels = null;
        Width = 0;
        Height = 0;
    }

    public override void Dispose()
    {
        Release();
        base.Dispose();
    }
}
