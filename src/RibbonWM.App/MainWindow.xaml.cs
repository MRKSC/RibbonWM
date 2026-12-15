using System.Diagnostics;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using RibbonWM.Core;

namespace RibbonWM.App;

public partial class MainWindow : Window
{
    private readonly WindowManager manager;
    private readonly Settings settings;
    private readonly System.Windows.Forms.NotifyIcon tray;
    private readonly List<Process> samples = [];
    private readonly DispatcherTimer previewTimer;
    private bool startingSamples;
    private bool loadingPreferences = true;
    private readonly Dictionary<long, Border> previewTiles = [];
    private readonly HashSet<long> previewIds = [];
    private readonly List<long> previewRemove = [];
    private readonly Rectangle previewScreen = new() { Height = 82, RadiusX = 7, RadiusY = 7, Stroke = Brush("#72DBC5"), StrokeThickness = 1.5, IsHitTestVisible = false };
    private readonly SolidColorBrush previewActive = Brush("#407B70"), previewIdle = Brush("#283D4B"), previewOutline = Brush("#72DBC5"), previewBorder = Brush("#425C6B");

    internal MainWindow(WindowManager manager, Settings settings)
    {
        this.manager = manager;
        this.settings = settings;
        previewTimer = new DispatcherTimer(TimeSpan.FromMilliseconds(33), DispatcherPriority.Background, (_, _) => DrawPreview(), Dispatcher);
        InitializeComponent();
        SideBySideLayout.IsChecked = settings.Layout == LayoutMode.SideBySide;
        CenteredLayout.IsChecked = settings.Layout == LayoutMode.Centered;
        SlideOnlyLayout.IsChecked = settings.Layout == LayoutMode.SlideOnly;
        FreezeOption.IsChecked = settings.FreezeSlideOnly;
        Duration.Value = settings.AnimationMs;
        DefaultWidth.Text = (settings.DefaultWidth * 100).ToString("0.##", CultureInfo.CurrentCulture);
        Gap.SelectedIndex = settings.Gap < 11 ? 0 : settings.Gap < 18 ? 1 : 2;
        Exclusions.Text = string.Join(", ", settings.ExcludedProcesses);
        tray = new System.Windows.Forms.NotifyIcon
        {
            Text = "RibbonWM · paused", Icon = System.Drawing.SystemIcons.Application, Visible = true
        };
        var menu = new System.Windows.Forms.ContextMenuStrip();
        menu.Items.Add("Show RibbonWM", null, (_, _) => Dispatcher.Invoke(ShowControls));
        menu.Items.Add("Pause and restore", null, (_, _) => Dispatcher.Invoke(() => manager.Pause()));
        menu.Items.Add("Exit", null, (_, _) => Dispatcher.Invoke(Close));
        tray.ContextMenuStrip = menu;
        tray.DoubleClick += (_, _) => Dispatcher.Invoke(ShowControls);
        manager.Changed += Refresh;
        manager.ShowRequested += ShowControls;
        IsVisibleChanged += (_, _) => { if (IsVisible && manager.Running) previewTimer.Start(); else previewTimer.Stop(); };
        SourceInitialized += (_, _) => manager.Attach(HwndSource.FromHwnd(new WindowInteropHelper(this).Handle));
        Closed += (_, _) =>
        {
            previewTimer.Stop();
            manager.Dispose();
            manager.Changed -= Refresh;
            tray.Dispose();
            CloseSamples();
        };
        Refresh();
        loadingPreferences = false;
    }

    private void ShowControls() { Show(); WindowState = WindowState.Normal; Activate(); }
    private void ToTray(object sender, RoutedEventArgs e) => Hide();
    private void Previous(object sender, RoutedEventArgs e) => manager.Navigate(-1);
    private void Next(object sender, RoutedEventArgs e) => manager.Navigate(1);
    private void ChangeWidth(object sender, RoutedEventArgs e) => manager.CycleWidth();
    private void PreviewResized(object sender, SizeChangedEventArgs e) { if (manager != null) DrawPreview(); }
    private void DurationChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    { if (DurationLabel != null) DurationLabel.Text = e.NewValue == 0 ? "Instant" : $"{e.NewValue:0} ms"; }
    private void DefaultWidthChanged(object sender, TextChangedEventArgs e)
    { if (DefaultWidthError != null) DefaultWidthError.Visibility = Visibility.Collapsed; }

