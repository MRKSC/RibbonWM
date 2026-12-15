using System.Diagnostics;
using System.Text.Json;
using RibbonWM.Core;

namespace RibbonWM.App;

internal static class Benchmark
{
    public static async Task Run(MainWindow controls, WindowManager manager, Settings settings, string directory)
    {
        var clients = new List<Process>();
        var results = new List<object>();
        try
        {
            settings.Layout = LayoutMode.SlideOnly;
            settings.DefaultWidth = .33;
            settings.AnimationMs = 210;
            for (int i = 1; i <= 12; i++) clients.Add(Program.Spawn("--sample", i.ToString(), Environment.ProcessId.ToString()));
            var wait = Stopwatch.StartNew();
            while (SampleHandles(clients).Count != 12)
            {
                if (wait.Elapsed.TotalSeconds > 20) throw new TimeoutException("Benchmark clients did not open.");
                await Task.Delay(100);
            }
            await Task.Delay(800);
            foreach (var count in new[] { 5, 12 })
            {
                manager.RestrictSamples(clients.Take(count).Select(p => p.Id));
                manager.Start(true);
                await Task.Delay(800);
                foreach (var visible in new[] { true, false })
                {
                    if (visible) controls.Show(); else controls.Hide();
                    manager.Focus(manager.Tiles[count / 2].Id);
                    await Task.Delay(350);
                    // Warm up both directions and the visibility-specific animation clock.
                    for (int i = 0; i < 4; i++) { manager.Navigate(i % 2 == 0 ? -1 : 1); await Task.Delay(270); }
                    var capture = new PerformanceCapture();
                    manager.Capture = capture;
                    var allocated = GC.GetAllocatedBytesForCurrentThread();
                    var started = Stopwatch.GetTimestamp();
                    for (int i = 0; i < 16; i++) { manager.Navigate(i % 4 < 2 ? -1 : 1); await Task.Delay(270); }
                    manager.Capture = null;
                    results.Add(new
                    {
                        windows = count, controlsVisible = visible,
                        elapsedMs = Math.Round(Stopwatch.GetElapsedTime(started).TotalMilliseconds, 3),
                        totalUiThreadAllocations = GC.GetAllocatedBytesForCurrentThread() - allocated,
                        metrics = capture.Report(Native.RefreshRate())
                    });
                }
                manager.Pause();
            }
            File.WriteAllText(Path.Combine(directory, "benchmark.json"), JsonSerializer.Serialize(new
            {
                success = true, refreshHz = Native.RefreshRate(), clockSource = manager.ClockSource, animationMs = 210, width = .33,
                transitionsPerCase = 16, results,
                note = "Application update timings, not measured display presentation. Generated WPF sample clients; excludes startup/admission and warmup."
            }, Recovery.Json));
        }
        catch (Exception ex)
        {
            File.WriteAllText(Path.Combine(directory, "benchmark.json"), JsonSerializer.Serialize(new { success = false, error = ex.ToString(), results }, Recovery.Json));
            Environment.ExitCode = 1;
        }
        finally
        {
            manager.Capture = null;
            manager.Pause();
            foreach (var client in clients)
            {
                if (!client.HasExited) client.CloseMainWindow();
                client.Dispose();
            }
            controls.Close();
        }
    }
    private static List<nint> SampleHandles(List<Process> processes)
    {
        var ids = processes.Select(p => p.Id).ToHashSet();
        return Native.Windows().Where(h =>
        {
            Native.GetWindowThreadProcessId(h, out var pid);
            return ids.Contains((int)pid) && Native.Title(h).StartsWith("Ribbon sample · ", StringComparison.Ordinal);
        }).ToList();
    }
}
