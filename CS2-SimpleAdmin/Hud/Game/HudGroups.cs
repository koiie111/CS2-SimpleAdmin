using CounterStrikeSharp.API;
using CounterStrikeSharp.API.Core;
using CS2_SimpleAdmin.Infrastructure;

namespace CS2_SimpleAdmin.Hud.Game;

public static partial class GameHud
{
    // These are the approved groupKeys. Penalty and identity-changing commands never enter this path.
    internal static readonly HashSet<string> GroupCommands =
    [
        "slap",
        "slay",
        "freeze",
        "unfreeze",
        "strip",
        "hp",
        "gravity",
        "speed",
        "resize",
        "money",
        "give",
        "god",
        "noclip",
        "bring",
    ];

    private static bool HasModules(CCSPlayerController p) =>
        global::CS2_SimpleAdmin
            .Menus.MenuManager.Instance.GetMenuCategories()
            .Values.Any(c =>
                c.Id is not ("players" or "server" or "admin" or "fun")
                && c.MenuFactories.Count > 0
                && Allowed(p, "", c.Permission)
            );

    internal static string PenaltyLabel(string kind, int duration)
    {
        var verb = kind switch
        {
            "ban" or "addban" => "Забанить",
            "silence" or "addsilence" => "Замутить",
            "warn" => "Предупредить",
            _ => "Кикнуть",
        };
        if (kind == "kick")
            return verb;
        return verb
            + (
                duration switch
                {
                    0 => " навсегда",
                    60 => " на час",
                    1440 => " на день",
                    10080 => " на неделю",
                    43200 => " на месяц",
                    _ => " на " + HudRules.DurationLabel(duration),
                }
            );
    }

    private static bool GroupAllowed(CCSPlayerController p, string key)
    {
        var a = HudActions.All.FirstOrDefault(a => a.Key == key);
        return GroupCommands.Contains(key)
            && a != null
            && (a.Section != "effect" || HudRoundMenu.Installed)
            && Allowed(p, "css_" + key, a.Permission, a.Curator);
    }

    private static CCSPlayerController[] GroupMembers(
        CCSPlayerController p,
        int team,
        string cmd
    ) =>
        Utilities
            .GetPlayers()
            .Where(t =>
                t
                    is {
                        IsValid: true,
                        IsBot: false,
                        IsHLTV: false,
                        Connected: PlayerConnectedState.Connected
                    }
                && t.UserId.HasValue
                && (team == 0 || t.TeamNum == team)
                && (cmd == "money" || t.PlayerPawn.Value?.LifeState == 0)
                && Runtime.Sessions.Get(t.Slot) is { } session
                && Runtime.Sessions.IsCurrent(session)
                && session.SteamId == t.SteamID
                && p.CanTarget(t)
            )
            .OrderBy(t => t.Slot)
            .ToArray();

    private static void Groups(CCSPlayerController p, string? only = null)
    {
        var rows = new List<HudRow>();
        foreach (var (team, title) in new[] { (3, "Защита"), (2, "Атака"), (0, "Все онлайн") })
        {
            var keys = GroupCommands
                .Where(k =>
                    GroupAllowed(p, k)
                    && (
                        only == null
                        || only == "effect"
                            && HudActions.All.Any(a => a.Key == k && a.Section == "effect")
                        || only == k
                    )
                )
                .ToArray();
            if (keys.Length == 0)
                continue;
            rows.Add(
                new(
                    title,
                    () => GroupActions(p, team, title, keys),
                    $"Игроков без иммунитета: {GroupMembers(p, team, "money").Length}"
                )
            );
        }
        Render(
            p,
            "Группы игроков",
            rows,
            "Без ботов · только поддерживаемые игровые действия",
            () => Players(p)
        );
    }

    private static void GroupActions(
        CCSPlayerController p,
        int team,
        string title,
        IReadOnlyList<string> keys
    )
    {
        var rows = new List<HudRow>();
        foreach (var key in keys.Where(k => GroupAllowed(p, k)))
        {
            var action = HudActions.All.First(a => a.Key == key);
            var count = GroupMembers(p, team, key).Length;
            rows.Add(
                new(
                    action.Label,
                    count == 0 ? null : () => GroupParameter(p, team, title, key),
                    $"Целей: {count}"
                )
            );
        }
        Render(p, title, rows, "Количество учитывает жизнь, команду, подключение и иммунитет", () =>
            Groups(p)
        );
    }

