using RibbonWM.Core;

var checks = new List<(string, Action)>();
var viewport = new Rect(16, 16, 1888, 1000);
void Test(string name, Action action) => checks.Add((name, action));
void Assert(bool condition, string message = "Assertion failed") { if (!condition) throw new Exception(message); }
bool Near(double a, double b) => Math.Abs(a - b) < .001;
Strip Five()
{
    var strip = new Strip();
    for (long i = 1; i <= 5; i++) strip.Insert(i);
    return strip;
}

Test("new windows enter beside focus without changing existing widths", () =>
{
    var s = Five();
    var before = s.Layout(viewport);
    s.Focus(2); s.Insert(6);
    var after = s.Layout(viewport);
    Assert(s.Tiles.Select(t => t.Id).SequenceEqual(new long[] { 1, 2, 6, 3, 4, 5 }));
    Assert(before.All(p => Near(p.Value.Width, after[p.Key].Width)));
});
Test("two half-width windows fit exactly including gap", () =>
{
    var s = new Strip(); s.Insert(1); s.Insert(2);
    var p = s.Layout(viewport);
    Assert(Near(p[1].X, viewport.X)); Assert(Near(p[2].Right, viewport.Right));
    Assert(Near(p[2].X - p[1].Right, s.Gap));
});
Test("new windows never squeeze the previous columns", () =>
{
    var s = new Strip(); s.Insert(1);
    var width = s.Layout(viewport)[1].Width;
    for (int i = 2; i < 100; i++) s.Insert(i);
    Assert(Near(s.Layout(viewport)[1].Width, width));
});
Test("focus reveals the entire window at either edge", () =>
{
    var s = Five();
    foreach (var id in new long[] { 5, 1, 3, 2, 4 })
    {
        s.Focus(id); var r = s.Layout(viewport)[id];
        Assert(r.X >= viewport.X - .001 && r.Right <= viewport.Right + .001);
    }
});
Test("visible focus does not move the camera unnecessarily", () =>
{
    var s = Five(); s.Focus(1); s.Layout(viewport); var camera = s.Camera;
    s.Focus(2); s.Layout(viewport); Assert(Near(camera, s.Camera));
});
Test("navigation stops at strip ends without wrapping", () =>
{
    var s = Five(); Assert(!s.Step(1)); s.Focus(1); Assert(!s.Step(-1)); Assert(s.Focused == 1);
});
Test("removing focus selects the right neighbor, or left at the end", () =>
{
    var s = Five(); s.Focus(3); s.Remove(3); Assert(s.Focused == 4);
    s.Focus(5); s.Remove(5); Assert(s.Focused == 4);
});
Test("removing a different window preserves focus", () =>
{
    var s = Five(); s.Focus(3); s.Remove(2); Assert(s.Focused == 3);
});
Test("duplicate admission and unknown removal are harmless", () =>
{
    var s = Five(); s.Insert(1); s.Remove(12345); Assert(s.Tiles.Count == 5 && s.Focused == 5);
});
Test("reordering preserves identity and focus", () =>
{
    var s = Five(); s.Focus(3); s.Reorder(-1);
    Assert(s.Tiles.Select(t => t.Id).SequenceEqual(new long[] { 1, 3, 2, 4, 5 })); Assert(s.Focused == 3);
});
Test("width presets cycle half, two thirds, full, half", () =>
{
    var s = new Strip(); s.Insert(1);
    s.CycleWidth(); Assert(Near(s.Tiles[0].Fraction, 2d / 3));
    s.CycleWidth(); Assert(Near(s.Layout(viewport)[1].Width, viewport.Width));
    s.CycleWidth(); Assert(Near(s.Tiles[0].Fraction, .5));
});
Test("empty strip clears its camera and focus", () =>
{
    var s = Five(); s.Layout(viewport);
    foreach (var t in s.Tiles.ToArray()) s.Remove(t.Id);
    Assert(s.Layout(viewport).Count == 0 && s.Focused == null && s.Camera == 0);
    Assert(!s.Step(1)); s.CycleWidth(); s.Reorder(1);
});
Test("viewport size and negative desktop origins are supported", () =>
{
    var s = Five();
    foreach (var v in new[] { new Rect(-1900, -200, 1800, 900), new Rect(0, 0, 240, 300), viewport })
    {
        var r = s.Layout(v)[s.Focused!.Value];
        Assert(r.X >= v.X - .001 && r.Right <= v.Right + .001);
        Assert(r.Height == v.Height);
    }
});
Test("animation exposes intermediate positions and settles exactly", () =>
{
    var m = new Motion { DurationMs = 200 };
    m.Retarget(new() { [1] = new(100, 0, 500, 500) }, 0, new Dictionary<long, Rect> { [1] = new(0, 0, 500, 500) });
    Assert(Near(m.Sample(0)[1].X, 0));
    Assert(m.Sample(100)[1].X > 0 && m.Sample(100)[1].X < 100);
    Assert(m.Sample(200)[1].X == 100 && !m.Active(200));
});
Test("rapid direction changes retarget continuously without a jump", () =>
{
    var m = new Motion { DurationMs = 200 };
    m.Retarget(new() { [1] = new(100, 0, 500, 500) }, 0, new Dictionary<long, Rect> { [1] = new(0, 0, 500, 500) });
    var current = m.Sample(70)[1];
    m.Retarget(new() { [1] = new(-100, 0, 500, 500) }, 70);
    Assert(m.Sample(70)[1] == current);
    Assert(m.Sample(90)[1].X < current.X);
    Assert(m.Sample(270)[1].X == -100);
});
Test("removed windows leave animation immediately", () =>
{
    var m = new Motion(); m.Retarget(new() { [1] = viewport, [2] = viewport }, 0);
    m.Retarget(new() { [2] = viewport }, 20); Assert(!m.Sample(20).ContainsKey(1));
});
Test("commands between display frames start from the last displayed position", () =>
{
    var m = new Motion { DurationMs = 200 };
    m.Retarget(new() { [1] = new(100, 0, 500, 500) }, 0, new Dictionary<long, Rect> { [1] = new(0, 0, 500, 500) });
    var shown = m.Sample(50);
    m.Retarget(new() { [1] = new(-100, 0, 500, 500) }, 70, displayed: shown);
    Assert(m.Sample(70)[1] == shown[1]);
    Assert(m.Sample(270)[1].X == -100);
});
Test("zero duration is an instant transition", () =>
{
    var m = new Motion { DurationMs = 0 };
    m.Retarget(new() { [1] = viewport }, 5);
    Assert(m.Sample(5)[1] == viewport && !m.Active(5));
});
Test("centered main shows a wide selected window and two complete side windows", () =>
{
    var s = Five(); s.Mode = LayoutMode.Centered; s.Focus(3);
    var p = s.Layout(viewport);
    Assert(Near(p[3].X + p[3].Width / 2, viewport.X + viewport.Width / 2));
    Assert(Near(p[3].Width, 2 * p[2].Width) && Near(p[2].Width, p[4].Width));
    Assert(Near(p[2].X, viewport.X) && Near(p[4].Right, viewport.Right));
    Assert(p[1].Right < viewport.X && p[5].X > viewport.Right);
});
Test("centered navigation makes each selected window the wide main, including strip ends", () =>
{
    var s = Five(); s.Mode = LayoutMode.Centered;
    foreach (var id in new long[] { 1, 2, 3, 4, 5, 3, 1 })
    {
        s.Focus(id); var p = s.Layout(viewport);
        Assert(Near(p[id].X + p[id].Width / 2, viewport.X + viewport.Width / 2));
        Assert(p.Where(pair => pair.Key != id).All(pair => pair.Value.Width < p[id].Width));
    }
});
Test("switching layouts preserves order and each window's preferred width", () =>
{
    var s = Five(); s.Focus(2); s.CycleWidth();
    var initial = s.Layout(viewport);
    var order = s.Tiles.Select(t => t.Id).ToArray();
    s.Mode = LayoutMode.Centered; s.Layout(viewport); s.Focus(4); s.Layout(viewport);
    s.Mode = LayoutMode.SideBySide; var restored = s.Layout(viewport);
    Assert(order.SequenceEqual(s.Tiles.Select(t => t.Id)));
    Assert(initial.All(p => Near(p.Value.Width, restored[p.Key].Width)));
});
Test("centered main stays centered when widened and can fill the screen", () =>
{
    var s = Five(); s.Mode = LayoutMode.Centered; s.Focus(3);
    s.CycleWidth(); var wide = s.Layout(viewport);
    Assert(Near(wide[3].X + wide[3].Width / 2, viewport.X + viewport.Width / 2));
    s.CycleWidth(); var full = s.Layout(viewport);
    Assert(Near(full[3].X, viewport.X) && Near(full[3].Width, viewport.Width));
    Assert(full[2].Right < viewport.X && full[4].X > viewport.Right);
});
Test("centered empty, single-window, and small or negative-origin viewports stay valid", () =>
{
    var s = new Strip { Mode = LayoutMode.Centered };
    Assert(s.Layout(viewport).Count == 0 && s.Camera == 0);
    s.Insert(1);
    foreach (var v in new[] { viewport, new Rect(-1900, -200, 1800, 900), new Rect(0, 0, 240, 300) })
    {
        var r = s.Layout(v)[1];
        Assert(Near(r.X + r.Width / 2, v.X + v.Width / 2));
        Assert(r.X >= v.X - .001 && r.Right <= v.Right + .001);
    }
    s.Remove(1); Assert(s.Layout(viewport).Count == 0 && s.Camera == 0);
});
Test("opening and closing windows in centered mode selects and centers the correct neighbor", () =>
{
    var s = Five(); s.Mode = LayoutMode.Centered; s.Focus(3); s.Insert(6);
    Assert(s.Tiles.Select(t => t.Id).SequenceEqual(new long[] { 1, 2, 3, 6, 4, 5 }));
    Assert(s.Focused == 6);
    var added = s.Layout(viewport)[6];
    Assert(Near(added.X + added.Width / 2, viewport.X + viewport.Width / 2));
    s.Remove(6); Assert(s.Focused == 4);
    var neighbor = s.Layout(viewport)[4];
    Assert(Near(neighbor.X + neighbor.Width / 2, viewport.X + viewport.Width / 2));
});
Test("a layout switch during animation starts from the displayed geometry", () =>
{
    var s = Five(); s.Focus(3);
    var motion = new Motion(); motion.Retarget(s.Layout(viewport), 0);
    var shown = motion.Sample(300);
    s.Mode = LayoutMode.Centered; var target = s.Layout(viewport);
    motion.Retarget(target, 300, displayed: shown);
    Assert(shown.All(p => motion.Sample(300)[p.Key] == p.Value));
    Assert(target.All(p => motion.Sample(600)[p.Key] == p.Value));
});
Test("slide only centers focus while translating every window by the same amount", () =>
{
    var s = Five(); s.Mode = LayoutMode.SlideOnly; s.Focus(2); s.CycleWidth();
    var before = s.Layout(viewport);
    foreach (var id in new long[] { 1, 3, 5, 2, 4 })
    {
        s.Focus(id); var after = s.Layout(viewport);
        var shift = after[id].X - before[id].X;
        Assert(Near(after[id].X + after[id].Width / 2, viewport.X + viewport.Width / 2));
        foreach (var tile in s.Tiles)
        {
            var a = before[tile.Id]; var b = after[tile.Id];
            Assert(Near(b.X - a.X, shift));
            Assert(a.Width == b.Width && a.Height == b.Height && a.Y == b.Y);
        }
        before = after;
    }
});
Test("slide only opening, closing, and reordering preserve existing window sizes", () =>
{
    var s = Five(); s.Mode = LayoutMode.SlideOnly; s.Focus(3);
    var before = s.Layout(viewport);
    s.Insert(6); s.Reorder(-1); s.Remove(2); var after = s.Layout(viewport);
    Assert(before.Where(p => p.Key != 2).All(p => after[p.Key].Width == p.Value.Width && after[p.Key].Height == p.Value.Height));
});
Test("horizontal-only animation keeps all dimensions and vertical positions constant", () =>
{
    var s = Five(); s.Mode = LayoutMode.SlideOnly; s.Focus(2);
    var before = s.Layout(viewport); s.Focus(4); var after = s.Layout(viewport);
    var m = new Motion(); m.Retarget(after, 0, displayed: before, horizontalOnly: true);
    foreach (var time in new double[] { 0, 17, 45, 80, 120, 210, 300 })
        foreach (var (id, rect) in m.Sample(time))
            Assert(rect.Width == before[id].Width && rect.Height == before[id].Height && rect.Y == before[id].Y);
    Assert(m.Sample(80)[2].X != before[2].X && m.Sample(80)[2].X != after[2].X);
});
Test("explicit size changes in slide only are applied once without resize animation", () =>
{
    var m = new Motion();
    var old = new Rect(30, 50, 500, 700); var next = new Rect(300, 16, 800, 900);
    m.Retarget(new() { [1] = next }, 10, displayed: new Dictionary<long, Rect> { [1] = old }, horizontalOnly: true);
    Assert(m.Sample(10)[1].X == old.X);
    foreach (var time in new double[] { 10, 40, 100, 220 })
    {
        var r = m.Sample(time)[1]; Assert(r.Width == next.Width && r.Height == next.Height && r.Y == next.Y);
    }
    var shown = m.Sample(80);
    m.Retarget(new() { [1] = next with { X = -300 } }, 80, displayed: shown, horizontalOnly: true);
    Assert(m.Sample(80)[1] == shown[1]);
});
Test("random operations and all three layouts preserve focus, identity, and gaps", () =>
{
    var rng = new Random(7103);
    var s = new Strip(); long id = 0;
    for (int step = 0; step < 5000; step++)
    {
        switch (rng.Next(7))
        {
            case 0: s.Insert(++id); break;
            case 1: s.Step(rng.Next(2) == 0 ? -1 : 1); break;
            case 2: s.Reorder(rng.Next(2) == 0 ? -1 : 1); break;
            case 3: s.CycleWidth(); break;
            case 4: if (s.Tiles.Count > 0) s.Remove(s.Tiles[rng.Next(s.Tiles.Count)].Id); break;
            case 5: if (s.Tiles.Count > 0) s.Focus(s.Tiles[rng.Next(s.Tiles.Count)].Id); break;
            case 6: s.Mode = (LayoutMode)rng.Next(3); break;
        }
        var p = s.Layout(viewport);
        Assert(s.Tiles.Select(t => t.Id).Distinct().Count() == s.Tiles.Count);
        if (s.Focused is long focused)
        {
            var r = p[focused]; Assert(r.X >= viewport.X - .001 && r.Right <= viewport.Right + .001);
        }
        for (int i = 1; i < s.Tiles.Count; i++)
            Assert(Near(p[s.Tiles[i].Id].X - p[s.Tiles[i - 1].Id].Right, s.Gap));
    }
});

