using System.Text.Json;
using CS2_SimpleAdmin.Hud.Site;

namespace CS2_SimpleAdmin.Tests;

public sealed class HudSiteHomeDataTests
{
    private static JsonElement Json(string value) => JsonDocument.Parse(value).RootElement.Clone();

    [Fact]
    public void AvailableChangesRefreshHomeEvenWhenWeekSummaryIsUnchanged()
    {
        var home = new HudSiteHomeData();
        Assert.True(
            home.ApplyStats(
                Json("{\"stats\":{\"available\":4,\"closed_week\":2,\"active_count\":1}}")
            )
        );
        var summary = home.WeekSummary;
        Assert.True(
            home.ApplyStats(
                Json("{\"stats\":{\"available\":0,\"closed_week\":2,\"active_count\":1}}")
            )
        );
        Assert.Equal(0, home.Available);
        Assert.Equal(summary, home.WeekSummary);
        Assert.False(
            home.ApplyStats(
                Json("{\"stats\":{\"available\":0,\"closed_week\":2,\"active_count\":1}}")
            )
        );
    }

    [Fact]
    public void EmptyAndMalformedResponsesNeverScheduleRefreshOrEraseData()
    {
        var home = new HudSiteHomeData();
        Assert.True(home.ApplyStats(Json("{\"stats\":{\"available\":7}}")));
        Assert.True(home.ApplyNotifications(Json("{\"unread\":3,\"chat_unread\":2}")));
        foreach (
            var body in new[]
            {
                "{}",
                "null",
                "{\"stats\":{}}",
                "{\"stats\":{\"available\":-1}}",
                "{\"unread\":null}",
            }
        )
        {
            Assert.False(home.ApplyStats(Json(body)));
            Assert.False(home.ApplyNotifications(Json(body)));
        }
        Assert.Equal(7, home.Available);
        Assert.Equal(3, home.Unread);
        Assert.Equal(2, home.ChatUnread);
    }

    [Fact]
    public void CounterOnlyResponseIsMeaningfulAndReadAcknowledgementClearsHeader()
    {
        var home = new HudSiteHomeData();
        var refreshes = 0;
        void Receive(string body)
        {
            if (home.ApplyNotifications(Json(body)))
                refreshes++;
        }
        Receive("{\"unread\":0,\"chat_unread\":0,\"notifications\":[]}");
        Assert.Equal(0, refreshes);
        Receive("{\"unread\":5,\"chat_unread\":1,\"notifications\":[]}");
        Assert.Equal(1, refreshes);
        Receive("{\"unread\":5,\"chat_unread\":1,\"notifications\":[]}");
        Assert.Equal(1, refreshes);
        Receive("{\"notifications\":[]}");
        Assert.Equal(1, refreshes);
        Receive("{\"unread\":0}");
        Assert.Equal(2, refreshes);
        Assert.Equal(0, home.Unread);
    }
}
