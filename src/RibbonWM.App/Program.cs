using System.Diagnostics;
using System.Windows;

namespace RibbonWM.App;

internal static class Program
{
    internal static string DataDirectory { get; private set; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "RibbonWM");

    [STAThread]
    public static int Main(string[] args)
    {
        if (args.Length >= 4 && args[0] == "--watchdog")
        {
            Recovery.Watch(int.Parse(args[1]), long.Parse(args[2]), args[3]);
            return 0;
        }
        var dataIndex = Array.IndexOf(args, "--data-dir");
        if (dataIndex >= 0 && dataIndex + 1 < args.Length) DataDirectory = Path.GetFullPath(args[dataIndex + 1]);
        Directory.CreateDirectory(DataDirectory);
        if (args.Length >= 3 && args[0] == "--sample")
        {
            var sampleApp = new Application();
            sampleApp.Run(new SampleWindow(int.Parse(args[1]), int.Parse(args[2])));
            return 0;
        }
        using var mutex = new Mutex(true, "Local\\RibbonWM-" + (args.Contains("--freeze-check") ? "freeze-check" : args.Contains("--benchmark") ? "benchmark" : args.Contains("--smoke") ? "smoke" : args.Contains("--recovery-probe") ? "probe" : "desktop"), out var isNew);
        if (!isNew)
        {
            MessageBox.Show("RibbonWM is already running. Use Ctrl+Alt+R to show its controls.", "RibbonWM");
            return 1;
        }
        var recoveryPath = Path.Combine(DataDirectory, "recovery.json");
        try { Recovery.Restore(recoveryPath); }
        catch (Exception ex) { Log("Startup recovery: " + ex.Message); }
        var app = new Application { ShutdownMode = ShutdownMode.OnMainWindowClose };
        var settings = Settings.Load(Path.Combine(DataDirectory, "settings.json"));
        var testing = args.Contains("--smoke") || args.Contains("--recovery-probe") || args.Contains("--benchmark") || args.Contains("--freeze-check");
        using var manager = new WindowManager(settings, recoveryPath, registerShortcuts: !testing);
        var window = new MainWindow(manager, settings);
        // Keep a separately running desktop controller from enrolling the test controls.
        if (testing) window.WindowStyle = WindowStyle.ToolWindow;
        app.DispatcherUnhandledException += (_, e) =>
        {
            Log(e.Exception.ToString());
            manager.Pause();
            MessageBox.Show("RibbonWM paused and restored your windows.\n\n" + e.Exception.Message, "RibbonWM");
            e.Handled = true;
        };
        AppDomain.CurrentDomain.UnhandledException += (_, e) => Log(e.ExceptionObject.ToString() ?? "Unhandled failure");
        if (args.Contains("--smoke")) window.Loaded += async (_, _) => await Smoke.Run(window, manager, settings, DataDirectory);
        if (args.Contains("--benchmark")) window.Loaded += async (_, _) => await Benchmark.Run(window, manager, settings, DataDirectory);
        if (args.Contains("--freeze-check")) window.Loaded += async (_, _) => await FreezeInteraction.Run(window, manager, settings, DataDirectory);
        if (args.Contains("--recovery-probe")) window.Loaded += (_, _) =>
        {
            var sampleIndex = Array.IndexOf(args, "--sample-pids");
            if (sampleIndex >= 0 && sampleIndex + 1 < args.Length)
                manager.RestrictSamples(args[sampleIndex + 1].Split(',').Select(int.Parse));
            manager.Start(true);
            File.WriteAllText(Path.Combine(DataDirectory, "probe-ready"), "ready");
        };
        app.Run(window);
        return Environment.ExitCode;
    }

    internal static Process Spawn(params string[] args)
    {
        var executable = Environment.ProcessPath ?? throw new InvalidOperationException("Cannot locate RibbonWM.exe.");
        var info = new ProcessStartInfo(executable) { UseShellExecute = false, CreateNoWindow = true, WindowStyle = ProcessWindowStyle.Hidden };
        foreach (var arg in args) info.ArgumentList.Add(arg);
        if (!args.Contains("--data-dir") && !args.Contains("--watchdog"))
        {
            info.ArgumentList.Add("--data-dir");
            info.ArgumentList.Add(DataDirectory);
        }
        return Process.Start(info) ?? throw new InvalidOperationException("Cannot start recovery helper.");
    }

    internal static void Log(string message)
    {
        try
        {
            Directory.CreateDirectory(DataDirectory);
            var path = Path.Combine(DataDirectory, "ribbon.log");
            if (File.Exists(path) && new FileInfo(path).Length > 1_000_000) File.Move(path, path + ".previous", true);
            File.AppendAllText(path, DateTimeOffset.Now.ToString("O") + " " + message + Environment.NewLine);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }
}
