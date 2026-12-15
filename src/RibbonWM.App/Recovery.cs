using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.Json;

namespace RibbonWM.App;

internal sealed class SavedWindow
{
    public long Handle { get; set; }
    public int ProcessId { get; set; }
    public long ProcessStarted { get; set; }
    public int ShowCommand { get; set; }
    public int PlacementFlags { get; set; }
    public int Left { get; set; }
    public int Top { get; set; }
    public int Right { get; set; }
    public int Bottom { get; set; }
    public byte[]? Region { get; set; }

    public static SavedWindow Capture(nint hwnd)
    {
        Native.GetWindowThreadProcessId(hwnd, out var pid);
        using var process = Process.GetProcessById((int)pid);
        var placement = new Native.PLACEMENT { Length = Marshal.SizeOf<Native.PLACEMENT>() };
        if (!Native.GetWindowPlacement(hwnd, ref placement)) throw new InvalidOperationException("Cannot save window placement.");
        byte[]? region = null;
        var rgn = Native.CreateRectRgn(0, 0, 0, 0);
        try
        {
            if (Native.GetWindowRgn(hwnd, rgn) != 0)
            {
                var length = Native.GetRegionData(rgn, 0, null);
                if (length > 0) { region = new byte[length]; Native.GetRegionData(rgn, length, region); }
            }
        }
        finally { Native.DeleteObject(rgn); }
        return new SavedWindow
        {
            Handle = hwnd, ProcessId = (int)pid, ProcessStarted = process.StartTime.ToUniversalTime().Ticks,
            ShowCommand = placement.ShowCmd, PlacementFlags = placement.Flags,
            Left = placement.NormalPosition.Left, Top = placement.NormalPosition.Top,
            Right = placement.NormalPosition.Right, Bottom = placement.NormalPosition.Bottom, Region = region
        };
    }

    public bool Matches()
    {
        if (!Native.IsWindow((nint)Handle)) return false;
        Native.GetWindowThreadProcessId((nint)Handle, out var pid);
        if (pid != ProcessId) return false;
        try
        {
            using var process = Process.GetProcessById(ProcessId);
            return process.StartTime.ToUniversalTime().Ticks == ProcessStarted;
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception)
        { return false; }
    }

    public void Restore()
    {
        if (!Matches()) return;
        var hwnd = (nint)Handle;
        var region = Region == null ? 0 : Native.ExtCreateRegion(0, (uint)Region.Length, Region);
        if (Native.SetWindowRgn(hwnd, region, true) == 0 && region != 0) Native.DeleteObject(region);
        var placement = new Native.PLACEMENT
        {
            Length = Marshal.SizeOf<Native.PLACEMENT>(), ShowCmd = ShowCommand, Flags = PlacementFlags,
            NormalPosition = new Native.RECT { Left = Left, Top = Top, Right = Right, Bottom = Bottom }
        };
        Native.SetWindowPlacement(hwnd, ref placement);
    }
}

internal static class Recovery
{
    internal static readonly JsonSerializerOptions Json = new() { WriteIndented = true };
    internal static void Save(string path, IEnumerable<SavedWindow> windows)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path + ".tmp", JsonSerializer.Serialize(windows, Json));
        File.Move(path + ".tmp", path, true);
    }

    internal static void Restore(string path)
    {
        if (!File.Exists(path)) return;
        var saved = JsonSerializer.Deserialize<List<SavedWindow>>(File.ReadAllText(path));
        foreach (var window in saved ?? []) window.Restore();
        File.Delete(path);
    }

    internal static void Watch(int pid, long started, string path)
    {
        try
        {
            using var parent = Process.GetProcessById(pid);
            if (parent.StartTime.ToUniversalTime().Ticks == started) parent.WaitForExit();
        }
        catch (ArgumentException) { }
        // The parent has exited; recover any windows it did not restore itself.
        try { Restore(path); }
        catch (Exception ex) { Program.Log("Recovery: " + ex.Message); }
    }
}
