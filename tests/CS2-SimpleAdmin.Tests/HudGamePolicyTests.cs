using CS2_SimpleAdmin.Hud.Game;

namespace CS2_SimpleAdmin.Tests;

public class HudGamePolicyTests
{
    [Fact]
    public void ApprovedEscalationAndSpecificRuleLimitsArePreserved()
    {
        Assert.Equal(new[] { 60, 1440, 10080, 43200, 0 }, HudRules.Durations);
        Assert.Equal(
            new[] { 10080, 43200, 0 },
            HudRules.Times(HudRules.Snapshot.Single(r => r.Id == "2.3"))
        );
        Assert.Equal(new[] { 60 }, HudRules.Times(HudRules.Snapshot.Single(r => r.Id == "3.12")));
        foreach (var id in new[] { "3.3", "3.4", "3.8", "3.9" })
            Assert.Equal(
                new[] { 0 },
                HudRules.Times(HudRules.Snapshot.First(r => r.Id == id && r.PermanentOnly))
            );
        Assert.All(HudRules.For("silence"), r => Assert.StartsWith("2.", r.Id));
    }

    [Theory]
    [InlineData("hello; css_addadmin x")]
    [InlineData("hello\ncss_rcon quit")]
    [InlineData("hello\rquit")]
    [InlineData("hello\" css_rcon quit")]
    [InlineData("hello\\")]
    public void ChatCannotBreakConsoleArgumentBoundaries(string input) =>
        Assert.Null(HudCommandText.Build("css_say", input));

    [Fact]
    public void PlayerSelectorsAndReasonStaySeparateArguments()
    {
        Assert.Equal(
            "css_ban \"#21\" \"60\" \"3.12 Лаггер\"",
            HudCommandText.Build("css_ban", "#21", "60", "3.12 Лаггер")
        );
        Assert.Null(HudCommandText.Build("css_say;quit", "x"));
    }

    [Fact]
    public void DurationsUseHumanLabelsIncludingPermanent()
    {
        Assert.Equal(
            new[] { "1 час", "1 день", "1 неделя", "1 месяц", "Навсегда" },
            HudRules.Durations.Select(HudRules.DurationLabel)
        );
        Assert.Equal("2 ч.", HudRules.DurationLabel(120));
    }

    [Fact]
    public async Task ActiveHudWarnsUseRealSqlAndExcludeOtherPlayersAndRemovedRows()
    {
        await using var db = await TestDatabases.CreateAsync("SQLite");
        await using var connection = await db.OpenAsync();
        const ulong steam = 76561198000000999;
        await Dapper.SqlMapper.ExecuteAsync(
            connection,
            db.Provider.GetAddWarnQuery(true),
            new
            {
                playerSteamid = steam,
                playerName = "HUD test",
                adminSteamid = 0,
                adminName = "Console",
                warnReason = "3.6 Грифинг",
                duration = 60,
                ends = DateTime.Now.AddHours(1),
                created = DateTime.Now,
                serverid = 2,
            }
        );
        await Dapper.SqlMapper.ExecuteAsync(
            connection,
            db.Provider.GetAddWarnQuery(true),
            new
            {
                playerSteamid = steam + 1,
                playerName = "Other",
                adminSteamid = 0,
                adminName = "Console",
                warnReason = "Other player",
                duration = 60,
                ends = DateTime.Now.AddHours(1),
                created = DateTime.Now,
                serverid = 1,
            }
        );
        var rows = (
            await Dapper.SqlMapper.QueryAsync<HudActiveWarn>(
                connection,
                db.Provider.GetPlayerWarnsQuery(true),
                new { PlayerSteamID = steam }
            )
        ).ToList();
        Assert.Single(rows);
        Assert.Equal("3.6 Грифинг", rows[0].Reason);
        Assert.NotNull(rows[0].Ends);
        await Dapper.SqlMapper.ExecuteAsync(
            connection,
            "UPDATE sa_warns SET status='EXPIRED' WHERE player_steamid=@steam",
            new { steam }
        );
        Assert.Empty(
            await Dapper.SqlMapper.QueryAsync<HudActiveWarn>(
                connection,
                db.Provider.GetPlayerWarnsQuery(true),
                new { PlayerSteamID = steam }
            )
        );
    }