    private void LayoutChanged(object sender, RoutedEventArgs e)
    {
        if (loadingPreferences) return;
        var selected = SlideOnlyLayout.IsChecked == true ? LayoutMode.SlideOnly :
            CenteredLayout.IsChecked == true ? LayoutMode.Centered : LayoutMode.SideBySide;
        if (settings.Layout == selected) return;
        settings.Layout = selected;
        manager.PreferencesChanged();
        try { settings.Save(System.IO.Path.Combine(Program.DataDirectory, "settings.json")); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        { StatusText.Text = "Layout changed, but could not save the preference: " + ex.Message; }
    }

    private void FreezeChanged(object sender, RoutedEventArgs e)
    {
        if (loadingPreferences || settings.FreezeSlideOnly == (FreezeOption.IsChecked == true)) return;
        var previous = settings.FreezeSlideOnly;
        settings.FreezeSlideOnly = FreezeOption.IsChecked == true;
        try
        {
            manager.FreezeChanged();
            settings.Save(System.IO.Path.Combine(Program.DataDirectory, "settings.json"));
        }
        catch (Exception ex)
        {
            settings.FreezeSlideOnly = previous;
            FreezeOption.IsChecked = previous;
            manager.FreezeChanged();
            StatusText.Text = "Could not apply Freeze: " + ex.Message;
        }
    }

    private void ToggleSession(object sender, RoutedEventArgs e)
    {
        try
        {
            if (manager.Running) manager.Pause();
            else { CloseSamples(); manager.Start(false); }
        }
        catch (Exception ex) { MessageBox.Show(this, ex.Message, "Could not start RibbonWM"); }
    }

    private async void TrySamples(object sender, RoutedEventArgs e) => await StartSamples();

    internal async Task StartSamples()
    {
        if (startingSamples) return;
        startingSamples = true;
        SampleButton.IsEnabled = false;
        try
        {
            manager.Pause();
            CloseSamples();
            manager.Start(true);
            for (var i = 1; i <= 5; i++)
            {
                samples.Add(Program.Spawn("--sample", i.ToString(), Environment.ProcessId.ToString()));
                await Task.Delay(170);
            }
            await Task.Delay(450);
            ShowControls();
        }
        catch (Exception ex)
        {
            manager.Pause();
            MessageBox.Show(this, ex.Message, "Sample windows");
        }
        finally { startingSamples = false; SampleButton.IsEnabled = true; }
    }

    private void CloseSamples()
    {
        foreach (var process in samples)
        {
            try { if (!process.HasExited) process.CloseMainWindow(); }
            catch (InvalidOperationException) { }
            process.Dispose();
        }
        samples.Clear();
    }

    private void SavePreferences(object sender, RoutedEventArgs e)
    {
        if (!Settings.TryParseWidthPercent(DefaultWidth.Text, out var defaultWidth))
        {
            DefaultWidthError.Visibility = Visibility.Visible;
            DefaultWidth.Focus();
            DefaultWidth.SelectAll();
            return;
        }
        try
        {
            settings.AnimationMs = (int)Duration.Value;
            settings.DefaultWidth = defaultWidth;
            settings.Gap = int.Parse((string)((ComboBoxItem)Gap.SelectedItem).Tag);
            settings.ExcludedProcesses = Exclusions.Text.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
                .Select(p => p.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? p[..^4] : p).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
            settings.Save(System.IO.Path.Combine(Program.DataDirectory, "settings.json"));
            manager.PreferencesChanged();
            StatusText.Text = "Preferences saved. Width changes apply to newly opened windows; W changes the focused window.";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        { MessageBox.Show(this, "Could not save preferences: " + ex.Message, "RibbonWM"); }
    }

    private void Refresh()
    {
        if (manager.Running && IsVisible) previewTimer.Start(); else previewTimer.Stop();
        ModeLabel.Text = !manager.Running ? "PAUSED" : manager.Demo ? "SAMPLE MODE" : "FLOWING";
        StatusText.Text = manager.Notice;
        SideBySideLayout.IsChecked = settings.Layout == LayoutMode.SideBySide;
        CenteredLayout.IsChecked = settings.Layout == LayoutMode.Centered;
        SlideOnlyLayout.IsChecked = settings.Layout == LayoutMode.SlideOnly;
        FreezeOption.IsEnabled = settings.Layout == LayoutMode.SlideOnly;
        FreezeOption.IsChecked = settings.FreezeSlideOnly;
        LayoutHint.Text = settings.Layout switch
        {
            LayoutMode.Centered => "The selected window takes the wide center. Its neighbors share the sides.",
            LayoutMode.SlideOnly when settings.FreezeSlideOnly => "Click windows to work in place. Ctrl+Alt+click or keyboard navigation centers them.",
            LayoutMode.SlideOnly => "Focus stays centered. Windows slide horizontally at their saved sizes.",
            _ => "Windows keep their widths. The strip slides only when more room is needed."
        };
        StartButton.Content = manager.Running ? "Pause & restore" : "Start my windows";
        WindowCount.Text = $"{manager.Count} WINDOW{(manager.Count == 1 ? "" : "S")}";
        tray.Text = manager.Running ? $"RibbonWM · {manager.Count} windows" : "RibbonWM · paused";
        EmptyLabel.Visibility = manager.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        PreviousButton.IsEnabled = NextButton.IsEnabled = WidthButton.IsEnabled = manager.Count > 0;
        WindowList.Children.Clear();
        foreach (var tile in manager.Tiles)
        {
            var title = Native.Title((nint)tile.Id);
            var button = new Button
            {
                Content = new TextBlock { Text = title, TextTrimming = TextTrimming.CharacterEllipsis },
                HorizontalContentAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 0, 0, 5), Padding = new Thickness(10, 8, 10, 8),
                Background = Brush(tile.Id == manager.Focused ? "#2A4B49" : "#202C38"),
                ToolTip = title + (tile.Id == manager.Focused ? " · Focused" : "")
            };
            var id = tile.Id;
            button.Click += (_, _) => manager.Focus(id);
            WindowList.Children.Add(button);
        }
        DrawPreview();
    }

    private void DrawPreview()
    {
        if (Preview == null || Preview.ActualWidth <= 0) return;
        if (!Preview.Children.Contains(previewScreen)) Preview.Children.Add(previewScreen);
        previewIds.Clear();
        var w = Preview.ActualWidth;
        var bounds = manager.Viewport;
        var focused = manager.Focused;
        IReadOnlyDictionary<long, RibbonWM.Core.Rect> positions = manager.CurrentPositions;
        if (manager.Count == 0)
        {
            var sample = new Strip { Mode = manager.Layout, Gap = settings.Gap, DefaultFraction = settings.DefaultWidth };
            for (int i = 1; i <= 5; i++) sample.Insert(i);
            sample.Focus(3);
            bounds = new RibbonWM.Core.Rect(0, 0, 1000, 100);
            positions = sample.Layout(bounds);
            focused = sample.Focused;
        }
        var scale = (w * .72) / Math.Max(1, bounds.Width);
        var offset = w * .14;
        foreach (var (id, rect) in positions)
        {
            previewIds.Add(id);
            if (!previewTiles.TryGetValue(id, out var tile))
            {
                tile = new Border { Height = 62, CornerRadius = new CornerRadius(5), BorderThickness = new Thickness(1), RenderTransform = new TranslateTransform() };
                previewTiles.Add(id, tile);
                Canvas.SetTop(tile, 22);
                Preview.Children.Insert(Math.Max(0, Preview.Children.Count - 1), tile);
            }
            tile.Width = Math.Max(8, rect.Width * scale);
            tile.Background = id == focused ? previewActive : previewIdle;
            tile.BorderBrush = id == focused ? previewOutline : previewBorder;
            ((TranslateTransform)tile.RenderTransform).X = offset + (rect.X - bounds.X) * scale;
        }
        previewRemove.Clear();
        foreach (var id in previewTiles.Keys) if (!previewIds.Contains(id)) previewRemove.Add(id);
        foreach (var id in previewRemove) { Preview.Children.Remove(previewTiles[id]); previewTiles.Remove(id); }
        previewScreen.Width = w * .72;
        Canvas.SetLeft(previewScreen, w * .14); Canvas.SetTop(previewScreen, 11);
    }

    internal static SolidColorBrush Brush(string color)
    {
        var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(color));
        brush.Freeze();
        return brush;
    }
}
