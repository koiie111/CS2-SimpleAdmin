using CS2_SimpleAdmin.Hud.Game;
using CS2_SimpleAdmin.Hud.Site;
using System.Text.Json;

namespace CS2_SimpleAdmin.Tests;

public class HudGamePolicyTests
{
    [Theory]
    [InlineData(0, 60)]
    [InlineData(1, 1440)]
    [InlineData(2, 10080)]
    [InlineData(3, 43200)]
    [InlineData(4, 0)]
    [InlineData(20, 0)]
    public void RecommendedDurationEscalatesWithPriorViolations(int previous, int expected)
    {
        Assert.Equal(expected, HudRules.RecommendedDuration(new HudRule("2.2", "", ""), previous));
    }

    [Fact]
    public void RecommendedDurationHonorsRuleLimitsAndUnavailableHistory()
    {
        Assert.Equal(10080, HudRules.RecommendedDuration(
            new HudRule("2.3", "", "", AllowedDurations: [0, 43200, 10080]), 0));
        Assert.Equal(0, HudRules.RecommendedDuration(
            new HudRule("3.3", "", "", PermanentOnly: true), null));
        Assert.Equal(60, HudRules.RecommendedDuration(
            new HudRule("3.12", "", "", Maximum: 60), 10));
        Assert.Null(HudRules.RecommendedDuration(new HudRule("2.2", "", ""), null));
    }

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
    public void SitePolicySurvivesFailedRefreshAndAnEmptyRevisionWithdrawsItsSanctions()
    {
        using var online = JsonDocument.Parse("""
            {"rules":[{"id":42,"number":"3.6","section":"Баны","text":"Правило","source_hash":"hash",
              "actions":[{"type":"ban","key":"ban-grief","label":"Грифинг","durations":[60],
                          "hash":"hash","version":2,"current":true}]}]}
            """);
        using var invalid = JsonDocument.Parse("""{"rules":null}""");
        using var empty = JsonDocument.Parse("""{"rules":[]}""");
        try
        {
            var offline = HudRules.For("ban").First();
            SiteHud.StoreRules(online.RootElement);
            var selected = Assert.Single(HudRules.For("ban"));
            Assert.Equal(42, selected.RuleId);
            Assert.False(HudRules.IsCurrent(offline));

            Assert.Throws<InvalidOperationException>(() => SiteHud.StoreRules(invalid.RootElement));
            Assert.True(HudRules.IsCurrent(selected));
            Assert.Equal(new[] { 60 }, HudRules.Times(Assert.Single(HudRules.For("ban"))));

            SiteHud.StoreRules(empty.RootElement);
            Assert.Empty(HudRules.For("ban"));
            Assert.False(HudRules.IsCurrent(selected));
            Assert.False(HudRules.IsCurrent(offline));
        }
        finally
        {
            SiteHud.Shutdown();
        }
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

    [Fact]
    public void PlayerListUsesNamedTeamsAndReadableInitialsFallback()
    {
        Assert.Equal("Защита", GameHud.TeamLabel(3));
        Assert.Equal("Атака", GameHud.TeamLabel(2));
        Assert.Equal("Наблюдатель", GameHud.TeamLabel(1));
        Assert.Equal("ВП", GameHud.PlayerInitials("Вася Пупкин"));
        Assert.Equal("NO", GameHud.PlayerInitials("Nord"));
        Assert.Equal("?", GameHud.PlayerInitials("!!!"));
    }

    [Theory]
    [InlineData("say \"hello world\"")]
    [InlineData("mp_teamname_1 \"Команда с пробелами\"")]
    [InlineData("status")]
    [InlineData("say   \"spaces  stay here\"")]
    public void RconPreservesTheExactArgStringExecutedByExistingHandler(string command)
    {
        var line = HudRconText.Build("css_rcon", command);
        Assert.Equal("css_rcon " + command, line);
        // CommandInfo.ArgString is the argument tail of the dispatched command.
        Assert.Equal(command, line!["css_rcon ".Length..]);
    }

    [Theory]
    [InlineData("say \"ok\";css_ban @all 0")]
    [InlineData("say \"ok\"\ncss_rcon quit")]
    [InlineData("status\rcss_rcon quit")]
    [InlineData("say \"unclosed")]
    [InlineData("say \"escaped\\\" quote\"")]
    [InlineData("status\u2028css_rcon quit")]
    public void RconRejectsCommandChainsLineSeparatorsAndAmbiguousQuoting(string command) =>
        Assert.Null(HudRconText.Build("css_rcon", command));

    [Fact]
    public void ReleaseKeepsExactSteamIdAndOptionalReasonAsOneArgument()
    {
        const ulong steam = 76561198000000999;
        Assert.Equal(new[] { steam.ToString() }, GameHud.ReleaseArguments(steam, null));
        Assert.Equal(new[] { steam.ToString() }, GameHud.ReleaseArguments(steam, "   "));
        Assert.Equal(
            new[] { steam.ToString(), "Ошибка администратора" },
            GameHud.ReleaseArguments(steam, " Ошибка администратора ")
        );
        Assert.Equal(
            "css_unban \"76561198000000999\" \"Ошибка администратора\"",
            HudCommandText.Build(
                "css_unban",
                GameHud.ReleaseArguments(steam, "Ошибка администратора")
            )
        );
        Assert.Null(
            HudCommandText.Build(
                "css_unsilence",
                GameHud.ReleaseArguments(steam, "reason;css_ban @all 0")
            )
        );
    }

    [Theory]
    [InlineData(0, "")]
    [InlineData(1, "1 мут")]
    [InlineData(2, "2 мута")]
    [InlineData(5, "5 мутов")]
    [InlineData(11, "11 мутов")]
    [InlineData(21, "21 мут")]
    public void CardOmitsZeroGroupsAndDeclinesNonzeroSanctions(int count, string expected) =>
        Assert.Equal(expected, HudSanctionText.Summary(new() { TotalSilences = count }));

    [Fact]
    public void CardSummaryContainsOnlyNonzeroGroupsInApprovedOrder()
    {
        Assert.Equal(
            "2 мута · 1 бан",
            HudSanctionText.Summary(
                new()
                {
                    TotalMutes = 1,
                    TotalSilences = 1,
                    TotalBans = 1,
                }
            )
        );
        Assert.Equal(
            "2 бана · 5 предупреждений",
            HudSanctionText.Summary(new() { TotalBans = 2, TotalWarns = 5 })
        );
        Assert.Equal(
            "11 банов · 1 предупреждение",
            HudSanctionText.Summary(new() { TotalBans = 11, TotalWarns = 1 })
        );
        Assert.Equal("", HudSanctionText.Summary(new()));
    }

    [Fact]
    public async Task CardSqlCountsOneSilenceExactlyOnceAfterPlayerJoined()
    {
        await using var db = await TestDatabases.CreateAsync("SQLite");
        await using var connection = await db.OpenAsync();
        const ulong steam = 76561198000000999;
        await Dapper.SqlMapper.ExecuteAsync(
            connection,
            db.Provider.GetAddMuteQuery(true),
            new
            {
                playerSteamid = steam,
                playerName = "HUD test",
                adminSteamid = 0,
                adminName = "Console",
                muteReason = "combined voice/chat",
                type = "SILENCE",
                duration = 60,
                ends = DateTime.Now.AddHours(1),
                created = DateTime.Now,
                serverid = 2,
            }
        );
        var stats =
            await Dapper.SqlMapper.QuerySingleAsync<global::CS2_SimpleAdmin.Models.PlayerPenaltyStats>(
                connection,
                db.Provider.GetPlayerPenaltyStatsQuery(),
                new { PlayerSteamID = steam }
            );
        Assert.Equal(1, stats.TotalSilences);
        Assert.Equal(0, stats.TotalMutes);
        Assert.Equal(0, stats.TotalGags);
        Assert.Equal("1 мут", HudSanctionText.Summary(stats));
    }
}