    [Fact]
    public void LivePolicyConfirmationRejectsChangedSourceVersionDurationsAndRemovedActions()
    {
        var selected = new HudRule(
            "3.6",
            "Грифинг",
            "rule",
            RuleId: 42,
            PolicyType: "ban",
            ActionKey: "ban-grief",
            SourceHash: "hash",
            PolicyVersion: 2,
            AllowedDurations: [60, 1440]
        );
        var action = new global::CS2_SimpleAdmin.Hud.Site.HudSiteRuleAction(
            "ban-grief",
            "ban",
            "Грифинг",
            [60, 1440],
            "hash",
            2,
            true
        );
        var rule = new global::CS2_SimpleAdmin.Hud.Site.HudSiteRule(
            42,
            "Баны",
            "rule",
            "hash",
            [action],
            "3.6"
        );
        Assert.True(HudRules.MatchesPolicy(selected, rule));
        Assert.False(HudRules.MatchesPolicy(selected, rule with { SourceHash = "changed" }));
        Assert.False(HudRules.MatchesPolicy(selected, rule with { Number = "3.5" }));
        Assert.False(
            HudRules.MatchesPolicy(selected, rule with { Actions = [action with { Version = 3 }] })
        );
        Assert.False(
            HudRules.MatchesPolicy(
                selected,
                rule with
                {
                    Actions = [action with { Durations = [0] }],
                }
            )
        );
        Assert.False(
            HudRules.MatchesPolicy(
                selected,
                rule with
                {
                    Actions = [action with { Current = false }],
                }
            )
        );
        Assert.False(HudRules.MatchesPolicy(selected, rule with { Actions = [] }));
        Assert.False(HudRules.MatchesPolicy(selected, null));
    }

    [Fact]
    public void GroupPolicyAndFrozenCompositionExcludeMassModerationAndChangedSessions()
    {
        Assert.DoesNotContain("ban", GameHud.GroupCommands);
        Assert.DoesNotContain("kick", GameHud.GroupCommands);
        Assert.DoesNotContain("silence", GameHud.GroupCommands);
        Assert.DoesNotContain("warn", GameHud.GroupCommands);
        Assert.DoesNotContain("rename", GameHud.GroupCommands);
        Assert.True(GameHud.GroupIdentityMatches([11, 12], [11, 12]));
        Assert.False(GameHud.GroupIdentityMatches([11, 12], [11, 13]));
        Assert.False(GameHud.GroupIdentityMatches([11, 12], [11]));
        Assert.False(GameHud.GroupIdentityMatches([11, 12], [11, 12, 13]));
        Assert.False(GameHud.GroupArgumentValid("speed", ["NaN"]));
        Assert.False(GameHud.GroupArgumentValid("hp", ["bad"]));
        Assert.False(GameHud.GroupArgumentValid("give", ["invalid_weapon"]));
        Assert.Equal("Замутить на час", GameHud.PenaltyLabel("silence", 60));
        Assert.Equal("Забанить навсегда", GameHud.PenaltyLabel("ban", 0));
        Assert.Equal("Кикнуть", GameHud.PenaltyLabel("kick", 0));
    }

    [Fact]
    public async Task CardLatestBlockQueryIgnoresNewerWarnsAndOtherPlayers()
    {
        await using var db = await TestDatabases.CreateAsync("SQLite");
        await using var connection = await db.OpenAsync();
        const ulong steam = 76561198000000999;
        await Dapper.SqlMapper.ExecuteAsync(
            connection,
            db.Provider.GetAddBanQuery(),
            new
            {
                playerSteamid = steam,
                playerName = "HUD test",
                playerIp = "127.0.0.1",
                adminSteamid = 0,
                adminName = "Console",
                banReason = "old ban",
                duration = 60,
                ends = DateTime.Now.AddHours(1),
                created = DateTime.Now.AddDays(-2),
                serverid = 2,
            }
        );
        await Dapper.SqlMapper.ExecuteAsync(
            connection,
            db.Provider.GetAddMuteQuery(true),
            new
            {
                playerSteamid = steam,
                playerName = "HUD test",
                adminSteamid = 0,
                adminName = "Console",
                muteReason = "latest block",
                type = "SILENCE",
                duration = 1440,
                ends = DateTime.Now.AddDays(1),
                created = DateTime.Now.AddDays(-1),
                serverid = 1,
            }
        );
        await Dapper.SqlMapper.ExecuteAsync(
            connection,
            db.Provider.GetAddWarnQuery(true),
            new
            {
                playerSteamid = steam,
                playerName = "HUD test",
                adminSteamid = 0,
                adminName = "Console",
                warnReason = "newer warn",
                duration = 60,
                ends = DateTime.Now.AddHours(1),
                created = DateTime.Now,
                serverid = 1,
            }
        );
        var row =
            await Dapper.SqlMapper.QuerySingleAsync<global::CS2_SimpleAdmin.Models.PenaltyHistoryRow>(
                connection,
                GameHud.LatestBlockSql,
                new { PlayerSteamID = steam }
            );
        Assert.Equal("SILENCE", row.Type);
        Assert.Equal("latest block", row.Reason);
        Assert.Equal(1440, row.Duration);
        Assert.Null(
            await Dapper.SqlMapper.QuerySingleOrDefaultAsync<global::CS2_SimpleAdmin.Models.PenaltyHistoryRow>(
                connection,
                GameHud.LatestBlockSql,
                new { PlayerSteamID = steam + 1 }
            )
        );
    }
}
