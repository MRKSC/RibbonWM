using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using RibbonWM.Core;

namespace RibbonWM.App;

internal static class Native
{
    internal const uint NoSize = 0x1, NoActivate = 0x10, NoZOrder = 0x4, NoOwnerZOrder = 0x200;
    internal delegate bool EnumProc(nint hwnd, nint parameter);
    internal delegate void EventProc(nint hook, uint type, nint hwnd, int objectId, int childId, uint thread, uint time);
    internal delegate nint MouseProc(int code, nint message, nint data);
    [StructLayout(LayoutKind.Sequential)] internal struct MOUSEHOOK
    {
        public POINT Point;
        public uint MouseData, Flags, Time;
        public nuint ExtraInfo;
    }
    [StructLayout(LayoutKind.Sequential)] internal struct POINT { public int X, Y; }
    [StructLayout(LayoutKind.Sequential)] internal struct RECT
    {
        public int Left, Top, Right, Bottom;
        public readonly Rect ToRect() => new(Left, Top, Right - Left, Bottom - Top);
    }
    [StructLayout(LayoutKind.Sequential)] internal struct PLACEMENT
    {
        public int Length, Flags, ShowCmd;
        public POINT MinPosition, MaxPosition;
        public RECT NormalPosition;
    }
    [StructLayout(LayoutKind.Sequential)] internal struct MONITORINFO
    {
        public int Size;
        public RECT Monitor, Work;
        public uint Flags;
    }

