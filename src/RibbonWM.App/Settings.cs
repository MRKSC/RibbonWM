using System.Text.Json;
using System.Text.Json.Serialization;
using System.Globalization;
using RibbonWM.Core;

namespace RibbonWM.App;

internal sealed class Settings
{
    public int AnimationMs { get; set; } = 210;
    public int Gap { get; set; } = 14;
    public double DefaultWidth { get; set; } = .5;
    [JsonConverter(typeof(JsonStringEnumConverter<LayoutMode>))]
    public LayoutMode Layout { get; set; } = LayoutMode.SideBySide;
    public bool FreezeSlideOnly { get; set; }
    public string[] ExcludedProcesses { get; set; } = ["LockApp", "LogonUI", "SearchHost", "StartMenuExperienceHost", "ShellExperienceHost", "Taskmgr", "CredentialUIBroker", "consent"];
    public void Validate()
    {
        AnimationMs = Math.Clamp(AnimationMs, 0, 500);
        Gap = Math.Clamp(Gap, 0, 40);
        DefaultWidth = double.IsFinite(DefaultWidth) ? Math.Clamp(DefaultWidth, .33, 1) : .5;
        ExcludedProcesses ??= [];
        if (!Enum.IsDefined(Layout)) Layout = LayoutMode.SideBySide;
    }

    public static bool TryParseWidthPercent(string text, out double fraction)
    {
        var number = text.Trim();
        if (number.EndsWith('%')) number = number[..^1].Trim();
        number = number.Replace(',', '.');
        fraction = .5;
        if (!double.TryParse(number, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var percent)
            || !double.IsFinite(percent) || percent < 33 || percent > 100) return false;
        fraction = percent / 100;
        return true;
    }
    public static Settings Load(string path)
    {
        try
        {
            var settings = File.Exists(path) ? JsonSerializer.Deserialize<Settings>(File.ReadAllText(path)) ?? new() : new();
            settings.Validate();
            return settings;
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
        { Program.Log("Settings reset: " + ex.Message); return new(); }
    }
    public void Save(string path)
    {
        Validate();
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path + ".tmp", JsonSerializer.Serialize(this, Recovery.Json));
        File.Move(path + ".tmp", path, true);
    }
}