    private static void GroupParameter(CCSPlayerController p, int team, string title, string key)
    {
        if (!GroupAllowed(p, key))
            return;
        var actor = Runtime.Sessions.Get(p.Slot);
        if (
            key
            is "hp"
                or "speed"
                or "gravity"
                or "resize"
                or "money"
                or "give"
                or "slap"
                or "freeze"
        )
        {
            AdminHud.Prompt(
                p,
                HudActions.All.First(a => a.Key == key).Label + " · значение",
                value =>
                {
                    if (Runtime.Sessions.IsCurrent(actor))
                        GroupConfirm(p, team, title, key, [value]);
                },
                () => Groups(p)
            );
        }
        else
            GroupConfirm(p, team, title, key, []);
    }

    private static void GroupConfirm(
        CCSPlayerController p,
        int team,
        string title,
        string key,
        string[] args
    )
    {
        if (!GroupAllowed(p, key) || key == "bring" && p.PlayerPawn.Value?.LifeState != 0)
            return;
        if (
            !GroupArgumentValid(key, args)
            || HudCommandText.Build(Registered("css_" + key), args) == null
        )
        {
            AdminHud.Notice(p, "Недопустимый параметр");
            return;
        }
        var members = GroupMembers(p, team, key);
        var snapshots = members.Select(t => Runtime.Sessions.Get(t.Slot)!).ToArray();
        var ids = snapshots.Select(s => s.Id).ToArray();
        if (snapshots.Length == 0)
        {
            AdminHud.Notice(p, "Нет доступных целей");
            return;
        }
        var actor = Runtime.Sessions.Get(p.Slot);
        var label = HudActions.All.First(a => a.Key == key).Label;
        Render(
            p,
            label,
            new[]
            {
                new HudRow(
                    label + " · " + snapshots.Length + " игроков",
                    () =>
                    {
                        var current = GroupMembers(p, team, key);
                        if (
                            !Runtime.Sessions.IsCurrent(actor)
                            || !GroupAllowed(p, key)
                            || key == "bring" && p.PlayerPawn.Value?.LifeState != 0
                            || !GroupIdentityMatches(
                                ids,
                                current.Select(t => Runtime.Sessions.Get(t.Slot)!.Id)
                            )
                            || snapshots.Any(s => !Runtime.Sessions.IsCurrent(s))
                        )
                        {
                            Render(
                                p,
                                "Состав группы изменился",
                                [new("Выбрать заново", () => Groups(p))],
                                "Действие отменено: команда, жизнь, подключение или иммунитет изменились",
                                () => Groups(p)
                            );
                            return;
                        }
                        // Preflight the complete set before dispatch. Never execute @all/@ct/@t against a later population.
                        Render(
                            p,
                            "Команда передана",
                            [new("Вернуться", () => Groups(p))],
                            title + " · " + snapshots.Length + " игроков",
                            () => Groups(p)
                        );
                        foreach (var s in snapshots)
                            Send(p, key, new[] { "#" + s.UserId }.Concat(args).ToArray());
                    },
                    Danger: key == "slay"
                ),
                new HudRow("Состав группы", () =>
                    Render(
                        p,
                        title,
                        members.Select(t => new HudRow(t.PlayerName, null, "#" + t.UserId)),
                        snapshots.Length + " игроков",
                        () => GroupConfirm(p, team, title, key, args)
                    )
                ),
                new HudRow("Отмена", () => Groups(p)),
            },
            $"{title} · точно {snapshots.Length} игроков · {string.Join(" ", args)}",
            () => Groups(p)
        );
    }

    internal static bool GroupArgumentValid(string key, string[] args)
    {
        if (args.Length == 0)
            return key is not ("hp" or "speed" or "gravity" or "resize" or "money" or "give");
        if (key == "give")
            return Enum.TryParse<CounterStrikeSharp.API.Modules.Entities.Constants.CsItem>(
                    args[0],
                    true,
                    out var item
                ) && Enum.IsDefined(item);
        if (key is "speed" or "gravity" or "resize")
            return float.TryParse(
                    args[0],
                    System.Globalization.NumberStyles.Float,
                    System.Globalization.CultureInfo.InvariantCulture,
                    out var number
                ) && float.IsFinite(number);
        return int.TryParse(args[0], out _);
    }

    internal static bool GroupIdentityMatches(
        IEnumerable<long> expected,
        IEnumerable<long> current
    ) => expected.SequenceEqual(current);
}
