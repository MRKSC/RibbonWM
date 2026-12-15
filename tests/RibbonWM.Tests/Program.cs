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
Test("random insert/focus/reorder/remove sequences preserve layout invariants", () =>
{
    var rng = new Random(7103);
    var s = new Strip(); long id = 0;
    for (int step = 0; step < 5000; step++)
    {
        switch (rng.Next(6))
        {
            case 0: s.Insert(++id); break;
            case 1: s.Step(rng.Next(2) == 0 ? -1 : 1); break;
            case 2: s.Reorder(rng.Next(2) == 0 ? -1 : 1); break;
            case 3: s.CycleWidth(); break;
            case 4: if (s.Tiles.Count > 0) s.Remove(s.Tiles[rng.Next(s.Tiles.Count)].Id); break;
            case 5: if (s.Tiles.Count > 0) s.Focus(s.Tiles[rng.Next(s.Tiles.Count)].Id); break;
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

int failures = 0;
foreach (var (name, check) in checks)
{
    try { check(); Console.WriteLine("PASS " + name); }
    catch (Exception ex) { failures++; Console.Error.WriteLine("FAIL " + name + ": " + ex.Message); }
}
Console.WriteLine($"{checks.Count - failures}/{checks.Count} checks passed.");
return failures == 0 ? 0 : 1;
