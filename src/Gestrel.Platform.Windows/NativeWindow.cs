using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Gestrel.Platform.Windows.Native;

namespace Gestrel.Platform.Windows;

/// <summary>Base for the few raw Win32 windows Gestrel creates (tray host, overlays).</summary>
public abstract unsafe class NativeWindow : IDisposable
{
    private static readonly ConcurrentDictionary<nint, NativeWindow> Windows = new();
    private static readonly ConcurrentDictionary<string, bool> Registered = new();

    protected NativeWindow(string className, uint exStyle, uint style, int x, int y, int w, int h)
    {
        EnsureClass(className);
        Handle = User32.CreateWindowExW(exStyle, className, "Gestrel", style, x, y, w, h, 0, 0, Kernel32.GetModuleHandleW(null), 0);
        if (Handle == 0) throw new InvalidOperationException($"CreateWindowEx failed: {Marshal.GetLastPInvokeError()}");
        Windows[Handle] = this;
    }

    public nint Handle { get; private set; }

    public virtual void Dispose()
    {
        if (Handle == 0) return;
        Windows.TryRemove(Handle, out _);
        User32.DestroyWindow(Handle);
        Handle = 0;
        GC.SuppressFinalize(this);
    }

    protected virtual nint WndProc(uint msg, nint wParam, nint lParam) => User32.DefWindowProcW(Handle, msg, wParam, lParam);

    private static void EnsureClass(string name)
    {
        if (!Registered.TryAdd(name, true)) return;
        fixed (char* pName = name)
        {
            var wc = new WNDCLASSEXW
            {
                cbSize = (uint)sizeof(WNDCLASSEXW),
                lpfnWndProc = &StaticWndProc,
                hInstance = Kernel32.GetModuleHandleW(null),
                lpszClassName = pName,
            };
            User32.RegisterClassExW(&wc);
        }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    private static nint StaticWndProc(nint hwnd, uint msg, nint wParam, nint lParam)
    {
        try
        {
            if (Windows.TryGetValue(hwnd, out var w)) return w.WndProc(msg, wParam, lParam);
        }
        catch (Exception ex)
        {
            Core.Diagnostics.Log.Error("window procedure failed", ex);
        }

        return User32.DefWindowProcW(hwnd, msg, wParam, lParam);
    }
}
