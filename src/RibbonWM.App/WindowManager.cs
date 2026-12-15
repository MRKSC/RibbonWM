using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows.Interop;
using System.Windows.Threading;
using RibbonWM.Core;

namespace RibbonWM.App;

internal sealed class ManagedWindow(SavedWindow saved)
{
    public SavedWindow Saved { get; } = saved;
    public (int, int, int, int)? Clip { get; set; }
    public bool RegionChanged { get; set; }
    public PixelPlacement? Applied { get; set; }
}

internal readonly record struct PixelPlacement(int X, int Y, int Width, int Height);

internal sealed class WindowManager : IDisposable
{
    private readonly Dictionary<long, ManagedWindow> managed = [];
    private readonly HashSet<nint> released = [];
    private readonly Strip strip = new();
    private readonly Motion motion = new();
    private readonly Dictionary<long, Rect> displayed = [];
    private readonly List<WindowMove> moves = new(32);
    private readonly record struct WindowMove(nint Hwnd, ManagedWindow Window, PixelPlacement Placement, uint Flags);
    private readonly Stopwatch clock = Stopwatch.StartNew();
    private readonly Dispatcher dispatcher;
    private readonly DispatcherTimer poll;
    private readonly FrameClock frameClock;
    private readonly Native.EventProc callback;
    private readonly Native.MouseProc mouseCallback;
    private nint mouseHook;
    private readonly List<nint> hooks = [];
    private readonly List<int> hotkeys = [];
    private readonly string recoveryPath;
    private readonly Settings settings;
    private readonly bool registerShortcuts;
    private HwndSource? source;
    private nint monitor;
    private Rect workArea;
    private Rect viewport;
    private bool animation;
    private double lastFrame;
    private bool discoveryPending;
    private bool scanQueued;
    private bool disposed;
    private double refreshHz = 60;
    private HashSet<int>? sampleProcesses;
    private int frameMoves, frameQueries, frameRegions;
    internal PerformanceCapture? Capture { get; set; }
    internal void RestrictSamples(IEnumerable<int> processes) => sampleProcesses = processes.ToHashSet();

    public event Action? Changed;
    public event Action? ShowRequested;
    public bool Running { get; private set; }
    public bool Demo { get; private set; }
    public LayoutMode Layout => settings.Layout;
    public string Notice { get; private set; } = "Ready when you are. Start with sample windows.";
    public int Count => managed.Count;
    public long? Focused => strip.Focused;
    public IReadOnlyList<Tile> Tiles => strip.Tiles;
    public Rect Viewport => viewport;
    public int AnimationFrames { get; private set; }
    public int ResizeRequests { get; private set; }
    public double LargestFrameGapMs { get; private set; }
    public IReadOnlyDictionary<long, Rect> CurrentPositions => displayed;
    public string ClockSource => frameClock.Source;
    public bool Animating => animation;
    private bool Frozen => settings.FreezeSlideOnly && settings.Layout == LayoutMode.SlideOnly;

    public WindowManager(Settings settings, string recoveryPath, bool registerShortcuts = true)
    {
        this.settings = settings;
        this.registerShortcuts = registerShortcuts;
        this.recoveryPath = recoveryPath;
        dispatcher = Dispatcher.CurrentDispatcher;
        callback = OnEvent;
        mouseCallback = OnMouse;
        poll = new DispatcherTimer(TimeSpan.FromMilliseconds(650), DispatcherPriority.Background, (_, _) => ScanSafely(), dispatcher);
        poll.Stop();
        frameClock = new FrameClock(dispatcher, () => Frame());
    }

    public void Attach(HwndSource hwndSource)
    {
        source = hwndSource;
        source.AddHook(Message);
        var commands = new (int Id, uint Key, bool Shift)[]
        {
            (1, 0x25, false), (2, 0x27, false), (3, 0x57, false), (4, 0x50, false),
            (5, 0x25, true), (6, 0x27, true), (7, 0x46, false), (8, 0x52, false), (9, 0x1B, false)
        };
        foreach (var (id, key, shift) in registerShortcuts ? commands : [])
        {
            if (Native.RegisterHotKey(source.Handle, id, (id is 1 or 2 ? 0u : 0x4000u) | 3u | (shift ? 4u : 0u), key)) hotkeys.Add(id);
        }
        if (registerShortcuts && hotkeys.Count != commands.Length)
            Notice = "Some Ctrl+Alt shortcuts are already in use. Close the other window manager and restart RibbonWM.";
        hooks.Add(Native.SetWinEventHook(3, 3, 0, callback, 0, 0, 2)); // Foreground, skip this process.
        hooks.Add(Native.SetWinEventHook(0x8000, 0x8003, 0, callback, 0, 0, 2)); // Create/destroy/show/hide.
        hooks.Add(Native.SetWinEventHook(0x000B, 0x000B, 0, callback, 0, 0, 2)); // Move/size end.
        if (hooks.Any(h => h == 0)) Notice = "Some window events could not be registered. Periodic discovery remains active.";
        Changed?.Invoke();
    }

