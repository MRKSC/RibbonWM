using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows.Threading;
using Microsoft.Win32.SafeHandles;

namespace RibbonWM.App;

/// <summary>Monitor-rate cadence, independent of whether the controls are rendered.</summary>
internal sealed class FrameClock : IDisposable
{
    private sealed class TimerHandle(nint handle) : WaitHandle
    {
        public void Initialize() => SafeWaitHandle = new SafeWaitHandle(handle, true);
    }
    private readonly Dispatcher dispatcher;
    private readonly Action tick;
    private readonly AutoResetEvent changed = new(false);
    private readonly ManualResetEvent closed = new(false);
    private readonly TimerHandle? timer;
    private readonly Thread thread;
    private volatile bool active;
    private long generation;
    private long period;
    private int queued;
    public string Source { get; }
    public double QueueDelayMs { get; private set; }
    public double WakeDelayMs { get; private set; }
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern nint CreateWaitableTimerExW(nint attributes, string? name, uint flags, uint access);
    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool SetWaitableTimerEx(nint timer, ref long due, int period, nint completion, nint argument, nint reason, uint tolerance);

    public FrameClock(Dispatcher dispatcher, Action tick)
    {
        this.dispatcher = dispatcher;
        this.tick = tick;
        var handle = CreateWaitableTimerExW(0, null, 2, 0x1F0003);
        Source = "high-resolution waitable timer";
        if (handle == 0) { handle = CreateWaitableTimerExW(0, null, 0, 0x1F0003); Source = "standard waitable timer"; }
        if (handle != 0) { timer = new TimerHandle(handle); timer.Initialize(); }
        else Source = "event timeout fallback";
        thread = new Thread(Run) { IsBackground = true, Name = "RibbonWM frame cadence" };
        thread.Start();
    }
    public void Start(double refreshHz)
    {
        period = Math.Max(1, (long)(Stopwatch.Frequency / Math.Clamp(refreshHz, 30, 360)));
        Interlocked.Increment(ref generation);
        active = true;
        changed.Set();
    }
    public void Stop() { active = false; Interlocked.Increment(ref generation); changed.Set(); }
    private void Run()
    {
        var idle = new WaitHandle[] { closed, changed };
        var waits = timer == null ? idle : new WaitHandle[] { closed, changed, timer };
        while (WaitHandle.WaitAny(idle) != 0)
        {
            long deadline = Stopwatch.GetTimestamp();
            while (active && !closed.WaitOne(0))
            {
                deadline += period;
                var now = Stopwatch.GetTimestamp();
                if (deadline <= now) deadline += ((now - deadline) / period + 1) * period;
                var remaining = deadline - now;
                int result;
                if (timer != null)
                {
                    long due = -Math.Max(1, remaining * 10_000_000 / Stopwatch.Frequency);
                    if (!SetWaitableTimerEx(timer.SafeWaitHandle.DangerousGetHandle(), ref due, 0, 0, 0, 0, 0))
                    { result = WaitHandle.WaitAny(idle, Math.Max(1, (int)Math.Ceiling(remaining * 1000d / Stopwatch.Frequency))); }
                    else result = WaitHandle.WaitAny(waits);
                }
                else result = WaitHandle.WaitAny(idle, Math.Max(1, (int)Math.Ceiling(remaining * 1000d / Stopwatch.Frequency)));
                if (result == 0) return;
                if (result == 1) { deadline = Stopwatch.GetTimestamp(); continue; }
                var enqueuedAt = Stopwatch.GetTimestamp();
                var wakeDelayMs = Math.Max(0, (enqueuedAt - deadline) * 1000d / Stopwatch.Frequency);
                var token = Interlocked.Read(ref generation);
                if (Interlocked.Exchange(ref queued, 1) != 0) continue;
                dispatcher.BeginInvoke(DispatcherPriority.Render, () =>
                {
                    try
                    {
                        if (active && token == Interlocked.Read(ref generation))
                        {
                            QueueDelayMs = Stopwatch.GetElapsedTime(enqueuedAt).TotalMilliseconds;
                            WakeDelayMs = wakeDelayMs;
                            tick();
                        }
                    }
                    finally { Interlocked.Exchange(ref queued, 0); }
                });
            }
        }
    }
    public void Dispose()
    {
        active = false;
        closed.Set();
        changed.Set();
        if (!thread.Join(1000)) return;
        timer?.Dispose(); changed.Dispose(); closed.Dispose();
    }
}