Test("custom default widths from 33 through 100 percent work in all layouts", () =>
{
    var area = new Rect(0, 0, 1000, 800);
    foreach (var mode in Enum.GetValues<LayoutMode>())
    foreach (var fraction in new[] { .33, .475, .81, 1d })
    {
        var s = new Strip { Mode = mode, DefaultFraction = fraction, Gap = 0 };
        s.Insert(1); s.Insert(2); s.Insert(3);
        Assert(s.Tiles.All(t => t.Fraction == fraction));
        s.Focus(2); var r = s.Layout(area)[2];
        Assert(Near(r.Width, area.Width * fraction));
    }
});

Test("focus can change in slide only while the camera and every window stay in place", () =>
{
    var s = Five(); s.Mode = LayoutMode.SlideOnly; s.Focus(3);
    var before = s.Layout(viewport); var camera = s.Camera;
    s.Focus(2); var after = s.Layout(viewport, revealFocus: false);
    Assert(s.Focused == 2 && s.Camera == camera);
    Assert(before.All(p => p.Value == after[p.Key]));
    var centered = s.Layout(viewport);
    Assert(Near(centered[2].X + centered[2].Width / 2, viewport.X + viewport.Width / 2));
});
Test("freezing an interrupted slide preserves the displayed position until explicit navigation", () =>
{
    var s = Five(); s.Mode = LayoutMode.SlideOnly; s.Focus(2);
    var start = s.Layout(viewport); s.Focus(3);
    var motion = new Motion(); motion.Retarget(s.Layout(viewport), 0, displayed: start, horizontalOnly: true);
    var shown = motion.Sample(70);
    s.Focus(2); s.PreservePosition(viewport, 2, shown[2]);
    var held = s.Layout(viewport, revealFocus: false);
    Assert(shown.All(p => Near(p.Value.X, held[p.Key].X)));
    s.Step(1); var moved = s.Layout(viewport);
    Assert(Near(moved[3].X + moved[3].Width / 2, viewport.X + viewport.Width / 2));
});
Test("reused animation buffers match fresh samples and remove departed windows", () =>
{
    var m = new Motion();
    var buffer = new Dictionary<long, Rect>();
    m.Retarget(new() { [1] = viewport, [2] = viewport with { X = 100 } }, 0);
    m.SampleInto(buffer, 70);
    Assert(m.Sample(70).All(p => buffer[p.Key] == p.Value));
    m.Retarget(new() { [2] = viewport with { X = -50 } }, 70, displayed: buffer);
    m.SampleInto(buffer, 100);
    Assert(buffer.Count == 1 && buffer[2] == m.Sample(100)[2]);
});

int failures = 0;
foreach (var (name, check) in checks)
{
    try { check(); Console.WriteLine("PASS " + name); }
    catch (Exception ex) { failures++; Console.Error.WriteLine("FAIL " + name + ": " + ex.Message); }
}
Console.WriteLine($"{checks.Count - failures}/{checks.Count} checks passed.");
return failures == 0 ? 0 : 1;
