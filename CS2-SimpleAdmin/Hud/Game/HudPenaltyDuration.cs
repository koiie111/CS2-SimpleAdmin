using CounterStrikeSharp.API.Core;
using CounterStrikeSharp.API.Modules.Admin;
using CounterStrikeSharp.API.Modules.Entities;
using CS2_SimpleAdmin.Database;
using CS2_SimpleAdmin.Infrastructure;
using CS2_SimpleAdmin.Managers;
using Microsoft.Extensions.Logging;

namespace CS2_SimpleAdmin.Hud.Game;

public static partial class GameHud
{
    private static void ShowPenaltyDuration(
        CCSPlayerController player, ulong steam, string name, string command, string flag,
        HudRule rule, Action<int> select, Action back, CCSPlayerController? target = null)
    {
        bool CanChoose() => Allowed(player, "css_" + command, flag)
            && (target == null ? player.CanTarget(new SteamID(steam)) : target.IsValid && player.CanTarget(target));
        if (!CanChoose())
            return;

        var actor = Runtime.Sessions.Get(player.Slot);
        var targetSession = target == null ? null : Runtime.Sessions.Get(target.Slot);
        var filter = command switch
        {
            "ban" or "addban" => "bans",
            "silence" or "addsilence" => SharedQueries.AllMutesFilter,
            _ => null
        };
        var title = "Срок по пункту " + rule.Id;

        void ShowChoices(int? priorCount)
        {
            var choices = HudRules.Times(rule).Where(d => DurationAllowed(player, command, d)).ToArray();
            var rows = new List<HudRow>();
            if (filter != null)
            {
                var recommended = HudRules.RecommendedDuration(rule, priorCount);
                var recommendation = recommended is int duration
                    ? HudRules.DurationLabel(duration) + (choices.Contains(duration) ? "" : " · недоступно по правам")
                    : "История недоступна";
                rows.Add(DetailRow("Рекомендуемый срок", recommendation));
            }
            rows.Add(new(rule.Title, Detail: rule.Text));
            rows.AddRange(choices.Select(d => new HudRow(HudRules.DurationLabel(d), () => select(d))));
            Render(player, title, rows, name, back);
        }

        // A fixed term comes from the rule itself and needs no history lookup.
        if (filter == null || HudRules.Times(rule).Count() == 1)
        {
            ShowChoices(null);
            return;
        }

        Render(player, title, [new("Загрузка истории наказаний…")], name, back);
        var view = Views.GetValueOrDefault(player.Slot);
        var version = AdminHud.Version(player);
        if (!Runtime.TryQueueDb("hud-penalty-duration", async ct =>
            {
                int? priorCount = null;
                try
                {
                    priorCount = await PlayerManager.CountPriorViolations(steam, filter, HudRules.Durations.Length - 1, ct);
                }
                catch (OperationCanceledException) when (ct.IsCancellationRequested)
                {
                    return;
                }
                catch (Exception ex)
                {
                    CS2_SimpleAdmin._logger?.LogWarning(ex, "Unable to load HUD penalty count");
                }

                await Runtime.OnGameThread(() =>
                {
                    if (Runtime.Sessions.IsCurrent(actor)
                        && (target == null || Runtime.Sessions.IsCurrent(targetSession))
                        && Views.GetValueOrDefault(player.Slot) == view
                        && AdminHud.Version(player) == version
                        && CanChoose())
                        ShowChoices(priorCount);
                });
            }))
            ShowChoices(null);
    }
}
