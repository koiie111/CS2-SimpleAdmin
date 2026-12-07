using CounterStrikeSharp.API.Core;
using CS2_SimpleAdmin.Infrastructure;
using CS2_SimpleAdmin.Models;
using Dapper;

namespace CS2_SimpleAdmin.Hud.Game;

public static partial class GameHud
{
    internal const string LatestBlockSql = """
        SELECT id,'BAN' AS Type,reason AS Reason,admin_name AS Admin_Name,duration AS Duration,created AS Created,status AS Status,ends AS Ends
        FROM sa_bans WHERE player_steamid=@PlayerSteamID
        UNION ALL
        SELECT id,type AS Type,reason AS Reason,admin_name AS Admin_Name,duration AS Duration,created AS Created,status AS Status,ends AS Ends
        FROM sa_mutes WHERE player_steamid=@PlayerSteamID
        ORDER BY Created DESC,Type ASC,id DESC LIMIT 1
        """;

    private static void LoadLatestBlock(CCSPlayerController p, CCSPlayerController target)
    {
        var actor = Runtime.Sessions.Get(p.Slot);
        var session = Runtime.Sessions.Get(target.Slot);
        var steam = target.SteamID;
        var version = AdminHud.Version(p);
        var provider = CS2_SimpleAdmin.DatabaseProvider;
        if (provider == null)
            return;
        bool Current() =>
            Runtime.Sessions.IsCurrent(actor)
            && Runtime.Sessions.IsCurrent(session)
            && AdminHud.Version(p) == version
            && Allowed(p, "css_history", "@css/kick")
            && target.IsValid
            && p.CanTarget(target);
        if (!Runtime.TryQueueDb("hud-latest-block", async ct =>
            {
                string? summary;
                PlayerPenaltyStats? stats = null;
                try
                {
                    await using var connection = await provider.CreateConnectionAsync(ct);
                    stats = await connection.QuerySingleAsync<PlayerPenaltyStats>(
                        new CommandDefinition(
                            provider.GetPlayerPenaltyStatsQuery(),
                            new { PlayerSteamID = steam },
                            cancellationToken: ct
                        )
                    );
                    var row = await connection.QuerySingleOrDefaultAsync<PenaltyHistoryRow>(
                        new CommandDefinition(
                            LatestBlockSql,
                            new { PlayerSteamID = steam },
                            cancellationToken: ct
                        )
                    );
                    summary =
                        row == null
                            ? null
                            : $"{HudSanctionText.HistoryType(row.Type)} · {HudRules.DurationLabel(row.Duration)} · {row.Status} · {row.Created} · {row.Admin_Name} · {row.Reason}";
                }
                catch (OperationCanceledException)
                {
                    return;
                }
                catch (Exception)
                {
                    summary = "Не удалось загрузить последнюю блокировку";
                }
                await Runtime.OnGameThread(() =>
                {
                    if (Current())
                        Card(p, target, summary, true, stats);
                });
            }))
            AdminHud.Notice(p, "Сервер занят: сведения о блокировке пока недоступны");
    }
}
