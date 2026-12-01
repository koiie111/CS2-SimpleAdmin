using CounterStrikeSharp.API.Core;
using CS2_SimpleAdmin.Hud.Game;

namespace CS2_SimpleAdmin.Hud;

internal static class HudRoundMenu
{
    private static ICustomRoundHud? Provider => HudProviders.Rounds;
    public static bool Installed => Provider != null;

    public static void Open(CCSPlayerController player, Action back)
    {
        var provider = Provider;
        bool Allowed() =>
            player.IsValid
            && GameHud.Allowed(player, "css_customround", "@fun/customround", true)
            && ReferenceEquals(provider, Provider);
        if (provider == null || !Allowed())
            return;
        void Details(HudPreset preset)
        {
            if (!Allowed())
                return;
            var voters = provider.Electorate();
            void Confirm(bool direct)
            {
                if (!Allowed())
                    return;
                AdminHud.Show(
                    player,
                    preset.Title,
                    [
                        new HudRow(
                            direct ? "Назначить на следующий раунд" : "Открыть голосование",
                            () =>
                            {
                                if (!Allowed())
                                    return;
                                AdminHud.Surface?.Close(player.Slot);
                                if (direct)
                                    AdminHud.Notice(player, provider.Schedule(player, preset.Id));
                                else
                                    player.ExecuteClientCommandFromServer(
                                        "css_customround " + preset.Id
                                    );
                            }
                        ) { Primary = true },
                    ],
                    "Подтверждение",
                    () => Details(preset)
                );
            }
            AdminHud.Show(
                player,
                preset.Title,
                [
                    new HudRow(preset.Description, Summary: true),
                    new HudRow("Условие победы", null, "Обычные правила карты") { KeyValue = true },
                    new HudRow(
                        preset.ReplacesWeapons
                            ? "Закуп обеих команд будет заменён"
                            : "Оружие игроков сохраняется"
                    ),
                    new HudRow(
                        "Предложить голосование",
                        voters.Eligible >= voters.Minimum ? () => Confirm(false) : null,
                        voters.Eligible >= voters.Minimum
                            ? $"Нужно голосов за: {voters.Majority} из {voters.Eligible}"
                            : $"Игроков: {voters.Eligible}. Для голосования нужно не меньше {voters.Minimum}."
                    ),
                    new HudRow("Назначить без голосования", () => Confirm(true)) { Primary = true },
                ],
                "Кастомный раунд",
                () => Open(player, back)
            );
        }
        AdminHud.Show(
            player,
            "Кастомные раунды",
            provider.Presets(player).Select(p => new HudRow(p.Title, () => Details(p))),
            back: back
        );
    }
}