    [DllImport("user32.dll")] internal static extern bool EnumWindows(EnumProc callback, nint parameter);
    [DllImport("user32.dll")] internal static extern bool IsWindow(nint hwnd);
    [DllImport("user32.dll")] internal static extern bool IsWindowVisible(nint hwnd);
    [DllImport("user32.dll")] internal static extern bool IsIconic(nint hwnd);
    [DllImport("user32.dll")] internal static extern bool IsZoomed(nint hwnd);
    [DllImport("user32.dll")] internal static extern bool GetWindowRect(nint hwnd, out RECT rect);
    [DllImport("user32.dll")] internal static extern bool SetWindowPos(nint hwnd, nint after, int x, int y, int width, int height, uint flags);
    [DllImport("user32.dll")] internal static extern nint BeginDeferWindowPos(int count);
    [DllImport("user32.dll")] internal static extern nint DeferWindowPos(nint batch, nint hwnd, nint after, int x, int y, int width, int height, uint flags);
    [DllImport("user32.dll")] internal static extern bool EndDeferWindowPos(nint batch);
    [DllImport("user32.dll")] internal static extern uint GetWindowThreadProcessId(nint hwnd, out uint pid);
    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")] internal static extern nint GetWindowLongPtr(nint hwnd, int index);
    [DllImport("user32.dll")] internal static extern nint GetWindow(nint hwnd, uint command);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] internal static extern int GetWindowText(nint hwnd, StringBuilder text, int count);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] internal static extern int GetClassName(nint hwnd, StringBuilder text, int count);
    [DllImport("user32.dll")] internal static extern nint GetForegroundWindow();
    [DllImport("user32.dll")] internal static extern bool SetForegroundWindow(nint hwnd);
    [DllImport("user32.dll")] internal static extern bool ShowWindow(nint hwnd, int command);
    [DllImport("user32.dll")] internal static extern bool GetWindowPlacement(nint hwnd, ref PLACEMENT placement);
    [DllImport("user32.dll")] internal static extern bool SetWindowPlacement(nint hwnd, ref PLACEMENT placement);
    [DllImport("user32.dll")] internal static extern bool RegisterHotKey(nint hwnd, int id, uint modifiers, uint key);
    [DllImport("user32.dll")] internal static extern bool UnregisterHotKey(nint hwnd, int id);
    [DllImport("user32.dll")] internal static extern nint SetWinEventHook(uint min, uint max, nint module, EventProc proc, uint pid, uint thread, uint flags);
    [DllImport("user32.dll")] internal static extern bool UnhookWinEvent(nint hook);
    [DllImport("user32.dll", SetLastError = true)] internal static extern nint SetWindowsHookExW(int type, MouseProc callback, nint module, uint thread);
    [DllImport("user32.dll")] internal static extern bool UnhookWindowsHookEx(nint hook);
    [DllImport("user32.dll")] internal static extern nint CallNextHookEx(nint hook, int code, nint message, nint data);
    [DllImport("user32.dll")] internal static extern short GetAsyncKeyState(int key);
    [DllImport("user32.dll")] internal static extern nint WindowFromPoint(POINT point);
    [DllImport("user32.dll")] internal static extern nint GetAncestor(nint hwnd, uint flags);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] internal static extern nint GetModuleHandleW(string? name);
    [DllImport("user32.dll")] internal static extern nint MonitorFromWindow(nint hwnd, uint flags);
    [DllImport("user32.dll")] internal static extern nint MonitorFromPoint(POINT point, uint flags);
    [DllImport("user32.dll")] internal static extern bool GetMonitorInfo(nint monitor, ref MONITORINFO info);
    [DllImport("gdi32.dll")] internal static extern nint CreateRectRgn(int left, int top, int right, int bottom);
    [DllImport("gdi32.dll")] internal static extern bool DeleteObject(nint handle);
    [DllImport("gdi32.dll")] internal static extern int CombineRgn(nint destination, nint first, nint second, int mode);
    [DllImport("user32.dll")] internal static extern int GetWindowRgn(nint hwnd, nint region);
    [DllImport("user32.dll")] internal static extern int SetWindowRgn(nint hwnd, nint region, bool redraw);
    [DllImport("gdi32.dll")] internal static extern uint GetRegionData(nint region, uint count, byte[]? data);
    [DllImport("gdi32.dll")] internal static extern nint ExtCreateRegion(nint transform, uint count, byte[] data);
    [DllImport("dwmapi.dll")] internal static extern int DwmGetWindowAttribute(nint hwnd, uint attribute, out int value, int size);
    [DllImport("user32.dll")] private static extern nint GetDC(nint hwnd);
    [DllImport("user32.dll")] private static extern int ReleaseDC(nint hwnd, nint dc);
    [DllImport("gdi32.dll")] private static extern int GetDeviceCaps(nint dc, int index);
    internal static double RefreshRate()
    {
        var dc = GetDC(0);
        try { var hz = GetDeviceCaps(dc, 116); return hz is >= 30 and <= 360 ? hz : 60; }
        finally { ReleaseDC(0, dc); }
    }

    internal static string Title(nint hwnd)
    {
        var buffer = new StringBuilder(512);
        GetWindowText(hwnd, buffer, buffer.Capacity);
        return buffer.ToString();
    }

    internal static string Class(nint hwnd)
    {
        var buffer = new StringBuilder(256);
        GetClassName(hwnd, buffer, buffer.Capacity);
        return buffer.ToString();
    }

    internal static Rect Bounds(nint hwnd) => GetWindowRect(hwnd, out var r) ? r.ToRect() : default;
    internal static nint PrimaryMonitor => MonitorFromPoint(new POINT(), 1);
    internal static Rect WorkArea(nint monitor)
    {
        var info = new MONITORINFO { Size = Marshal.SizeOf<MONITORINFO>() };
        if (!GetMonitorInfo(monitor, ref info)) throw new InvalidOperationException("The selected display is unavailable.");
        return info.Work.ToRect();
    }

    internal static IEnumerable<nint> Windows()
    {
        var windows = new List<nint>();
        EnumWindows((hwnd, _) => { windows.Add(hwnd); return true; }, 0);
        return windows;
    }

    internal static bool Candidate(nint hwnd, nint monitor, bool demo, ISet<string> excluded)
    {
        if (!IsWindowVisible(hwnd) || IsIconic(hwnd) || GetWindow(hwnd, 4) != 0) return false;
        GetWindowThreadProcessId(hwnd, out var pid);
        if (pid == Environment.ProcessId || pid == 0) return false;
        var extended = (long)GetWindowLongPtr(hwnd, -20);
        if ((extended & (0x80 | 0x08000000)) != 0) return false; // Tool windows, no-activate overlays.
        var style = (long)GetWindowLongPtr(hwnd, -16);
        if ((style & 0x40000000) != 0) return false; // Child windows.
        if (DwmGetWindowAttribute(hwnd, 14, out var cloaked, sizeof(int)) == 0 && cloaked != 0) return false;
        var title = Title(hwnd);
        if (string.IsNullOrWhiteSpace(title)) return false;
        if (demo && !title.StartsWith("Ribbon sample · ", StringComparison.Ordinal)) return false;
        if (!demo && title.StartsWith("Ribbon sample · ", StringComparison.Ordinal)) return false;
        var className = Class(hwnd);
        if (className is "Progman" or "WorkerW" or "Shell_TrayWnd" or "Shell_SecondaryTrayWnd" or "#32770") return false;
        if (MonitorFromWindow(hwnd, 2) != monitor) return false;
        try
        {
            using var process = Process.GetProcessById((int)pid);
            if (excluded.Contains(process.ProcessName)) return false;
            // Avoid managing elevated/protected processes that cannot be identified safely.
            _ = process.StartTime;
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException or ArgumentException)
        { return false; }
        var rect = Bounds(hwnd);
        var work = WorkArea(monitor);
        if ((style & 0x00C00000) == 0 && rect.Width >= work.Width && rect.Height >= work.Height) return false;
        return rect.Width >= 120 && rect.Height >= 80;
    }
}