    private nint Message(nint hwnd, int message, nint wParam, nint lParam, ref bool handled)
    {
        if (message == 0x0312)
        {
            handled = true;
            try
            {
                switch ((int)wParam)
                {
                    case 1: Navigate(-1); break;
                    case 2: Navigate(1); break;
                    case 3: CycleWidth(); break;
                    case 4: if (Running) Pause(); else Start(Demo); break;
                    case 5: Reorder(-1); break;
                    case 6: Reorder(1); break;
                    case 7: FloatFocused(); break;
                    case 8: ShowRequested?.Invoke(); break;
                    case 9: Pause(); ShowRequested?.Invoke(); break;
                }
            }
            catch (Exception ex) { Fail(ex); }
        }
        else if (message == 0x007E && Running)
        {
            Pause();
            Notice = "Display configuration changed. Windows restored; start again when ready.";
            Changed?.Invoke();
        }
        return 0;
    }

    public void Start(bool demo)
    {
        if (Running) Pause();
        if (registerShortcuts && (!hotkeys.Contains(9) || !hotkeys.Contains(1) || !hotkeys.Contains(2)))
            throw new InvalidOperationException("Navigation or restore shortcuts are unavailable. Close conflicting apps and restart RibbonWM.");
        monitor = Native.PrimaryMonitor;
        workArea = Native.WorkArea(monitor);
        refreshHz = Native.RefreshRate();
        UpdateViewport();
        Demo = demo;
        released.Clear();
        Recovery.Save(recoveryPath, []);
        using var parent = Process.GetCurrentProcess();
        Program.Spawn("--watchdog", Environment.ProcessId.ToString(), parent.StartTime.ToUniversalTime().Ticks.ToString(), recoveryPath);
        Running = true;
        UpdateMouseHook();
        Notice = demo ? "Sample mode · only the five sample windows are managed." : "Scrolling on the primary display · Ctrl+Alt+Esc restores everything.";
        poll.Start();
        Scan();
        Changed?.Invoke();
    }

    public void Pause()
    {
        Running = false;
        UpdateMouseHook();
        poll.Stop();
        StopAnimation();
        foreach (var window in managed.Values) window.Saved.Restore();
        managed.Clear();
        foreach (var tile in strip.Tiles.ToArray()) strip.Remove(tile.Id);
        motion.Clear();
        displayed.Clear();
        Recovery.Save(recoveryPath, []);
        Notice = "Paused · your original window positions have been restored.";
        Changed?.Invoke();
    }

    public void PreferencesChanged()
    {
        UpdateViewport();
        UpdateMouseHook();
        if (Running) Relayout();
        Changed?.Invoke();
    }

    private void UpdateViewport()
    {
        strip.Gap = settings.Gap;
        strip.DefaultFraction = settings.DefaultWidth;
        strip.Mode = settings.Layout;
        motion.DurationMs = settings.AnimationMs;
        viewport = new(workArea.X + 16, workArea.Y + 16, Math.Max(1, workArea.Width - 32), Math.Max(1, workArea.Height - 32));
    }

    private void OnEvent(nint hook, uint type, nint hwnd, int objectId, int childId, uint thread, uint time)
    {
        if (!Running || hwnd == 0 || objectId != 0 || childId != 0) return;
        if (type == 0x000B && managed.TryGetValue(hwnd, out var moved)) moved.Applied = null;
        if (type == 3)
        {
            dispatcher.BeginInvoke(() =>
            {
                if (!Running || strip.Focused == (long)hwnd || !managed.ContainsKey(hwnd)) return;
                if (Frozen) FocusInPlace(hwnd);
                else { strip.Focus(hwnd); Relayout(); }
            });
        }
        else if (!scanQueued)
        {
            scanQueued = true;
            dispatcher.BeginInvoke(DispatcherPriority.Background, () => { scanQueued = false; ScanSafely(); });
        }
    }

