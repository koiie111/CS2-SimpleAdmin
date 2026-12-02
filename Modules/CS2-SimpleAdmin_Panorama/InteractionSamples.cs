using System.Diagnostics;

namespace SimpleAdmin.Panorama;

// Only the game thread writes these samples. Sorting happens when css_sa_perf is requested.
internal sealed class InteractionSamples
{
    private readonly double[] microseconds = new double[1024];
    private long count,
        bytes;

    public void Add(long start, long allocatedBefore)
    {
        microseconds[count % microseconds.Length] = Stopwatch
            .GetElapsedTime(start)
            .TotalMicroseconds;
        bytes += GC.GetAllocatedBytesForCurrentThread() - allocatedBefore;
        count++;
    }

    public string Describe(string name)
    {
        var samples = microseconds
            .Take((int)Math.Min(count, microseconds.Length))
            .Order()
            .ToArray();
        double Percentile(double p) =>
            samples.Length == 0 ? 0 : samples[(int)Math.Ceiling(samples.Length * p) - 1];
        return $"hud {name}: calls={count} p95={Percentile(.95):F1}us p99={Percentile(.99):F1}us allocated={bytes}B";
    }

    public void Reset()
    {
        count = bytes = 0;
    }
}
