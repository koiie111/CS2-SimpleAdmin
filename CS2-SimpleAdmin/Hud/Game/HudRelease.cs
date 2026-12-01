using CounterStrikeSharp.API.Core;
using CounterStrikeSharp.API.Modules.Entities;
using CS2_SimpleAdmin.Infrastructure;

namespace CS2_SimpleAdmin.Hud.Game;

public static partial class GameHud
{
    internal static string[] ReleaseArguments(ulong steam, string? reason) =>
        string.IsNullOrWhiteSpace(reason) ? [steam.ToString()] : [steam.ToString(), reason.Trim()];

    private static void Release(
        CCSPlayerController p,
        string key,
        ulong steam,
        string name,
        Action back,
        CCSPlayerController? target = null
    )
    {
        var flag = key == "unban" ? "@css/unban" : "@css/chat";
        var actor = Runtime.Sessions.Get(p.Slot);
        var targetSession = target == null ? null : Runtime.Sessions.Get(target.Slot);
        bool Current() =>
            Runtime.Sessions.IsCurrent(actor)
            && Allowed(p, "css_" + key, flag, true)
            && p.CanTarget(new SteamID(steam))
            && (
                target == null
                || Runtime.Sessions.IsCurrent(targetSession)
                    && target.IsValid
                    && target.SteamID == steam
            );
        if (!Current())
            return;
        void Preview(string? reason)
        {
            if (!Current())
            {
                AdminHud.Notice(p, "Права или подключение изменились");
                return;
            }
            var args = ReleaseArguments(steam, reason);
            if (HudCommandText.Build(Registered("css_" + key), args) == null)
            {
                AdminHud.Notice(p, "Недопустимый символ в причине");
                return;
            }
            Confirm(
                p,
                key,
                flag,
                target == null
                    ? $"{name} · {steam} · Причина: {(args.Length == 1 ? "не указана" : args[1])}"
                    : $"Причина: {(args.Length == 1 ? "не указана" : args[1])}",
                () =>
                {
                    if (Current())
                        Send(p, key, args);
                },
                back,
                true,
                target
            );
        }
        var title = key == "unban" ? "Снять бан" : "Снять мут";
        Render(
            p,
            title,
            [
                new("Добавить причину", () =>
                    AdminHud.Prompt(
                        p,
                        "Причина снятия · приватный ввод",
                        text => Preview(text),
                        back
                    )
                ),
                new("Пропустить причину", () => Preview(null)),
            ],
            $"{name} · {steam}",
            back
        );
    }
}
