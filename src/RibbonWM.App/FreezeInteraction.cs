using System.Diagnostics;
using System.Text.Json;
using System.Windows.Threading;
using RibbonWM.Core;

namespace RibbonWM.App;

/// <summary>Isolated manual/desktop interaction fixture; never enrolls everyday applications.</summary>
internal static class FreezeInteraction
{
    public static async Task Run(MainWindow controls, WindowManager manager, Settings settings, string directory)
    {
        var clients = new List<Process>();
        settings.Layout = LayoutMode.SlideOnly;
        settings.DefaultWidth = .33;
        controls.Title = "RibbonWM · Freeze test controls";
        manager.RestrictSamples([]);
        foreach (var i in Enumerable.Range(1, 5)) clients.Add(Program.Spawn("--sample", i.ToString(), Environment.ProcessId.ToString()));
        var ready = Stopwatch.StartNew();
        while (clients.Any(p => p.MainWindowHandle == 0))
        {
            foreach (var p in clients) p.Refresh();
            if (ready.Elapsed.TotalSeconds > 15) throw new TimeoutException("Interaction samples did not open.");
            await Task.Delay(100);
        }
        manager.RestrictSamples(clients.Select(p => p.Id));
        manager.Start(true);
        await Task.Delay(500);
        manager.Focus(manager.Tiles[2].Id);
        await Task.Delay(400);
        var snapshot = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
        snapshot.Tick += (_, _) =>
        {
            var report = new
            {
                freeze = settings.FreezeSlideOnly, focused = manager.Focused,
                windows = manager.Tiles.Select(t => new { id = t.Id, bounds = Native.Bounds((nint)t.Id) }).ToArray()
            };
            File.WriteAllText(Path.Combine(directory, "interaction.json"), JsonSerializer.Serialize(report, Recovery.Json));
        };
        snapshot.Start();
        controls.Closed += (_, _) =>
        {
            snapshot.Stop();
            foreach (var p in clients) { if (!p.HasExited) p.CloseMainWindow(); p.Dispose(); }
        };
        controls.Show();
        controls.Activate();
    }
}
