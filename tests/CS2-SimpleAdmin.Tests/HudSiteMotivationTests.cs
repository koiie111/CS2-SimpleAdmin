using System.Text.Json;
using CS2_SimpleAdmin.Hud.Site;

namespace CS2_SimpleAdmin.Tests;

public sealed class HudSiteMotivationTests
{
    private static JsonElement Stats(string motivation) =>
        JsonDocument.Parse("{\"stats\":{\"motivation\":" + motivation + "}}").RootElement.Clone();

    private static string Goal(bool done = false, string quality = "{\"eligible\":true}") =>
        "{\"enabled\":true,\"has_goals\":true,\"week\":"
        + (done ? "50" : "12")
        + ",\"target\":50,\"remaining\":"
        + (done ? "0" : "38")
        + ",\"completed_all\":"
        + (done ? "true" : "false")
        + ",\"reward_amount\":250,\"reward_label\":\"\",\"quality\":"
        + quality
        + "}";

    [Fact]
    public void NextGoalUsesWebsiteRemainingAndRewardWithoutDuplicatingMath()
    {
        var home = new HudSiteHomeData();
        Assert.True(home.ApplyStats(Stats(Goal().Replace("\"remaining\":38", "\"remaining\":37"))));
        Assert.Contains("12/50", home.WeekSummary);
        Assert.Contains("ещё 37", home.WeekSummary);
        Assert.Contains("+250 ₽", home.WeekSummary);
        Assert.Contains("Допуск по качеству: да", home.WeekSummary);
    }

    [Fact]
    public void QualityChangeRefreshesSummaryWithoutChangingProgress()
    {
        var home = new HudSiteHomeData();
        home.ApplyStats(Stats(Goal()));
        Assert.True(
            home.ApplyStats(
                Stats(
                    Goal(
                        quality: "{\"eligible\":false,\"reason\":\"not_enough_reviews\",\"verified\":1,\"min_verified\":3}"
                    )
                )
            )
        );
        Assert.Contains("проверено 1/3", home.WeekSummary);
        Assert.True(
            home.ApplyStats(
                Stats(
                    Goal(
                        quality: "{\"eligible\":false,\"reason\":\"quality_below_threshold\",\"score\":80,\"threshold\":90}"
                    )
                )
            )
        );
        Assert.Contains("QS 80% / 90%", home.WeekSummary);
    }

    [Fact]
    public void MaximumAndNoConfiguredGoalsAreDifferentStates()
    {
        var home = new HudSiteHomeData();
        home.ApplyStats(Stats(Goal(true)));
        Assert.Contains("Все цели выполнены (50/50)", home.WeekSummary);
        Assert.DoesNotContain("ещё", home.WeekSummary);
        Assert.True(
            home.ApplyStats(Stats("{\"enabled\":true,\"has_goals\":false,\"completed_all\":true}"))
        );
        Assert.Equal("Цели недели не настроены", home.WeekSummary);
        Assert.True(home.ApplyStats(Stats("{\"enabled\":false}")));
        Assert.Equal("Недельные цели отключены", home.WeekSummary);
    }

    [Fact]
    public void EmptyOrUnchangedMotivationDoesNotEraseSummaryOrScheduleRefresh()
    {
        var home = new HudSiteHomeData();
        home.ApplyStats(Stats(Goal()));
        var summary = home.WeekSummary;
        Assert.False(home.ApplyStats(Stats(Goal())));
        Assert.False(home.ApplyStats(Stats("{}")));
        Assert.Equal(summary, home.WeekSummary);
    }
}
