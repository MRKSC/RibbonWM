using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

namespace RibbonWM.App;

internal sealed class SampleWindow : Window
{
    public SampleWindow(int index, int parentPid)
    {
        var names = new[] { "Notes", "Browser", "Editor", "Terminal", "Music" };
        var colors = new[] { "#72DBC5", "#88B9F0", "#D0AAF2", "#E8C084", "#F096AE" };
        var i = Math.Clamp(index - 1, 0, 4);
        Title = "Ribbon sample · " + names[i];
        Width = 580; Height = 580; MinWidth = 240; MinHeight = 200;
        Left = 80 + i * 70; Top = 90 + i * 25;
        Background = MainWindow.Brush("#151D27"); Foreground = MainWindow.Brush("#E5ECF1");
        FontFamily = new FontFamily("Segoe UI");
        var root = new Grid { Margin = new Thickness(32) };
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        var header = new StackPanel();
        header.Children.Add(new TextBlock { Text = $"0{index} / SAMPLE WINDOW", Foreground = MainWindow.Brush(colors[i]), FontSize = 12 });
        header.Children.Add(new TextBlock { Text = names[i], FontWeight = FontWeights.SemiBold, FontSize = 42, Margin = new Thickness(0, 12, 0, 8) });
        header.Children.Add(new TextBlock { Text = "Real windows. Room to move.", Foreground = MainWindow.Brush("#99A9B7"), FontSize = 16 });
        root.Children.Add(header);
        var content = new TextBox
        {
            Text = i switch
            {
                0 => "A little more room.\n\nUse Ctrl + Alt + ← / → to move along the strip.\n\nOpen more windows without shrinking your work.",
                1 => "Explore your horizontal workspace.\n\nEach window keeps its width.\nThe viewport follows your focus.",
                2 => "// Stable order. Interruptible motion.\n\nconst workspace = {\n  layout: 'scrolling',\n  width: '50%',\n  animation: '210ms ease-out'\n};",
                3 => "$ ribbon focus right\n\n→ Focus moves. The strip follows.\n\n$ ribbon width\n\n→ 50% / 66% / 100%",
                _ => "Now playing\n\nA quieter desktop\n\n01 ━━━━━━━━━━━━ 05\n\nTry changing direction while the strip is moving."
            },
            AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, BorderThickness = new Thickness(0),
            Background = Brushes.Transparent, Foreground = MainWindow.Brush(colors[i]), FontSize = 16,
            FontFamily = new FontFamily(i == 2 || i == 3 ? "Cascadia Mono" : "Segoe UI"),
            Margin = new Thickness(0, 36, 0, 16), VerticalScrollBarVisibility = ScrollBarVisibility.Auto
        };
        Grid.SetRow(content, 1); root.Children.Add(content);
        var footer = new TextBlock { Text = "Ctrl + Alt + W   Change width     ·     Ctrl + Alt + Esc   Restore", TextWrapping = TextWrapping.Wrap,
            FontSize = 11, Foreground = MainWindow.Brush("#99A9B7") };
        Grid.SetRow(footer, 2); root.Children.Add(footer);
        Content = root;
        var parentTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
        parentTimer.Tick += (_, _) =>
        {
            try { using var parent = Process.GetProcessById(parentPid); if (parent.HasExited) Close(); }
            catch (ArgumentException) { Close(); }
        };
        parentTimer.Start();
        Closed += (_, _) => parentTimer.Stop();
    }
}
