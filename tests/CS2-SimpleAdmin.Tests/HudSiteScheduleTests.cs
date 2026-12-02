using CS2_SimpleAdmin.Hud.Site;

namespace CS2_SimpleAdmin.Tests;

public sealed class HudSiteScheduleTests
{
    [Fact]
    public void LiveReferenceScheduleMakesZeroRequestsWithoutRecipientsAndStartsForFirstInterest()
    {
        var now = DateTimeOffset.UtcNow;
        var schedule = new HudSiteSchedule(() => now);
        var calls = new List<string>();
        void Tick(params long[] recipients)
        {
            var plan = schedule.Plan(recipients);
            if (plan.Rules)
                calls.Add("rules.list");
            calls.AddRange(plan.Actors.Select(id => "stats.week:" + id));
        }
        Tick();
        now = now.AddHours(1);
        Tick();
        Assert.Empty(calls);
        Tick(17);
        Assert.Equal(new[] { "rules.list", "stats.week:17" }, calls);
        Tick(17);
        Assert.Equal(2, calls.Count);
        now = now.AddMinutes(1);
        Tick(17);
        Assert.Equal("stats.week:17", calls.Last());
        var previous = calls.Count;
        now = now.AddHours(1);
        Tick();
        Assert.Equal(previous, calls.Count);
        Tick(18);
        Assert.Equal(new[] { "rules.list", "stats.week:18" }, calls.TakeLast(2));
    }

    [Fact]
    public void RemovedOrMapReplacedRecipientNeverReceivesScheduledStats()
    {
        var now = DateTimeOffset.UtcNow;
        var schedule = new HudSiteSchedule(() => now);
        schedule.Plan([1, 2]);
        now = now.AddMinutes(1);
        Assert.Equal(new long[] { 2 }, schedule.Plan([2]).Actors);
        now = now.AddMinutes(10);
        var empty = schedule.Plan([]);
        Assert.False(empty.Rules);
        Assert.Empty(empty.Actors);
        Assert.Equal(new long[] { 3 }, schedule.Plan([3]).Actors);
    }
}
