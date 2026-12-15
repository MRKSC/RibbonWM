namespace RibbonWM.Core;

public readonly record struct Rect(double X, double Y, double Width, double Height)
{
    public double Right => X + Width;
    public double Bottom => Y + Height;
    public static Rect Lerp(Rect a, Rect b, double t) => new(
        a.X + (b.X - a.X) * t, a.Y + (b.Y - a.Y) * t,
        a.Width + (b.Width - a.Width) * t, a.Height + (b.Height - a.Height) * t);
}

public sealed class Tile(long id, double fraction)
{
    public long Id { get; } = id;
    public double Fraction { get; set; } = fraction;
}

public enum LayoutMode { SideBySide, Centered, SlideOnly }

/// <summary>Logical strip coordinates are independent of Windows and display scaling.</summary>
public sealed class Strip
{
    private readonly List<Tile> tiles = [];
    public IReadOnlyList<Tile> Tiles => tiles;
    public long? Focused { get; private set; }
    public double Camera { get; private set; }
    public double Gap { get; set; } = 14;
    public double DefaultFraction { get; set; } = .5;
    public LayoutMode Mode { get; set; }

    public void Insert(long id)
    {
        if (tiles.Any(t => t.Id == id)) return;
        var index = tiles.FindIndex(t => t.Id == Focused);
        tiles.Insert(index < 0 ? tiles.Count : index + 1, new Tile(id, DefaultFraction));
        Focused = id;
    }

    public void Remove(long id)
    {
        var index = tiles.FindIndex(t => t.Id == id);
        if (index < 0) return;
        tiles.RemoveAt(index);
        if (Focused == id) Focused = tiles.Count == 0 ? null : tiles[Math.Min(index, tiles.Count - 1)].Id;
    }

    public bool Focus(long id)
    {
        if (!tiles.Any(t => t.Id == id)) return false;
        Focused = id;
        return true;
    }

    public bool Step(int direction)
    {
        var index = tiles.FindIndex(t => t.Id == Focused);
        var next = Math.Clamp(index + Math.Sign(direction), 0, Math.Max(0, tiles.Count - 1));
        if (tiles.Count == 0 || index == next) return false;
        Focused = tiles[next].Id;
        return true;
    }

    public void Reorder(int direction)
    {
        var index = tiles.FindIndex(t => t.Id == Focused);
        if (index < 0) return;
        var next = Math.Clamp(index + Math.Sign(direction), 0, tiles.Count - 1);
        (tiles[index], tiles[next]) = (tiles[next], tiles[index]);
    }

    public void CycleWidth()
    {
        var tile = tiles.FirstOrDefault(t => t.Id == Focused);
        if (tile == null) return;
        tile.Fraction = tile.Fraction < .6 ? 2d / 3 : tile.Fraction < .9 ? 1 : .5;
    }

    public void PreservePosition(Rect viewport, long id, Rect position)
    {
        var current = Layout(viewport, revealFocus: false);
        if (current.TryGetValue(id, out var rect)) Camera += rect.X - position.X;
    }

    public Dictionary<long, Rect> Layout(Rect viewport, bool revealFocus = true)
    {
        if (viewport.Width <= 0 || viewport.Height <= 0) return [];
        if (tiles.Count == 0) { Camera = 0; return []; }
        var centered = Mode == LayoutMode.Centered;
        var main = tiles.FirstOrDefault(t => t.Id == Focused) ?? tiles[0];
        var mainWidth = Math.Clamp((viewport.Width - 2 * Gap) * main.Fraction,
            Math.Min(320, viewport.Width), viewport.Width);
        if (main.Fraction >= 1) mainWidth = viewport.Width;
        // Keep off-screen neighbors usable even when the main window fills the viewport.
        var sideWidth = Math.Max(Math.Min(240, viewport.Width), (viewport.Width - mainWidth - 2 * Gap) / 2);
        var logical = new Dictionary<long, Rect>();
        double x = 0;
        foreach (var tile in tiles)
        {
            // Two half-width columns fit exactly, including their gap. Never shrink on insert.
            var width = centered ? tile.Id == main.Id ? mainWidth : sideWidth :
                Math.Clamp((viewport.Width + Gap) * tile.Fraction - Gap,
                    Math.Min(320, viewport.Width), viewport.Width);
            logical[tile.Id] = new Rect(x, 0, width, viewport.Height);
            x += width + Gap;
        }
        var maximum = Math.Max(0, x - Gap - viewport.Width);
        if (Mode is LayoutMode.Centered or LayoutMode.SlideOnly)
        {
            // Deliberately allow space at either end so the main window never drifts off center.
            var selected = logical[main.Id];
            if (revealFocus) Camera = selected.X - (viewport.Width - selected.Width) / 2;
        }
        else
        {
            Camera = Math.Clamp(Camera, 0, maximum);
            if (revealFocus && Focused is long focused && logical.TryGetValue(focused, out var rect))
            {
                if (rect.X < Camera) Camera = rect.X;
                else if (rect.Right > Camera + viewport.Width) Camera = rect.Right - viewport.Width;
            }
            Camera = Math.Clamp(Camera, 0, maximum);
        }
        return logical.ToDictionary(p => p.Key, p => p.Value with
        {
            X = viewport.X + p.Value.X - Camera, Y = viewport.Y
        });
    }
}

/// <summary>Retargets from the current interpolated positions, never queues stale movements.</summary>
public sealed class Motion
{
    private Dictionary<long, Rect> from = [];
    private Dictionary<long, Rect> target = [];
    private double started;
    public double DurationMs { get; set; } = 210;
    public bool Active(double now) => target.Count > 0 && now - started < DurationMs;
    public IReadOnlyDictionary<long, Rect> Target => target;

    public Dictionary<long, Rect> Sample(double now)
    {
        var result = new Dictionary<long, Rect>(target.Count);
        SampleInto(result, now);
        return result;
    }

    public void SampleInto(Dictionary<long, Rect> destination, double now)
    {
        destination.Clear();
        var t = DurationMs <= 0 ? 1 : Math.Clamp((now - started) / DurationMs, 0, 1);
        var eased = 1 - Math.Pow(1 - t, 3);
        foreach (var (id, rect) in target)
            destination[id] = Rect.Lerp(from.GetValueOrDefault(id, rect), rect, eased);
    }

    public void Retarget(Dictionary<long, Rect> next, double now, IReadOnlyDictionary<long, Rect>? initial = null,
        IReadOnlyDictionary<long, Rect>? displayed = null, bool horizontalOnly = false)
    {
        var current = Sample(now);
        from = next.ToDictionary(p => p.Key, p => displayed != null && displayed.TryGetValue(p.Key, out var shown) ? shown :
            current.TryGetValue(p.Key, out var rect) ? rect :
            initial != null && initial.TryGetValue(p.Key, out var start) ? start : p.Value);
        target = new(next);
        if (horizontalOnly)
        {
            // Apply explicit size changes once. Every intermediate frame translates only X.
            foreach (var (id, rect) in target)
                from[id] = from[id] with { Y = rect.Y, Width = rect.Width, Height = rect.Height };
        }
        started = now;
    }

    public void Clear() { from.Clear(); target.Clear(); }
}
