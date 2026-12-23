using System.Diagnostics;
using CS2_SimpleAdmin.Infrastructure;

namespace CS2_SimpleAdmin.Bench;

// Managed hot path only. No native calls, fake network I/O or forced GC.
internal static class ChatFloodBench
{
    private static readonly string[] Triggers = ["!", "/"];
    private static readonly string[] Lines = Enumerable.Range(0, 256).Select(i => "На точке А " + i).ToArray();
    private static readonly string[] Long = Lines.Select(s => new string('я', 180) + s).ToArray();

    public static void Run()
    {
        Console.WriteLine("players scenario attempts blocked notices p95_us p99_us batch_p99_us B/msg gc_pause_ms");
        foreach (int players in new[] { 1, 8, 32, 64 })
        foreach (string scenario in new[] { "disabled", "normal", "long", "command", "repeat", "paused" })
            Measure(players, scenario);
    }

    private static void Measure(int players, string scenario)
    {
        const int rounds = 2048;
        var guard = new ChatFlood();
        guard.Apply(new() { Enabled = scenario != "disabled" }, ["css_vip"]);
        long[] calls = new long[players * rounds], batches = new long[rounds];
        for (int pass = 0; pass <= 3; pass++)
        {
            guard.Clear();
            int blocked = 0, notices = 0;
            for (int i = 0; i < players; ++i)
            {
                for (int k = 0; k < (scenario == "paused" ? 3 : 1); k++)
                    guard.Check(i, (ulong)i + 1, false, "Б", 0, Triggers);
            }
            var pause = GC.GetTotalPauseDuration();
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int r = 0; r < rounds; ++r)
            {
                string text = scenario switch
                {
                    "long" => Long[r % Long.Length],
                    "command" => "!vip",
                    "repeat" => "Сюда!",
                    _ => Lines[r % Lines.Length]
                };
                long now = scenario switch { "normal" => r * 800L, "repeat" => r * 250L, _ => r };
                long batch = Stopwatch.GetTimestamp();
                for (int i = 0; i < players; ++i)
                {
                    long start = Stopwatch.GetTimestamp();
                    var d = guard.Check(i, (ulong)i + 1, (r & 1) != 0, text, now, Triggers);
                    calls[r * players + i] = Stopwatch.GetTimestamp() - start;
                    if (d.Blocked) ++blocked;
                    if (d.NoticeSeconds != 0) ++notices;
                }
                batches[r] = Stopwatch.GetTimestamp() - batch;
            }
            long bytes = GC.GetAllocatedBytesForCurrentThread() - before;
            double paused = (GC.GetTotalPauseDuration() - pause).TotalMilliseconds;
            if (pass == 0) continue;
            if (scenario == "paused" ? blocked != calls.Length || notices != 2 * players :
                scenario == "repeat" ? blocked == 0 || notices == 0 : blocked != 0 || notices != 0)
                throw new InvalidOperationException("Unexpected delivery counts: " + scenario);
            Array.Sort(calls);
            Array.Sort(batches);
            static double Us(long[] data, int p) => data[(data.Length * p + 99) / 100 - 1] * 1e6 / Stopwatch.Frequency;
            Console.WriteLine(FormattableString.Invariant(
                $"{players} {scenario} {calls.Length} {blocked} {notices} {Us(calls,95):F3} {Us(calls,99):F3} {Us(batches,99):F3} {(double)bytes / calls.Length:F1} {paused:F3}"));
        }
    }
}