    public void FreezeChanged()
    {
        UpdateMouseHook();
        if (Running && Frozen && strip.Focused is long id) FocusInPlace(id);
        else if (Running && settings.Layout == LayoutMode.SlideOnly) Relayout();
        Changed?.Invoke();
    }

    private void UpdateMouseHook()
    {
        if (Running && Frozen)
        {
            if (mouseHook == 0)
            {
                mouseHook = Native.SetWindowsHookExW(14, mouseCallback, Native.GetModuleHandleW(null), 0);
                if (mouseHook == 0) throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error(), "Could not enable Freeze click controls.");
            }
        }
        else if (mouseHook != 0) { Native.UnhookWindowsHookEx(mouseHook); mouseHook = 0; }
    }

    private nint OnMouse(int code, nint message, nint data)
    {
        if (code >= 0 && message == 0x0201 && Running && Frozen)
        {
            var info = Marshal.PtrToStructure<Native.MOUSEHOOK>(data);
            var hwnd = Native.GetAncestor(Native.WindowFromPoint(info.Point), 2);
            var modified = (Native.GetAsyncKeyState(0x11) & 0x8000) != 0 && (Native.GetAsyncKeyState(0x12) & 0x8000) != 0;
            if (managed.ContainsKey(hwnd) && !dispatcher.HasShutdownStarted && !disposed)
                dispatcher.BeginInvoke(DispatcherPriority.Input, () => PointerClicked(hwnd, modified));
        }
        return Native.CallNextHookEx(mouseHook, code, message, data);
    }

    internal void PointerClicked(long id, bool controlAlt)
    {
        if (!Running || !managed.ContainsKey(id)) return;
        if (!Frozen || controlAlt) { strip.Focus(id); Relayout(); }
        else FocusInPlace(id);
    }

    private void FocusInPlace(long id)
    {
        if (!strip.Focus(id)) return;
        if (animation)
        {
            if (displayed.TryGetValue(id, out var rect)) strip.PreservePosition(viewport, id, rect);
            StopAnimation();
            motion.Clear();
        }
        Changed?.Invoke();
    }

    private void ScanSafely()
    {
        if (!Running) return;
        if (animation) { discoveryPending = true; return; }
        try { Scan(); }
        catch (Exception ex) { Fail(ex); }
    }

    private void Scan()
    {
        if (Native.WorkArea(monitor) != workArea)
        {
            Pause();
            Notice = "The display work area changed. Start again to use the new layout.";
            Changed?.Invoke();
            return;
        }
        bool changed = false;
        foreach (var (id, window) in managed.ToArray())
        {
            var hwnd = (nint)id;
            if (!window.Saved.Matches() || !Native.IsWindowVisible(hwnd) || Native.IsIconic(hwnd))
            {
                if (window.Saved.Matches())
                {
                    var wasMinimized = Native.IsIconic(hwnd);
                    var wasHidden = !Native.IsWindowVisible(hwnd);
                    if (wasMinimized) window.Saved.ShowCommand = 2;
                    window.Saved.Restore();
                    if (wasHidden) Native.ShowWindow(hwnd, 0);
                }
                managed.Remove(id);
                strip.Remove(id);
                changed = true;
            }
        }
        var excluded = settings.ExcludedProcesses.ToHashSet(StringComparer.OrdinalIgnoreCase);
        var candidates = Native.Windows().Where(h => !managed.ContainsKey(h) && !released.Contains(h)
            && (!Demo || sampleProcesses == null || IsAllowedSample(h))
            && Native.Candidate(h, monitor, Demo, excluded)).ToList();
        // Existing windows enter in left-to-right order; subsequent windows enter beside focus.
        if (managed.Count == 0) candidates = candidates.OrderBy(h => Native.Bounds(h).X).ToList();
        var previousFocus = strip.Focused;
        foreach (var hwnd in candidates)
        {
            try
            {
                var saved = SavedWindow.Capture(hwnd);
                managed.Add(hwnd, new(saved));
                // Commit recovery BEFORE changing any window's native state.
                Recovery.Save(recoveryPath, managed.Values.Select(w => w.Saved));
                strip.Insert(hwnd);
                if (Native.IsZoomed(hwnd)) Native.ShowWindow(hwnd, 9);
                changed = true;
            }
            catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException or ArgumentException)
            { Program.Log("Window admission skipped: " + ex.Message); }
        }
        if (!changed) return;
        Recovery.Save(recoveryPath, managed.Values.Select(w => w.Saved));
        var foreground = (long)Native.GetForegroundWindow();
        if (managed.ContainsKey(foreground)) strip.Focus(foreground);
        else if (previousFocus is long previous && candidates.Count == 0) strip.Focus(previous);
        Relayout();
    }

    private bool IsAllowedSample(nint hwnd)
    {
        Native.GetWindowThreadProcessId(hwnd, out var pid);
        return sampleProcesses!.Contains((int)pid);
    }

    public void Navigate(int direction)
    {
        if (!Running || !strip.Step(direction)) return;
        Relayout();
        ActivateFocused();
    }

    public void Focus(long id)
    {
        if (!Running || !strip.Focus(id)) return;
        Relayout();
        ActivateFocused();
    }

    private void ActivateFocused()
    {
        if (strip.Focused is long id && !Native.SetForegroundWindow((nint)id))
            Program.Log("Windows declined a focus request.");
    }

    public void CycleWidth() { if (Running) { strip.CycleWidth(); Relayout(); } }
    public void Reorder(int direction) { if (Running) { strip.Reorder(direction); Relayout(); } }
    public void FloatFocused()
    {
        if (!Running || strip.Focused is not long id || !managed.Remove(id, out var window)) return;
        window.Saved.Restore();
        released.Add((nint)id);
        strip.Remove(id);
        Recovery.Save(recoveryPath, managed.Values.Select(w => w.Saved));
        Relayout();
    }

    private void Relayout()
    {
        Capture?.BeginAnimation();
        var target = strip.Layout(viewport);
        var initial = new Dictionary<long, Rect>();
        foreach (var (id, window) in managed)
            if (!displayed.ContainsKey(id) || window.Applied == null) initial[id] = Native.Bounds((nint)id);
        motion.Retarget(target, clock.Elapsed.TotalMilliseconds, initial, displayed,
            horizontalOnly: settings.Layout == LayoutMode.SlideOnly);
        if (!animation)
        {
            animation = true;
            lastFrame = 0;
            frameClock.Start(refreshHz);
        }
        Frame(true);
        Changed?.Invoke();
    }

    private void Frame(bool force = false)
    {
        if (!animation) return;
        var now = clock.Elapsed.TotalMilliseconds;
        if (!force && now - lastFrame < 2) return;
        if (lastFrame != 0) LargestFrameGapMs = Math.Max(LargestFrameGapMs, now - lastFrame);
        lastFrame = now;
        try
        {
            var frameStart = Stopwatch.GetTimestamp();
            var allocated = GC.GetAllocatedBytesForCurrentThread();
            frameMoves = frameQueries = frameRegions = 0;
            motion.SampleInto(displayed, now);
            Apply(displayed, allowResize: settings.Layout != LayoutMode.SlideOnly || force);
            Capture?.Record(now, Stopwatch.GetElapsedTime(frameStart).TotalMilliseconds,
                GC.GetAllocatedBytesForCurrentThread() - allocated, force, frameMoves, frameQueries, frameRegions,
                frameClock.QueueDelayMs, frameClock.WakeDelayMs);
            AnimationFrames++;
            if (!motion.Active(now)) StopAnimation();
        }
        catch (Exception ex) { Fail(ex); }
    }

    private void Apply(Dictionary<long, Rect> positions, bool allowResize)
    {
        const uint baseFlags = Native.NoActivate | Native.NoZOrder | Native.NoOwnerZOrder;
        moves.Clear();
        foreach (var (id, rect) in positions)
        {
            if (!managed.TryGetValue(id, out var window)) continue;
            var width = Math.Max(1, (int)Math.Round(rect.Width));
            var height = Math.Max(1, (int)Math.Round(rect.Height));
            var flags = baseFlags;
            var actual = window.Applied;
            if (actual == null)
            {
                frameQueries++;
                var bounds = Native.Bounds((nint)id);
                actual = new PixelPlacement((int)bounds.X, (int)bounds.Y, Math.Max(1, (int)bounds.Width), Math.Max(1, (int)bounds.Height));
            }
            if (!allowResize || (actual.Value.Width == width && actual.Value.Height == height))
            { flags |= Native.NoSize; width = actual.Value.Width; height = actual.Value.Height; }
            // Bound off-screen coordinates even for strips containing thousands of windows.
            var x = (int)Math.Round(Math.Clamp(rect.X, viewport.X - width - 32, viewport.Right + 32));
            var y = (int)Math.Round(rect.Y);
            var placement = new PixelPlacement(x, y, width, height);
            if (window.Applied == placement) continue;
            if (!Native.IsWindow((nint)id)) continue;
            Native.GetWindowThreadProcessId((nint)id, out var processId);
            if (processId != window.Saved.ProcessId) continue;
            ApplyClip((nint)id, window, x, y, width, height);
            if ((flags & Native.NoSize) == 0) ResizeRequests++;
            moves.Add(new WindowMove((nint)id, window, placement, flags));
            frameMoves++;
        }
        if (moves.Count == 0) return;
        var batch = Native.BeginDeferWindowPos(moves.Count);
        foreach (var m in moves)
        {
            if (batch == 0) break;
            var p = m.Placement;
            batch = Native.DeferWindowPos(batch, m.Hwnd, 0, p.X, p.Y, p.Width, p.Height, m.Flags);
        }
        if (batch == 0 || !Native.EndDeferWindowPos(batch))
        {
            foreach (var m in moves)
            {
                var p = m.Placement;
                if (!Native.SetWindowPos(m.Hwnd, 0, p.X, p.Y, p.Width, p.Height, m.Flags) && Native.IsWindow(m.Hwnd))
                    throw new InvalidOperationException("Windows could not apply the strip layout. The session has been paused.");
            }
        }
        foreach (var m in moves)
        {
            m.Window.Applied = m.Placement;
            if ((m.Flags & Native.NoSize) == 0)
            {
                frameQueries++;
                var r = Native.Bounds(m.Hwnd);
                m.Window.Applied = new PixelPlacement((int)r.X, (int)r.Y, Math.Max(1, (int)r.Width), Math.Max(1, (int)r.Height));
            }
        }
    }

    private void ApplyClip(nint hwnd, ManagedWindow window, int x, int y, int width, int height)
    {
        var left = Math.Clamp((int)Math.Ceiling(viewport.X) - x, 0, width);
        var top = Math.Clamp((int)Math.Ceiling(viewport.Y) - y, 0, height);
        var right = Math.Clamp((int)Math.Floor(viewport.Right) - x, 0, width);
        var bottom = Math.Clamp((int)Math.Floor(viewport.Bottom) - y, 0, height);
        var clip = (left, top, right, bottom);
        if (window.Clip == clip) return;
        frameRegions++;
        window.Clip = clip;
        var full = left == 0 && top == 0 && right == width && bottom == height;
        if (full && !window.RegionChanged) return;
        nint region = 0;
        if (!full) region = Native.CreateRectRgn(left, top, right, bottom);
        if (window.Saved.Region is byte[] data)
        {
            var original = Native.ExtCreateRegion(0, (uint)data.Length, data);
            if (full) region = original;
            else { Native.CombineRgn(region, region, original, 1); Native.DeleteObject(original); }
        }
        if (Native.SetWindowRgn(hwnd, region, true) == 0 && region != 0) Native.DeleteObject(region);
        window.RegionChanged = !full;
    }

    private void StopAnimation()
    {
        animation = false;
        frameClock.Stop();
        if (Running && discoveryPending)
        {
            discoveryPending = false;
            dispatcher.BeginInvoke(DispatcherPriority.Background, ScanSafely);
        }
    }

    private void Fail(Exception ex)
    {
        Program.Log(ex.ToString());
        Pause();
        Notice = "Session paused and windows restored: " + ex.Message;
        Changed?.Invoke();
    }

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        Pause();
        foreach (var hook in hooks.Where(h => h != 0)) Native.UnhookWinEvent(hook);
        if (source != null)
        {
            foreach (var id in hotkeys) Native.UnregisterHotKey(source.Handle, id);
            source.RemoveHook(Message);
        }
        poll.Stop();
        frameClock.Dispose();
    }
}
