using System.Diagnostics;
using System.Text.Json;
using RibbonWM.Core;

namespace RibbonWM.App;

/// <summary>Opt-in integration test using only this project's disposable sample windows.</summary>
internal static class Smoke
{
    public static async Task Run(MainWindow controls, WindowManager manager, Settings settings, string directory)
    {
        var checks = new List<string>();
        var clients = new List<Process>();
        Process? probe = null;
        var originals = new List<SavedWindow>();
        try
        {
            foreach (var (percent, expected) in new[] { ("33", .33), ("47.5", .475), ("47,5", .475), ("81%", .81), ("100", 1d) })
                Check(Settings.TryParseWidthPercent(percent, out var parsed) && Math.Abs(parsed - expected) < .000000001,
                    "custom width input accepted: " + percent, checks);
            foreach (var invalid in new[] { "", "32.9", "100.1", "abc", "NaN", "55%%" })
                Check(!Settings.TryParseWidthPercent(invalid, out _), "invalid custom width rejected: " + invalid, checks);
            var widthPath = Path.Combine(directory, "custom-width-settings.json");
            foreach (var width in new[] { .33, .475, .81, 1d, 2d / 3 })
            {
                var custom = new Settings { DefaultWidth = width };
                custom.Save(widthPath);
                Check(Math.Abs(Settings.Load(widthPath).DefaultWidth - width) < .000000001,
                    "custom default width persists without preset rounding: " + width, checks);
            }
            foreach (var (value, expected) in new[] { (.2, .33), (1.2, 1d), (double.NaN, .5) })
            {
                var invalid = new Settings { DefaultWidth = value };
                invalid.Validate();
                Check(invalid.DefaultWidth == expected, "stored width validation handles " + value, checks);
            }
            settings.Layout = LayoutMode.SideBySide;
            for (int i = 1; i <= 5; i++) clients.Add(Program.Spawn("--sample", i.ToString(), Environment.ProcessId.ToString()));
            var sampleIds = clients.Select(p => p.Id).ToHashSet();
            manager.RestrictSamples(sampleIds);
            await Until(() => Samples(sampleIds).Count == 5, "Five sample clients did not open.");
            await Task.Delay(350);
            originals = Samples(sampleIds).Select(SavedWindow.Capture).ToList();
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
            var centeredOrder = manager.Tiles.Select(t => t.Id).ToArray();
            manager.Focus(centeredOrder[2]);
            settings.Layout = LayoutMode.Centered;
            manager.PreferencesChanged();
            await Task.Delay(350);
            var main = Native.Bounds((nint)centeredOrder[2]);
            var left = Native.Bounds((nint)centeredOrder[1]);
            var right = Native.Bounds((nint)centeredOrder[3]);
            Check(Centered(main, manager.Viewport), "centered layout places the real main window at screen center", checks);
            Check(main.Width > left.Width * 1.9 && Math.Abs(left.Width - right.Width) <= 2,
                "centered main is twice as wide as both side windows", checks);
            Check(left.X >= manager.Viewport.X - 2 && right.Right <= manager.Viewport.Right + 2,
                "both neighboring real windows fit beside the centered main", checks);
            manager.Navigate(1);
            await Task.Delay(350);
            Check(manager.Focused == centeredOrder[3] && Centered(Native.Bounds((nint)centeredOrder[3]), manager.Viewport),
                "navigation promotes the next real window into the wide center", checks);
            manager.Navigate(-1);
            await Task.Delay(55);
            var interruptedId = manager.Focused!.Value;
            var displayed = Native.Bounds((nint)interruptedId);
            manager.Navigate(1);
            var retargeted = Native.Bounds((nint)interruptedId);
            Check(Math.Abs(displayed.X - retargeted.X) < 12 && Math.Abs(displayed.Width - retargeted.Width) < 12,
                "centered navigation can reverse without position or width jumps", checks);
            await Task.Delay(350);
            var roundtripPath = Path.Combine(directory, "layout-roundtrip.json");
            settings.Save(roundtripPath);
            Check(Settings.Load(roundtripPath).Layout == LayoutMode.Centered, "centered layout preference survives saving and reloading", checks);
            var legacyPath = Path.Combine(directory, "legacy-settings.json");
            File.WriteAllText(legacyPath, "{\"AnimationMs\":180,\"Gap\":22}");
            var legacy = Settings.Load(legacyPath);
            Check(legacy.Layout == LayoutMode.SideBySide && legacy.AnimationMs == 180 && legacy.Gap == 22,
                "existing preferences migrate without changing the original layout", checks);
            settings.Layout = LayoutMode.SlideOnly;
            manager.PreferencesChanged();
            await Task.Delay(350);
            var slideSizes = manager.Tiles.ToDictionary(t => t.Id, t => Native.Bounds((nint)t.Id));
            var resizeRequests = manager.ResizeRequests;
            manager.Navigate(-1);
            bool sizesStable = true;
            for (int i = 0; i < 8; i++)
            {
                await Task.Delay(35);
                sizesStable &= slideSizes.All(p => SameSizeAndY(Native.Bounds((nint)p.Key), p.Value));
            }
            Check(sizesStable, "slide-only navigation preserves real window sizes throughout the animation", checks);
            Check(manager.ResizeRequests == resizeRequests, "slide-only navigation sends no native resize requests", checks);
            Check(Centered(Native.Bounds((nint)manager.Focused!.Value), manager.Viewport), "slide-only navigation centers the selected real window", checks);
            manager.Navigate(1);
            await Task.Delay(55);
            var slideBeforeReverse = manager.Tiles.ToDictionary(t => t.Id, t => Native.Bounds((nint)t.Id));
            manager.Navigate(-1);
            Check(slideBeforeReverse.All(p => Math.Abs(Native.Bounds((nint)p.Key).X - p.Value.X) < 12),
                "slide-only direction changes remain continuous", checks);
            await Task.Delay(350);
            Check(slideSizes.All(p => SameSizeAndY(Native.Bounds((nint)p.Key), p.Value)) && manager.ResizeRequests == resizeRequests,
                "rapid slide-only navigation keeps all sizes fixed without resize requests", checks);
            manager.Focus(centeredOrder[4]);
            await Task.Delay(350);
            var explicitWidthBefore = Native.Bounds((nint)manager.Focused!.Value).Width;
            var requestsBeforePreset = manager.ResizeRequests;
            manager.CycleWidth();
            var explicitWidth = Native.Bounds((nint)manager.Focused.Value).Width;
            Check(explicitWidth > explicitWidthBefore * 1.2, "slide-only width preset applies its new size immediately", checks);
            bool presetStable = true;
            for (int i = 0; i < 8; i++)
            {
                await Task.Delay(35);
                presetStable &= Native.Bounds((nint)manager.Focused.Value).Width == explicitWidth;
            }
            Check(presetStable && manager.ResizeRequests == requestsBeforePreset + 1,
                "slide-only width change issues one resize and never animates dimensions", checks);
            settings.Save(roundtripPath);
            Check(Settings.Load(roundtripPath).Layout == LayoutMode.SlideOnly, "slide-only preference survives saving and reloading", checks);
            settings.Layout = LayoutMode.SideBySide;
            manager.PreferencesChanged();
            await Task.Delay(350);
            Check(centeredOrder.SequenceEqual(manager.Tiles.Select(t => t.Id)) &&
                Math.Abs(Native.Bounds((nint)centeredOrder[2]).Width - firstWidths[centeredOrder[2]]) <= 2,
                "returning to side by side preserves order and preferred widths", checks);
            manager.Pause();
            settings.Layout = LayoutMode.SlideOnly;
            settings.DefaultWidth = .33;
            manager.Start(true);
            await Task.Delay(350);
            var freezeIds = manager.Tiles.Select(t => t.Id).ToArray();
            manager.Focus(freezeIds[2]);
            await Task.Delay(350);
            settings.FreezeSlideOnly = true;
            manager.FreezeChanged();
            var heldBounds = manager.Tiles.ToDictionary(t => t.Id, t => Native.Bounds((nint)t.Id));
            manager.PointerClicked(freezeIds[1], false);
            await Task.Delay(750);
            Check(manager.Focused == freezeIds[1] && heldBounds.All(p => Near(Native.Bounds((nint)p.Key), p.Value)),
                "Freeze focuses adjacent windows without moving any window, including after discovery", checks);
            manager.PointerClicked(freezeIds[1], true);
            await Task.Delay(350);
            Check(Centered(Native.Bounds((nint)freezeIds[1]), manager.Viewport), "Ctrl+Alt click intent centers a frozen window", checks);
            manager.PointerClicked(freezeIds[2], false);
            manager.PointerClicked(freezeIds[2], true);
            await Task.Delay(350);
            Check(Centered(Native.Bounds((nint)freezeIds[2]), manager.Viewport), "Ctrl+Alt click intent also centers an already-focused frozen window", checks);
            manager.Navigate(-1);
            await Task.Delay(55);
            heldBounds = manager.Tiles.ToDictionary(t => t.Id, t => Native.Bounds((nint)t.Id));
            manager.PointerClicked(freezeIds[2], false);
            await Task.Delay(350);
            Check(heldBounds.All(p => Near(Native.Bounds((nint)p.Key), p.Value)), "ordinary frozen click stops an in-progress slide in place", checks);
            manager.Navigate(1);
            await Task.Delay(350);
            Check(Centered(Native.Bounds((nint)manager.Focused!.Value), manager.Viewport), "keyboard navigation still centers while Freeze is enabled", checks);
            settings.Save(roundtripPath);
            Check(Settings.Load(roundtripPath).FreezeSlideOnly, "Freeze preference survives saving and reloading", checks);
            settings.FreezeSlideOnly = false;
            manager.FreezeChanged();
            manager.PointerClicked(freezeIds[1], false);
            await Task.Delay(350);
            Check(Centered(Native.Bounds((nint)freezeIds[1]), manager.Viewport), "disabling Freeze restores ordinary click centering", checks);
            manager.Pause();
            settings.Layout = LayoutMode.SideBySide;
            settings.DefaultWidth = .5;
            manager.Start(true);
            await Task.Delay(350);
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
            Directory.CreateDirectory(probeDir);
            var readyPath = Path.Combine(probeDir, "probe-ready");
            if (File.Exists(readyPath)) File.Delete(readyPath);
            probe = Program.Spawn("--recovery-probe", "--data-dir", probeDir, "--sample-pids", string.Join(',', clients.Select(p => p.Id)));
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

    private static List<nint> Samples(HashSet<int> ids) => Native.Windows().Where(h =>
    {
        Native.GetWindowThreadProcessId(h, out var pid);
        return ids.Contains((int)pid) && Native.Title(h).StartsWith("Ribbon sample · ", StringComparison.Ordinal);
    }).ToList();
    private static void Check(bool success, string label, List<string> checks)
    {
        if (!success) throw new InvalidOperationException(label);
        checks.Add(label);
    }
    private static bool Near(Rect a, Rect b) => Math.Abs(a.X - b.X) <= 2 && Math.Abs(a.Y - b.Y) <= 2 && Math.Abs(a.Width - b.Width) <= 2 && Math.Abs(a.Height - b.Height) <= 2;
    private static bool Centered(Rect window, Rect viewport) => Math.Abs(window.X + window.Width / 2 - viewport.X - viewport.Width / 2) <= 2;
    private static bool SameSizeAndY(Rect a, Rect b) => a.Width == b.Width && a.Height == b.Height && a.Y == b.Y;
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
