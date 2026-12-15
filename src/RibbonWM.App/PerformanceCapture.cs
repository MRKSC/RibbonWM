using System.Diagnostics;

namespace RibbonWM.App;

internal sealed class PerformanceCapture
{
    private readonly List<double> intervals = new(2048);
    private readonly List<double> work = new(2048);
    private readonly List<double> queueDelays = new(2048);
    private readonly List<double> wakeDelays = new(2048);
    private readonly List<(double Gap, double Work, double Queue, double Wake)> slowFrames = new(32);
    private double? previous;
    private long allocations;
    private long moves;
    private long queries;
    private long regions;
    public void BeginAnimation() => previous = null;
    public void Record(double timestamp, double workMs, long allocated, bool initial, int moveCount, int queryCount, int regionCount,
        double queueDelayMs, double wakeDelayMs)
    {
        if (initial) return;
        if (previous is double last)
        {
            var gap = timestamp - last;
            intervals.Add(gap);
            if (gap > 100 && slowFrames.Count < 32) slowFrames.Add((gap, workMs, queueDelayMs, wakeDelayMs));
        }
        previous = timestamp;
        work.Add(workMs);
        queueDelays.Add(queueDelayMs);
        wakeDelays.Add(wakeDelayMs);
        allocations += allocated;
        moves += moveCount;
        queries += queryCount;
        regions += regionCount;
    }
    private static double Percentile(List<double> values, double percentile)
    {
        if (values.Count == 0) return 0;
        var sorted = values.Order().ToArray();
        return Math.Round(sorted[(int)Math.Ceiling((sorted.Length - 1) * percentile)], 3);
    }
    public object Report(double refreshHz) => new
    {
        frames = work.Count, intervals = intervals.Count,
        medianGapMs = Percentile(intervals, .5), p95GapMs = Percentile(intervals, .95),
        p99GapMs = Percentile(intervals, .99), maximumGapMs = Percentile(intervals, 1),
        gapsOverOneAndHalfRefreshPeriods = intervals.Count(t => t > 1500 / refreshHz),
        medianFrameWorkMs = Percentile(work, .5), p95FrameWorkMs = Percentile(work, .95),
        maximumFrameWorkMs = Percentile(work, 1),
        p95DispatcherQueueDelayMs = Percentile(queueDelays, .95),
        maximumDispatcherQueueDelayMs = Percentile(queueDelays, 1),
        maximumTimerWakeDelayMs = Percentile(wakeDelays, 1),
        gapsOver100Ms = slowFrames.Select(f => new { gapMs = f.Gap, frameWorkMs = f.Work, dispatcherQueueMs = f.Queue, timerWakeMs = f.Wake }).ToArray(),
        allocatedBytesPerFrame = work.Count == 0 ? 0 : allocations / work.Count,
        movesPerFrame = work.Count == 0 ? 0 : Math.Round((double)moves / work.Count, 2),
        boundsQueriesPerFrame = work.Count == 0 ? 0 : Math.Round((double)queries / work.Count, 2),
        regionChangesPerFrame = work.Count == 0 ? 0 : Math.Round((double)regions / work.Count, 2)
    };
}
