using System.Diagnostics;
using System.Text.Json;
using RibbonWM.Core;

namespace RibbonWM.App;

/// <summary>Opt-in integration test using only this project's disposable sample windows.</summary>
internal static class Smoke
{
    public static async Task Run(MainWindow controls, WindowManager manager, string directory)
    {
        var checks = new List<string>();
        var clients = new List<Process>();
        Process? probe = null;
        var originals = new List<SavedWindow>();
        try
        {
            for (int i = 1; i <= 5; i++) clients.Add(Program.Spawn("--sample", i.ToString(), Environment.ProcessId.ToString()));
            await Until(() => Samples().Count == 5, "Five sample clients did not open.");
            await Task.Delay(350);
            originals = Samples().Select(SavedWindow.Capture).ToList();
            var originalBounds = originals.ToDictionary(w => w.Handle, w => Native.Bounds((nint)w.Handle));
            manager.Start(true);
            await Until(() => manager.Count == 5, "Five windows were not admitted.");
            await Task.Delay(500);
            Check(manager.Tiles.Count == 5, "all five real windows admitted", checks);
            Check(manager.Tiles.All(t => Native.Bounds((nint)t.Id).Width <= manager.Viewport.Width * .55), "half-width presets applied", checks);
            var firstWidths = manager.Tiles.ToDictionary(t => t.Id, t => Native.Bounds((nint)t.Id).Width);
            for (int i = 0; i < 5; i++) manager.Navigate(-1);
            await Task.Delay(350);
            var leftId = manager.Focused;
            for (int i = 0; i < 4; i++) manager.Navigate(1);
            await Task.Delay(350);
            Check(manager.Focused != leftId, "keyboard command navigation changes focus", checks);
            var focused = Native.Bounds((nint)manager.Focused!.Value);
            Check(focused.X >= manager.Viewport.X - 2 && focused.Right <= manager.Viewport.Right + 2, "focused window is fully revealed", checks);
            Check(manager.Tiles.All(t => Math.Abs(Native.Bounds((nint)t.Id).Width - firstWidths[t.Id]) <= 2), "scrolling preserves widths", checks);
            Check(manager.AnimationFrames >= 10, "intermediate animation frames applied to real windows", checks);
            manager.Navigate(-1);
            await Task.Delay(55);
            var before = Native.Bounds((nint)manager.Focused!.Value);
            var prior = manager.Focused.Value;
            manager.Navigate(1);
            var after = Native.Bounds((nint)prior);
            Check(Math.Abs(before.X - after.X) < 12, "rapid direction change does not jump to a stale target", checks);
            await Task.Delay(350);
            manager.CycleWidth();
            await Task.Delay(350);
            Check(Native.Bounds((nint)manager.Focused!.Value).Width > firstWidths[manager.Focused.Value] * 1.2, "width cycling resizes actual window", checks);
            var order = manager.Tiles.Select(t => t.Id).ToArray();
            manager.Reorder(-1);
            await Task.Delay(350);
            Check(!order.SequenceEqual(manager.Tiles.Select(t => t.Id)), "reorder changes strip order", checks);
            manager.FloatFocused();
            await Task.Delay(350);
            Check(manager.Count == 4, "release returns a window to floating", checks);
            var closingId = manager.Tiles.First().Id;
            var expectedFocus = manager.Focused;
            Native.GetWindowThreadProcessId((nint)closingId, out var closingPid);
            using (var closing = Process.GetProcessById((int)closingPid)) closing.CloseMainWindow();
            await Until(() => manager.Count == 3, "Closed window was not removed from the strip.");
            await Task.Delay(350);
            Check(manager.Focused == expectedFocus, "closing a different window preserves focus", checks);
            manager.Pause();
            await Task.Delay(350);
            Check(originals.All(w => !Native.IsWindow((nint)w.Handle) || Near(Native.Bounds((nint)w.Handle), originalBounds[w.Handle])), "pause restores every original position and size", checks);
            Check(originals.All(w => !Native.IsWindow((nint)w.Handle) || RegionCleared((nint)w.Handle)), "pause removes temporary clipping regions", checks);

            var probeDir = Path.Combine(directory, "recovery-probe");
            manager.SuspendShortcutsForRecoveryTest();
            Directory.CreateDirectory(probeDir);
            var readyPath = Path.Combine(probeDir, "probe-ready");
            if (File.Exists(readyPath)) File.Delete(readyPath);
            probe = Program.Spawn("--recovery-probe", "--data-dir", probeDir);
            await Until(() => File.Exists(readyPath), "Recovery test process did not start.");
            await Task.Delay(500);
            probe.Kill(); // Leave its independently running watchdog alive.
            await Until(() => originals.All(w => !Native.IsWindow((nint)w.Handle) || Near(Native.Bounds((nint)w.Handle), originalBounds[w.Handle])), "Watchdog did not restore windows after process termination.");
            Check(originals.All(w => !Native.IsWindow((nint)w.Handle) || RegionCleared((nint)w.Handle)), "watchdog restores clipping after abrupt termination", checks);
            checks.Add("watchdog restores original positions after abrupt termination");
            File.WriteAllText(Path.Combine(directory, "smoke-result.json"), JsonSerializer.Serialize(new
            {
                success = true, checks, animationFrames = manager.AnimationFrames,
                largestObservedFrameGapMs = Math.Round(manager.LargestFrameGapMs, 1),
                note = "Frame timing is diagnostic, not a guarantee of visual smoothness."
            }, Recovery.Json));
        }
        catch (Exception ex)
        {
            File.WriteAllText(Path.Combine(directory, "smoke-result.json"), JsonSerializer.Serialize(new { success = false, checks, error = ex.ToString() }, Recovery.Json));
            Environment.ExitCode = 1;
        }
        finally
        {
            if (probe is { HasExited: false }) probe.Kill();
            probe?.Dispose();
            manager.Pause();
            foreach (var original in originals) original.Restore();
            foreach (var client in clients)
            {
                if (!client.HasExited) client.CloseMainWindow();
                client.Dispose();
            }
            controls.Close();
        }
    }

    private static List<nint> Samples() => Native.Windows().Where(h => Native.Title(h).StartsWith("Ribbon sample · ", StringComparison.Ordinal)).ToList();
    private static void Check(bool success, string label, List<string> checks)
    {
        if (!success) throw new InvalidOperationException(label);
        checks.Add(label);
    }
    private static bool Near(Rect a, Rect b) => Math.Abs(a.X - b.X) <= 2 && Math.Abs(a.Y - b.Y) <= 2 && Math.Abs(a.Width - b.Width) <= 2 && Math.Abs(a.Height - b.Height) <= 2;
    private static bool RegionCleared(nint hwnd)
    {
        var rgn = Native.CreateRectRgn(0, 0, 0, 0);
        try { return Native.GetWindowRgn(hwnd, rgn) == 0; }
        finally { Native.DeleteObject(rgn); }
    }
    private static async Task Until(Func<bool> condition, string error)
    {
        var elapsed = Stopwatch.StartNew();
        while (!condition())
        {
            if (elapsed.Elapsed.TotalSeconds > 12) throw new TimeoutException(error);
            await Task.Delay(80);
        }
    }
}
