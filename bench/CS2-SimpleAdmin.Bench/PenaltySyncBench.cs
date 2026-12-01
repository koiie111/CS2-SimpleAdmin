using System.Diagnostics;
using CS2_SimpleAdmin.Managers;
using CS2_SimpleAdminApi;

namespace CS2_SimpleAdmin.Bench;

internal static class PenaltySyncBench
{
    internal static void Run()
    {
        foreach (var size in new[] { 24, 64 })
        {
            Measure("clean", size, null, []);
            Measure("warn-only", size, PenaltyType.Warn, []);
            var mute = new PlayerPenaltyManager.DbPenalty(1, PenaltyType.Mute, DateTime.UnixEpoch, 0);
            Measure("active-mute", size, null, [mute]);
            Measure("remove-mute", size, PenaltyType.Mute, []);
        }
    }

    private static void Measure(string name, int size, PenaltyType? initial, PlayerPenaltyManager.DbPenalty[] rows)
    {
        const int rounds = 4_000;
        long allocated = 0;
        long ticks = 0;
        for (var round = -1_000; round < rounds; round++)
        {
            PlayerPenaltyManager.RemoveAllPenalties();
            if (initial is { } type)
                for (var slot = 0; slot < size; slot++)
                    PlayerPenaltyManager.AddPenalty(slot, type, DateTime.UnixEpoch, 0, 1, 1);

            var startBytes = GC.GetAllocatedBytesForCurrentThread();
            var start = Stopwatch.GetTimestamp();
            var releases = 0;
            for (var slot = 0; slot < size; slot++)
                if (PlayerPenaltyManager.ReconcileWithDatabase(slot, 2, rows))
                    releases++;

            var elapsed = Stopwatch.GetTimestamp() - start;
            if (round >= 0)
            {
                ticks += elapsed;
                allocated += GC.GetAllocatedBytesForCurrentThread() - startBytes;
            }

            if (releases != (name == "remove-mute" ? size : 0))
                throw new InvalidOperationException($"Unexpected voice releases in {name}: {releases}");
        }
        Console.WriteLine($"{name} {size} slots: {ticks * 1_000_000d / Stopwatch.Frequency / rounds:F2} us/pass, {allocated / rounds} B/pass");
    }
}
