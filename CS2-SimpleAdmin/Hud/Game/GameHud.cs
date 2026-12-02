using CounterStrikeSharp.API;
using CounterStrikeSharp.API.Core;
using CounterStrikeSharp.API.Modules.Admin;
using CounterStrikeSharp.API.Modules.Entities;
using CS2_SimpleAdmin.Hud.Site;
using CS2_SimpleAdmin.Infrastructure;
using CS2_SimpleAdmin.Managers;
using CS2_SimpleAdmin.Menus;
using Dapper;

namespace CS2_SimpleAdmin.Hud.Game;

/// <summary>Game screens dispatch through registered client commands: existing validation, logging and persistence stay authoritative.</summary>
public static partial class GameHud
{
    private static readonly Dictionary<int, long> Views = new();

    public static void Forget(int slot)
    {
        Views.Remove(slot);
        PlayerQueries.Remove(slot);
    }

    public static void Reset()
    {
        Views.Clear();
        PlayerQueries.Clear();
    }

    private static void Render(
        CCSPlayerController p,
        string title,
        IEnumerable<HudRow> rows,
        string context = "",
        Action? back = null,
        bool home = false
    )
    {
        Views[p.Slot] = Views.GetValueOrDefault(p.Slot) + 1;
        var viewRows = rows;
        if (!home && SiteHud.InboxRow(p, () => Render(p, title, viewRows, context, back)) is { } inbox)
            rows = rows.Append(inbox);
        var session = Runtime.Sessions.Get(p.Slot);
        var version = -1L;
        Action Guard(Action action) =>
            () =>
            {
                if (
                    AdminHud.Version(p) != version
                    || !Runtime.Sessions.IsCurrent(session)
                    || !Allowed(p, "css_admin", "@css/generic")
                )
                    return;
                action();
            };
        AdminHud.Show(
            p,
            title,
            rows.Select(row => row with { Select = row.Select == null ? null : Guard(row.Select) }),
            context,
            back == null ? null : Guard(back),
            home
        );
        version = AdminHud.Version(p);
    }

    private static string Registered(string command) =>
        RegisterCommands.HudAliases.GetValueOrDefault(command, command);

    public static bool Allowed(
        CCSPlayerController p,
        string command,
        string flag,
        bool curator = false
    ) =>
        p is { IsValid: true, IsBot: false }
        && Runtime.Sessions.Get(p.Slot) is { } s
        && Runtime.Sessions.IsCurrent(s)
        && s.SteamId == p.SteamID
        && (!curator || AdminManager.PlayerHasPermissions(p, "@css/root"))
        && AdminManager.PlayerHasPermissions(
            new SteamID(p.SteamID),
            AdminManager.CommandIsOverriden(Registered(command))
                ? AdminManager.GetPermissionOverrides(Registered(command))
                : new[] { flag }
        );

    public static void Show(CCSPlayerController p)
    {
        if (!Allowed(p, "css_admin", "@css/generic"))
            return;
        var rows = new List<HudRow>
        {
            new("Игроки", () => Players(p), Icon: "player"),
            new("Сервер", () => ServerMenu(p), Icon: "servers"),
        };
        if (HudRoundMenu.Installed && Allowed(p, "css_admin", "@css/generic", true))
            rows.Add(new("Развлечения", () => FunHome(p), Icon: "team_deathmatch"));
        SiteHud.AddMainRows(p, rows, () => Show(p));
        if (Allowed(p, "css_admin", "@css/generic", true))
            rows.Add(new("Администраторы", () => Administrators(p), Icon: "shield"));
        else
            rows.Add(new("Справка по командам", () => Help(p), Icon: "info"));
        if (!rows.Any(r => r.Title == "Правила"))
            rows.Add(new("Правила", () => Rules(p), Icon: "bookmark_outline"));
        Render(
            p,
            "Админ-панель",
            rows,
            $"{Server.MapName.Replace("de_", "").ToUpperInvariant()} · {Utilities.GetPlayers().Count(x => x.IsValid && !x.IsBot && !x.IsHLTV)} онлайн",
            home: true
        );
        SiteHud.HomeShown(p);
    }

    private static void Administrators(CCSPlayerController p)
    {
        var rows = new List<HudRow>();
        foreach (
            var (cmd, title) in new[]
            {
                ("addadmin", "Назначить администратора"),
                ("deladmin", "Снять администратора"),
                ("addgroup", "Создать группу"),
                ("delgroup", "Удалить группу"),
            }
        )
            Input(rows, p, cmd, title, "@css/root", Array.Empty<string>(), true);
        Add(
            rows,
            p,
            "reloadadmins",
            "Обновить права",
            "@css/root",
            () => Send(p, "reloadadmins"),
            true
        );
        if (
            global::CS2_SimpleAdmin
                .Menus.MenuManager.Instance.GetMenuCategories()
                .Values.Any(c =>
                    c.Id is not ("players" or "server" or "admin" or "fun")
                    && Allowed(p, "", c.Permission)
                )
        )
            rows.Add(new("Расширения", () => Modules(p)));
        rows.Add(new("Справка по командам", () => Help(p), Icon: "info"));
        Render(p, "Администраторы", rows, "", () => Show(p));
    }

    private static void Rules(CCSPlayerController p)
    {
        var snapshot = SiteHud.RulesSnapshot;
        if (snapshot != null)
        {
            Render(
                p,
                "Правила",
                snapshot
                    .GroupBy(r => r.Section)
                    .Select(group => new HudRow(group.Key, () =>
                        Render(
                            p,
                            group.Key,
                            group.Select(r => new HudRow(
                                string.IsNullOrWhiteSpace(r.Number) ? "Пункт правил" : r.Number,
                                Detail: r.Text
                            )),
                            "Актуальные правила сайта",
                            () => Rules(p)
                        )
                    )),
                "4ill · CS2",
                () => Show(p)
            );
            return;
        }
        Render(
            p,
            "Правила",
            HudRuleBook.Sections.Select(section => new HudRow(section.Title, () =>
                Render(
                    p,
                    section.Title,
                    section.Items.Select(r => new HudRow(r.Id, null, r.Text)),
                    "Снимок 01.12.2026 · актуальные правила: 4ill.ru/rules",
                    () => Rules(p)
                )
            )),
            "4ill · CS2",
            () => Show(p)
        );
    }

    private static readonly Dictionary<int, string> PlayerQueries = new();

    public static void Players(CCSPlayerController p, string? action = null, string? query = null)
    {
        if (!Allowed(p, "css_admin", "@css/generic"))
            return;
        query ??= PlayerQueries.GetValueOrDefault(p.Slot, "");
        PlayerQueries[p.Slot] = query;
        var rows = Utilities
            .GetPlayers()
            .Where(t =>
                t.IsValid
                && !t.IsBot
                && !t.IsHLTV
                && t.UserId.HasValue
                && (
                    query.Length == 0
                    || t.PlayerName.Contains(query, StringComparison.OrdinalIgnoreCase)
                    || t.SteamID.ToString().Contains(query)
                    || t.UserId.ToString() == query.TrimStart('#')
                )
            )
            .OrderBy(t => t.PlayerName, StringComparer.CurrentCultureIgnoreCase)
            .Select(t => PlayerRow(p, t, action))
            .ToList();
        if (rows.Count == 0)
            rows.Add(new("Нет игроков"));
        var tabs = new List<HudRow>();
        if (action == null)
        {
            tabs.Add(new("Онлайн") { Toolbar = true, Selected = true });
            tabs.Add(new("Недавно вышли", () => Offline(p)) { Toolbar = true });
            tabs.Add(new("По SteamID", () => SteamIdPrompt(p, () => Players(p))) { Toolbar = true });
        }
        if (
            GroupCommands.Any(key => GroupAllowed(p, key))
            && (action == null || action == "fun" || GroupCommands.Contains(action))
        )
            tabs.Add(
                new("Группы", () =>
                    Groups(
                        p,
                        action == "fun" ? "effect"
                            : action == null ? null
                            : action
                    )
                ) { Toolbar = true }
            );
        rows.Insert(
            0,
            new HudRow(query.Length == 0 ? "Найти по нику, номеру или SteamID" : query, () =>
                AdminHud.Prompt(
                    p,
                    "Ник, номер или SteamID",
                    text => Players(p, action, text),
                    () => Players(p, action)
                )
            ) { Search = true }
        );
        if (query.Length > 0)
            rows.Insert(0, new("Сбросить поиск: " + query, () => Players(p, action, "")));
        Render(p, "Игроки", tabs.Concat(rows), "Админ-панель", () => Show(p));
    }

    internal static string TeamLabel(int team) =>
        team switch
        {
            3 => "Защита",
            2 => "Атака",
            _ => "Наблюдатель",
        };

    internal static string PlayerInitials(string name)
    {
        var words = name.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)
            .Select(w => new string(w.Where(char.IsLetterOrDigit).ToArray()))
            .Where(w => w.Length > 0)
            .ToArray();
        if (words.Length == 0)
            return "?";
        return (
            words.Length == 1
                ? new string(words[0].Take(2).ToArray())
                : new string(new[] { words[0][0], words[^1][0] })
        ).ToUpperInvariant();
    }

    private static HudRow PlayerRow(CCSPlayerController p, CCSPlayerController t, string? action)
    {
        var session = Runtime.Sessions.Get(t.Slot);
        return new(
            t.PlayerName,
            () =>
            {
                if (!Runtime.Sessions.IsCurrent(session) || !t.IsValid)
                {
                    AdminHud.Notice(p, "Игрок уже отключился");
                    return;
                }
                if (action == null)
                    Card(p, t);
                else if (action == "fun")
                    Fun(p, t);
                else
                    TargetAction(p, t, action);
            },
            TeamLabel(t.TeamNum)
        ) { Initials = PlayerInitials(t.PlayerName), Trailing = "#" + t.UserId };
    }

    private static IEnumerable<HudRow> TargetRows(
        CCSPlayerController p,
        CCSPlayerController t,
        IEnumerable<HudRow> rows
    )
    {
        var session = Runtime.Sessions.Get(t.Slot);
        return rows.Select(row =>
            row with
            {
                Select =
                    row.Select == null
                        ? null
                        : () =>
                        {
                            if (!Runtime.Sessions.IsCurrent(session) || !t.IsValid)
                            {
                                AdminHud.Notice(p, "Подключение цели изменилось");
                                return;
                            }
                            row.Select();
                        },
            }
        );
    }

    private static void Card(
        CCSPlayerController p,
        CCSPlayerController t,
        string? latestBlock = null,
        bool blockLoaded = false,
        Models.PlayerPenaltyStats? liveStats = null
    )
    {
        if (!Allowed(p, "css_admin", "@css/generic") || !t.IsValid)
            return;
        var rows = new List<HudRow>
        {
            DetailRow("SteamID64", t.SteamID.ToString()) with { Identity = true },
        };
        foreach (
            var (cmd, title, flag) in new[]
            {
                ("silence", "Замутить", "@css/chat"),
                ("warn", "Предупредить", "@css/kick"),
                ("kick", "Кикнуть", "@css/kick"),
                ("ban", "Забанить", "@css/ban"),
            }
        )
            if (p.CanTarget(t) && Allowed(p, "css_" + cmd, flag))
                rows.Add(new(title, () => Penalty(p, t, cmd)) { Group = HudActionGroup.Moderation });
        if (p.CanTarget(t) && Allowed(p, "css_history", "@css/kick"))
        {
            if (
                liveStats == null
                && CS2_SimpleAdmin.PlayersInfo.TryGetValue(t.SteamID, out var stats)
            )
                liveStats = new Models.PlayerPenaltyStats
                {
                    TotalBans = stats.TotalBans,
                    TotalMutes = stats.TotalMutes,
                    TotalGags = stats.TotalGags,
                    TotalSilences = stats.TotalSilences,
                    TotalWarns = stats.TotalWarns,
                };
            var summary = liveStats == null ? "" : HudSanctionText.Summary(liveStats);
            if (summary.Length > 0 || !string.IsNullOrEmpty(latestBlock))
                rows.Add(new(summary.Length > 0 ? summary : "Последняя блокировка",
                    Detail: latestBlock ?? "", Summary: true));
            rows.Add(new("История наказаний", () => History(p, t)) { Group = HudActionGroup.PlayerInfo });
        }
        if (p.CanTarget(t) && Allowed(p, "css_warns", "@css/kick"))
            rows.Add(new("Предупреждения игрока", () => Active(p, t, true)) { Group = HudActionGroup.PlayerInfo });
        if (p.CanTarget(t) && Allowed(p, "css_penalties", "@css/kick"))
            rows.Add(new("Активные наказания", () => Active(p, t)) { Group = HudActionGroup.PlayerInfo });
        if (p.CanTarget(t) && Allowed(p, "css_who", "@css/generic"))
            rows.Add(new("Сведения об игроке", () => Who(p, t)) { Group = HudActionGroup.PlayerInfo });
        foreach (
            var action in HudActions.All.Where(a => a.Section is "move" or "effect" or "release")
                .OrderBy(a => a.Key is "slap" or "slay" ? 1 : 0)
        )
            if (
                p.CanTarget(t)
                && Allowed(p, "css_" + action.Key, action.Permission, action.Curator)
                && (action.Section != "effect" || HudRoundMenu.Installed)
            )
                rows.Add(
                    new(
                        action.Label,
                        () => TargetAction(p, t, action.Key),
                        action.Section switch
                        {
                            "move" => "Действия",
                            "effect" => "Развлечения",
                            _ => "Снять ограничение",
                        }
                    ) { Group = action.Section == "move" ? HudActionGroup.PlayerActions : null }
                );
        Render(
            p,
            t.PlayerName,
            TargetRows(p, t, rows),
            $"{TeamLabel(t.TeamNum)} · #{t.UserId}",
            () => Players(p)
        );
        if (!blockLoaded && Allowed(p, "css_history", "@css/kick") && p.CanTarget(t))
            LoadLatestBlock(p, t);
    }

    public static void Penalty(CCSPlayerController p, CCSPlayerController t, string kind)
    {
        var flag =
            kind == "ban" ? "@css/ban"
            : kind == "silence" ? "@css/chat"
            : "@css/kick";
        if (!Allowed(p, "css_" + kind, flag) || !t.IsValid || !p.CanTarget(t))
        {
            AdminHud.Notice(p, "Недостаточно прав или иммунитет цели");
            return;
        }
        var actor = Runtime.Sessions.Get(p.Slot);
        var target = Runtime.Sessions.Get(t.Slot);
        var policies = HudRules.For(kind).ToArray();
        var rows = policies
            .Where(rule =>
                kind == "kick" || HudRules.Times(rule).Any(d => DurationAllowed(p, kind, d))
            )
            .Select(rule => new HudRow(rule.Id + " · " + rule.Title, () =>
            {
                if (!Runtime.Sessions.IsCurrent(actor) || !Runtime.Sessions.IsCurrent(target))
                    return;
                void Select(int duration)
                {
                    if (!Runtime.Sessions.IsCurrent(actor) || !Runtime.Sessions.IsCurrent(target))
                        return;
                    Confirm(
                        p,
                        kind,
                        flag,
                        kind == "kick"
                            ? $"{t.PlayerName} · {rule.Id}"
                            : $"{t.PlayerName} · {HudRules.DurationLabel(duration)} · {rule.Id}",
                        () =>
                            Send(
                                p,
                                kind,
                                kind == "kick"
                                    ? new[] { "#" + t.UserId, RuleReason(rule) }
                                    : new[]
                                    {
                                        "#" + t.UserId,
                                        duration.ToString(),
                                        RuleReason(rule),
                                    }
                            ),
                        () =>
                        {
                            if (kind == "kick")
                                Penalty(p, t, kind);
                            else
                                ShowDuration();
                        },
                        false,
                        t,
                        rule,
                        PenaltyLabel(kind, duration),
                        PenaltyDetails(t.PlayerName + " · #" + t.UserId,
                            kind == "kick" ? null : duration, rule),
                        completed: () => Card(p, t)
                    );
                }
                if (kind == "kick")
                {
                    Select(0);
                    return;
                }
                void ShowDuration() => Render(
                    p,
                    "Срок по пункту " + rule.Id,
                    HudRules
                        .Times(rule)
                        .Where(d => DurationAllowed(p, kind, d))
                        .Select(d => new HudRow(HudRules.DurationLabel(d), () => Select(d)))
                        .Prepend(new HudRow(rule.Title, Detail: rule.Text)),
                    t.PlayerName,
                    () => Penalty(p, t, kind)
                );
                ShowDuration();
            }))
            .ToList();
        if (rows.Count == 0)
            rows.Add(
                policies.Length == 0
                    ? new(
                        "Основания не настроены или устарели",
                        null,
                        "Администратору сайта нужно проверить привязку правил и сроков"
                    )
                    : new(
                        "Нет доступных сроков",
                        null,
                        "Лимиты наказаний или флаги не разрешают эти сроки"
                    )
            );
        Render(p, "Причина по правилам", rows, HudRules.SourceLabel, () => Card(p, t));
    }

    private static void Active(CCSPlayerController p, CCSPlayerController t, bool warnsOnly = false)
    {
        var commandKey = warnsOnly ? "css_warns" : "css_penalties";
        if (!Allowed(p, commandKey, "@css/kick") || !t.IsValid || !p.CanTarget(t))
            return;
        var session = Runtime.Sessions.Get(p.Slot);
        var target = Runtime.Sessions.Get(t.Slot);
        var steam = t.SteamID;
        var name = t.PlayerName;
        var mode = CS2_SimpleAdmin.CurrentConfig.OtherSettings.TimeMode;
        Render(p, "Действующие ограничения: загрузка", Array.Empty<HudRow>(), name, () =>
            Card(p, t)
        );
        var view = Views.GetValueOrDefault(p.Slot);
        var surfaceVersion = AdminHud.Version(p);
        if (!Runtime.TryQueueDb("hud-active", async ct =>
            {
                var mutes = await CS2_SimpleAdmin.Instance.MuteManager.GetActiveMutesAsync(
                    steam,
                    mode,
                    Time.ActualDateTime(),
                    ct
                );
                var provider = CS2_SimpleAdmin.DatabaseProvider!;
                await using var connection = await provider.CreateConnectionAsync(ct);
                var warns = await connection.QueryAsync<HudActiveWarn>(
                    new CommandDefinition(
                        provider.GetPlayerWarnsQuery(true),
                        new { PlayerSteamID = steam },
                        cancellationToken: ct
                    )
                );
                var rows = (warnsOnly ? Enumerable.Empty<Models.ActiveMuteRow>() : mutes)
                    .Select(m => new HudRow(
                        m.Type + " · " + HudRules.DurationLabel(m.Duration),
                        null,
                        "До: " + m.Ends
                    ))
                    .ToList();
                foreach (var w in warns)
                    rows.Add(new HudRow("Предупреждение", null, $"{w.Reason} · до {w.Ends}"));
                await Runtime.OnGameThread(() =>
                {
                    if (
                        !Runtime.Sessions.IsCurrent(session)
                        || !Runtime.Sessions.IsCurrent(target)
                        || Views.GetValueOrDefault(p.Slot) != view
                        || AdminHud.Version(p) != surfaceVersion
                        || !Allowed(p, commandKey, "@css/kick")
                        || !p.CanTarget(t)
                    )
                        return;
                    if (rows.Count == 0)
                        rows.Add(new("Нет действующих ограничений"));
                    Render(
                        p,
                        warnsOnly ? "Предупреждения игрока" : "Действующие ограничения",
                        rows,
                        name,
                        () => Card(p, t)
                    );
                });
            }))
            AdminHud.Notice(p, "Сервер занят. Повторите позже.");
    }

    private static void History(
        CCSPlayerController p,
        CCSPlayerController t,
        string? filter = null,
        int page = 1
    )
    {
        if (!Allowed(p, "css_history", "@css/kick") || !t.IsValid || !p.CanTarget(t))
            return;
        var session = Runtime.Sessions.Get(p.Slot);
        var targetSession = Runtime.Sessions.Get(t.Slot);
        var steamId = t.SteamID;
        var name = t.PlayerName;
        Render(p, "История: загрузка", Array.Empty<HudRow>(), name, () => Card(p, t));
        var view = Views.GetValueOrDefault(p.Slot);
        var surfaceVersion = AdminHud.Version(p);
        if (!Runtime.TryQueueDb("hud-history", async ct =>
            {
                var result = await PlayerManager.GetPenaltyHistoryPage(
                    steamId,
                    filter,
                    page,
                    8,
                    ct
                );
                await Runtime.OnGameThread(() =>
                {
                    if (
                        !Runtime.Sessions.IsCurrent(session)
                        || !Runtime.Sessions.IsCurrent(targetSession)
                        || Views.GetValueOrDefault(p.Slot) != view
                        || AdminHud.Version(p) != surfaceVersion
                        || !Allowed(p, "css_history", "@css/kick")
                        || !p.CanTarget(t)
                    )
                        return;
                    var rows = result
                        .Rows.Select(r => new HudRow(
                            $"{r.Type} · {r.Status} · {HudRules.DurationLabel(r.Duration)}",
                            null,
                            $"{r.Reason} · {r.Admin_Name} · {r.Created}"
                        ))
                        .ToList();
                    if (rows.Count == 0)
                        rows.Add(new("Записей нет"));
                    if (result.Page > 1)
                        rows.Add(
                            new("Предыдущая страница", () => History(p, t, filter, result.Page - 1))
                        );
                    if (result.Page < result.Pages)
                        rows.Add(
                            new("Следующая страница", () => History(p, t, filter, result.Page + 1))
                        );
                    foreach (
                        var (key, title) in new[]
                        {
                            ("bans", "Баны"),
                            ("silences", "Муты голоса и чата"),
                            ("warns", "Предупреждения"),
                        }
                    )
                        rows.Add(new(title, () => History(p, t, key)));
                    Render(
                        p,
                        "История наказаний",
                        rows,
                        $"{name} · всего {result.Total} · страница {result.Page}/{result.Pages}",
                        () => Card(p, t)
                    );
                });
            }))
            AdminHud.Notice(p, "Сервер занят. Повторите позже.");
    }

    private static void Team(CCSPlayerController p, CCSPlayerController t)
    {
        var rows = new List<HudRow>();
        foreach (
            var (code, title) in new[]
            {
                ("ct", "Защита"),
                ("tt", "Атака"),
                ("spec", "Наблюдатели"),
            }
        )
            Add(
                rows,
                p,
                "team",
                title,
                "@css/kick",
                () => Send(p, "team", "#" + t.UserId, code),
                target: t
            );
        Render(p, "Сменить команду", TargetRows(p, t, rows), t.PlayerName, () => Card(p, t));
    }

    private static void Who(CCSPlayerController p, CCSPlayerController t)
    {
        if (!Allowed(p, "css_who", "@css/generic") || !t.IsValid || !p.CanTarget(t))
            return;
        var admin = AdminManager.GetPlayerAdminData(new SteamID(t.SteamID));
        var steam = new SteamID(t.SteamID);
        var rows = new List<HudRow>
        {
            new("SteamID64", null, t.SteamID.ToString()),
            new("SteamID2", null, steam.SteamId2),
            new("Иммунитет", null, AdminManager.GetPlayerImmunity(t).ToString()),
            new("Группы", null, admin == null ? "Игрок" : string.Join(", ", admin.Groups)),
            new("Флаги", null, admin == null ? "Нет" : string.Join(", ", admin._flags)),
            new("Ping", null, t.Ping.ToString()),
        };
        Render(p, "Сведения об игроке", rows, t.PlayerName, () => Card(p, t));
    }

    private static void Actions(CCSPlayerController p, CCSPlayerController t)
    {
        var rows = new List<HudRow>();
        foreach (var team in new[] { "ct", "tt", "spec" })
            Add(
                rows,
                p,
                "team",
                "Перевести в " + team,
                "@css/kick",
                () => Send(p, "team", "#" + t.UserId, team),
                false,
                t
            );
        foreach (
            var (cmd, title, flag) in new[]
            {
                ("slay", "Убить в раунде", "@css/slay"),
                ("slap", "Ударить", "@css/slay"),
                ("goto", "Перейти к игроку", "@css/kick"),
                ("bring", "Перенести к себе", "@css/kick"),
            }
        )
            Add(rows, p, cmd, title, flag, () => Send(p, cmd, "#" + t.UserId), false, t);
        foreach (
            var (cmd, title, flag) in new[]
            {
                ("rename", "Изменить ник", "@css/kick"),
                ("prename", "Закрепить ник", "@css/ban"),
                ("psay", "Личное сообщение", "@css/chat"),
            }
        )
            Input(rows, p, cmd, title, flag, new[] { "#" + t.UserId }, false, t);
        Render(p, "Действия с игроком", TargetRows(p, t, rows), t.PlayerName, () => Card(p, t));
    }

    private static void FunHome(CCSPlayerController p)
    {
        if (!Allowed(p, "css_admin", "@css/generic", true) || !HudRoundMenu.Installed)
            return;
        Render(
            p,
            "Развлечения",
            new[]
            {
                new HudRow("Игровые эффекты", () => Players(p, "fun")),
                new HudRow("Кастомные раунды", () => HudRoundMenu.Open(p, () => FunHome(p))),
            },
            "Только куратор и выше",
            () => Show(p)
        );
    }

    private static void Fun(CCSPlayerController p, CCSPlayerController t)
    {
        var rows = new List<HudRow>();
        foreach (
            var (cmd, title, flag) in new[]
            {
                ("noclip", "Полёт", "@css/cheats"),
                ("god", "Бессмертие", "@css/cheats"),
                ("freeze", "Заморозить", "@css/slay"),
                ("unfreeze", "Разморозить", "@css/slay"),
                ("strip", "Убрать оружие", "@css/slay"),
            }
        )
            Add(rows, p, cmd, title, flag, () => Send(p, cmd, "#" + t.UserId), true, t);
        foreach (
            var (cmd, title, flag) in new[]
            {
                ("give", "Выдать оружие", "@css/cheats"),
                ("hp", "Задать здоровье", "@css/slay"),
                ("speed", "Изменить скорость", "@css/slay"),
                ("gravity", "Изменить гравитацию", "@css/slay"),
                ("money", "Выдать деньги", "@css/slay"),
                ("resize", "Изменить размер", "@css/slay"),
            }
        )
            Input(rows, p, cmd, title, flag, new[] { "#" + t.UserId }, true, t);
        Render(p, "Игровые эффекты", TargetRows(p, t, rows), t.PlayerName, () => FunHome(p));
    }

    private static bool DurationAllowed(CCSPlayerController p, string kind, int duration)
    {
        var cfg = CS2_SimpleAdmin.CurrentConfig.OtherSettings;
        if (kind is "silence" or "addsilence")
            return cfg.MaxMuteDuration <= 0
                || AdminManager.PlayerHasPermissions(p, "@css/permmute")
                || duration > 0 && duration <= cfg.MaxMuteDuration;
        return AdminManager.PlayerHasPermissions(p, "@css/permban")
            || duration > 0 && duration <= cfg.MaxBanDuration;
    }

    private static string RuleReason(HudRule rule) =>
        rule.Id
        + " "
        + new string(
            rule.Title.Take(220)
                .Select(c =>
                    char.IsControl(c) ? ' '
                    : c == '"' ? '”'
                    : c
                )
                .ToArray()
        );

    private static void Offline(CCSPlayerController p)
    {
        var rows = CS2_SimpleAdmin
            .HudDisconnected.OrderByDescending(x => x.DisconnectTime)
            .Select(x => new HudRow(
                x.Name,
                () => OfflineCard(p, x.SteamId.SteamId64, x.Name),
                x.DisconnectTime.ToString("g")
            ))
            .ToList();
        if (rows.Count == 0)
            rows.Add(new("Недавно вышедших игроков нет"));
        rows.InsertRange(0, [
            new("Онлайн", () => Players(p)) { Toolbar = true },
            new("Недавно вышли") { Toolbar = true, Selected = true },
            new("По SteamID", () => SteamIdPrompt(p, () => Offline(p))) { Toolbar = true },
        ]);
        Render(p, "Игроки", rows, "Админ-панель", () => Show(p));
    }

    private static void SteamIdPrompt(CCSPlayerController p, Action back) =>
        AdminHud.Prompt(
            p,
            "SteamID64 или STEAM_X:X:ID",
            text =>
            {
                if (!Helper.ValidateSteamId(text, out var steam) || steam == null)
                {
                    AdminHud.Notice(p, "Некорректный SteamID");
                    back();
                    return;
                }
                OfflineCard(p, steam.SteamId64, text);
            },
            back
        );

    private static void OfflineCard(CCSPlayerController p, ulong steam, string name)
    {
        if (!Allowed(p, "css_admin", "@css/generic") || !p.CanTarget(new SteamID(steam)))
            return;
        var rows = new List<HudRow>();
        foreach (
            var (cmd, title, flag) in new[]
            {
                ("addban", "Забанить", "@css/ban"),
                ("addsilence", "Замутить", "@css/chat"),
            }
        )
            if (Allowed(p, "css_" + cmd, flag))
                rows.Add(new(title, () => OfflinePenalty(p, steam, cmd, name)));
        foreach (
            var (cmd, title, flag) in new[]
            {
                ("unban", "Снять бан", "@css/unban"),
                ("unsilence", "Снять мут", "@css/chat"),
            }
        )
            if (Allowed(p, "css_" + cmd, flag, true))
                rows.Add(
                    new(title, () =>
                        Release(p, cmd, steam, name, () => OfflineCard(p, steam, name))
                    )
                );
        Add(
            rows,
            p,
            "unwarn",
            "Снять предупреждение",
            "@css/kick",
            () =>
            {
                if (p.CanTarget(new SteamID(steam)))
                    Send(p, "unwarn", steam.ToString());
            },
            true
        );
        rows.Add(new("История наказаний", () => OfflineHistory(p, steam, name)));
        Render(p, name, rows, steam.ToString(), () => Offline(p));
    }

    private static void OfflineHistory(
        CCSPlayerController p,
        ulong steam,
        string name,
        int page = 1
    )
    {
        if (!Allowed(p, "css_history", "@css/kick") || !p.CanTarget(new SteamID(steam)))
            return;
        var session = Runtime.Sessions.Get(p.Slot);
        Render(p, "История: загрузка", Array.Empty<HudRow>(), name, () =>
            OfflineCard(p, steam, name)
        );
        var view = Views.GetValueOrDefault(p.Slot);
        var version = AdminHud.Version(p);
        if (!Runtime.TryQueueDb("hud-offline-history", async ct =>
            {
                var result = await PlayerManager.GetPenaltyHistoryPage(steam, null, page, 8, ct);
                await Runtime.OnGameThread(() =>
                {
                    if (
                        !Runtime.Sessions.IsCurrent(session)
                        || Views.GetValueOrDefault(p.Slot) != view
                        || AdminHud.Version(p) != version
                        || !Allowed(p, "css_history", "@css/kick")
                        || !p.CanTarget(new SteamID(steam))
                    )
                        return;
                    var rows = result
                        .Rows.Select(r => new HudRow(
                            $"{r.Type} · {r.Status} · {HudRules.DurationLabel(r.Duration)}",
                            null,
                            $"{r.Reason} · {r.Admin_Name} · {r.Created}"
                        ))
                        .ToList();
                    if (rows.Count == 0)
                        rows.Add(new("Записей нет"));
                    if (result.Page > 1)
                        rows.Add(
                            new("Предыдущая страница", () =>
                                OfflineHistory(p, steam, name, result.Page - 1)
                            )
                        );
                    if (result.Page < result.Pages)
                        rows.Add(
                            new("Следующая страница", () =>
                                OfflineHistory(p, steam, name, result.Page + 1)
                            )
                        );
                    Render(
                        p,
                        "История наказаний",
                        rows,
                        $"{name} · {steam} · всего {result.Total}",
                        () => OfflineCard(p, steam, name)
                    );
                });
            }))
            AdminHud.Notice(p, "Сервер занят. Повторите позже.");
    }

    private static void OfflinePenalty(CCSPlayerController p, ulong steam, string cmd, string name)
    {
        var flag = cmd == "addban" ? "@css/ban" : "@css/chat";
        if (!Allowed(p, "css_" + cmd, flag) || !p.CanTarget(new SteamID(steam)))
            return;
        Render(
            p,
            "Причина",
            HudRules
                .For(cmd == "addban" ? "ban" : "silence")
                .Where(rule => HudRules.Times(rule).Any(d => DurationAllowed(p, cmd, d)))
                .Select(rule => new HudRow(rule.Id + " " + rule.Title, () =>
                {
                    void ShowDuration() => Render(
                        p,
                        "Срок",
                        HudRules
                            .Times(rule)
                            .Where(d => DurationAllowed(p, cmd, d))
                            .Select(d => new HudRow(HudRules.DurationLabel(d), () =>
                                Confirm(
                                    p,
                                    cmd,
                                    flag,
                                    $"{name} · {HudRules.DurationLabel(d)} · {rule.Id}",
                                    () =>
                                    {
                                        if (p.CanTarget(new SteamID(steam)))
                                            Send(
                                                p,
                                                cmd,
                                                steam.ToString(),
                                                d.ToString(),
                                                RuleReason(rule)
                                            );
                                    },
                                    ShowDuration,
                                    policy: rule,
                                    actionTitle: PenaltyLabel(cmd, d),
                                    details: PenaltyDetails($"{name} · {steam}", d, rule),
                                    completed: () => OfflineCard(p, steam, name)
                                )
                            )).Prepend(new HudRow(rule.Title, Detail: rule.Text)),
                        name,
                        () => OfflinePenalty(p, steam, cmd, name)
                    );
                    ShowDuration();
                }))
                .DefaultIfEmpty(new HudRow("Основания не настроены или устарели")),
            HudRules.SourceLabel,
            () => OfflineCard(p, steam, name)
        );
    }

    private static void ServerMenu(CCSPlayerController p)
    {
        var rows = new List<HudRow>();
        foreach (
            var (section, title) in new[]
            {
                ("server", "Настройки матча"),
                ("chat", "Игровая связь"),
                ("expert", "Служебные команды"),
            }
        )
            if (
                HudActions.All.Any(a =>
                    a.Section == section && Allowed(p, "css_" + a.Key, a.Permission, a.Curator)
                )
            )
                rows.Add(new(title, () => ServerActions(p, section, title)));
        if (
            Allowed(p, "css_admin", "@css/generic", true)
            && CS2_SimpleAdmin.CurrentConfig.CustomServerCommands.Any(c =>
                c.DisplayName.Length > 0 && c.Command.Length > 0 && Allowed(p, "", c.Flag, true)
            )
        )
            rows.Add(new("Команды сервера", () => CustomServer(p)));
        Render(p, "Сервер", rows, Server.MapName, () => Show(p));
    }

    private static void ServerActions(CCSPlayerController p, string section, string title)
    {
        var rows = new List<HudRow>();
        foreach (var action in HudActions.All.Where(a => a.Section == section))
        {
            var cmd = action.Key;
            if (cmd is "map" or "wsmap" or "vote" or "cvar" or "rcon" or "say" or "csay" or "hsay")
                Input(
                    rows,
                    p,
                    cmd,
                    action.Label,
                    action.Permission,
                    Array.Empty<string>(),
                    action.Curator
                );
            else
                Add(
                    rows,
                    p,
                    cmd,
                    action.Label,
                    action.Permission,
                    () => Send(p, cmd),
                    action.Curator
                );
        }
        Render(p, title, rows, Server.MapName, () => ServerMenu(p));
    }

    private static void CustomServer(CCSPlayerController p)
    {
        var rows = new List<HudRow>();
        foreach (var custom in CS2_SimpleAdmin.CurrentConfig.CustomServerCommands)
        {
            if (
                string.IsNullOrWhiteSpace(custom.DisplayName)
                || string.IsNullOrWhiteSpace(custom.Command)
                || !Allowed(p, "", custom.Flag, true)
            )
                continue;
            rows.Add(
                new(custom.DisplayName, () =>
                    Confirm(
                        p,
                        "",
                        custom.Flag,
                        custom.DisplayName,
                        () =>
                        {
                            if (
                                !CS2_SimpleAdmin.CurrentConfig.CustomServerCommands.Contains(custom)
                                || !Allowed(p, "", custom.Flag, true)
                            )
                            {
                                AdminHud.Notice(p, "Команда сервера или права изменились");
                                return;
                            }
                            Helper.TryLogCommandOnDiscord(p, custom.Command);
                            if (custom.ExecuteOnClient)
                                p.ExecuteClientCommandFromServer(custom.Command);
                            else
                                Server.ExecuteCommand(custom.Command);
                        },
                        () => ServerMenu(p),
                        true
                    )
                )
            );
        }
        if (rows.Count == 0)
            rows.Add(new("Нет доступных команд сервера"));
        Render(p, "Команды сервера", rows, "Конфигурация этого сервера", () => ServerMenu(p));
    }

    private static void Help(CCSPlayerController p)
    {
        var rows = HudActions
            .All.Where(a =>
                (
                    a.Section != "effect" && a.Key is not ("customround" or "roundvote")
                    || HudRoundMenu.Installed
                )
                && a.Permission != "voter"
                && Allowed(p, "css_" + a.Key, a.Permission, a.Curator)
            )
            .Select(a => new HudRow(
                a.Label + (a.Section == "offline" ? " по SteamID" : ""),
                null,
                $"В чате: !{a.Key}{(a.Target ? "" : a.Example.Length == 0 ? "" : " " + a.Example)}\nВ консоли: css_{a.Key}{(a.Example.Length == 0 ? "" : " " + a.Example)}"
            ))
            .ToList();
        if (HasModules(p))
            rows.Add(new("Расширения", () => Modules(p)));
        Render(
            p,
            "Справка по командам",
            rows,
            "Короткая команда в чате открывает выбор игрока.",
            () => Show(p)
        );
    }

    public static bool HandleBareCommand(
        CCSPlayerController p,
        CounterStrikeSharp.API.Modules.Commands.CommandInfo command
    )
    {
        if (!AdminHud.Configured || command.ArgCount != 1)
            return false;
        return HandleShortcut(p, command.GetArg(0));
    }

    internal static bool HandleShortcut(CCSPlayerController p, string alias)
    {
        var key = RegisterCommands.HudKeys.GetValueOrDefault(alias, alias);
        if (key.StartsWith("css_"))
            key = key[4..];
        if (key is "players" or "disconnected" or "adminhelp")
        {
            var permission = key == "disconnected" ? "@css/kick" : "@css/generic";
            if (Allowed(p, "css_" + key, permission))
            {
                if (key == "players")
                    Players(p);
                else if (key == "disconnected")
                    Offline(p);
                else
                    Help(p);
            }
            else
                AdminHud.Notice(p, "Недостаточно прав");
            return true;
        }
        var action = HudActions.All.FirstOrDefault(a => a.Key == key && a.Target);
        if (action == null)
            return false;
        // css_penalties remains a public self-service command for ordinary players.
        if (key == "penalties" && !Allowed(p, "css_penalties", "@css/kick"))
            return false;
        if (Allowed(p, "css_" + key, action.Permission, action.Curator))
            Players(p, key);
        else
            AdminHud.Notice(p, "Недостаточно прав");
        return true;
    }

    private static void TargetAction(CCSPlayerController p, CCSPlayerController t, string key)
    {
        var action = HudActions.All.FirstOrDefault(a => a.Key == key);
        if (
            action == null
            || !Allowed(p, "css_" + key, action.Permission, action.Curator)
            || !t.IsValid
            || !p.CanTarget(t)
        )
            return;
        if (key is "silence" or "warn" or "kick" or "ban")
        {
            Penalty(p, t, key);
            return;
        }
        if (key == "history")
        {
            History(p, t);
            return;
        }
        if (key is "warns" or "penalties")
        {
            Active(p, t, key == "warns");
            return;
        }
        if (key == "who")
        {
            Who(p, t);
            return;
        }
        if (key == "team")
        {
            Team(p, t);
            return;
        }
        if (key is "unban" or "unsilence")
        {
            Release(p, key, t.SteamID, t.PlayerName, () => Card(p, t), t);
            return;
        }
        if (action.Section == "release")
        {
            Confirm(
                p,
                key,
                action.Permission,
                t.PlayerName,
                () => Send(p, key, t.SteamID.ToString()),
                () => Card(p, t),
                true,
                t
            );
            return;
        }
        var rows = new List<HudRow>();
        if (
            key
            is "rename"
                or "prename"
                or "psay"
                or "give"
                or "hp"
                or "speed"
                or "gravity"
                or "money"
                or "resize"
                or "slap"
                or "freeze"
        )
            Input(
                rows,
                p,
                key,
                action.Label,
                action.Permission,
                new[] { "#" + t.UserId },
                action.Curator,
                t
            );
        else
            Add(
                rows,
                p,
                key,
                action.Label,
                action.Permission,
                () => Send(p, key, "#" + t.UserId),
                action.Curator,
                t
            );
        Render(p, action.Label, TargetRows(p, t, rows), t.PlayerName, () => Players(p, key));
    }

    private static void Modules(CCSPlayerController p)
    {
        var rows = new List<HudRow>();
        foreach (
            var c in global::CS2_SimpleAdmin
                .Menus.MenuManager.Instance.GetMenuCategories()
                .Values.Where(c => c.Id is not ("players" or "server" or "admin" or "fun"))
        )
        {
            if (!Allowed(p, "", c.Permission))
                continue;
            rows.Add(new(global::CS2_SimpleAdmin.Menus.MenuManager.CategoryTitle(c, p), () =>
                {
                    if (
                        global::CS2_SimpleAdmin
                            .Menus.MenuManager.Instance.GetMenuCategories()
                            .TryGetValue(c.Id, out var current)
                        && ReferenceEquals(c, current)
                        && Allowed(p, "", c.Permission)
                    )
                        global::CS2_SimpleAdmin
                            .Menus.MenuManager.Instance.CreateCategoryMenuPublic(c, p)
                            .WithBackAction(_ => Modules(p))
                            .OpenMenu(p);
                }));
        }
        if (rows.Count == 0)
            rows.Add(new("Нет доступных внешних модулей"));
        Render(p, "Зарегистрированные модули", rows, "", () => Show(p));
    }

    private static void Input(
        List<HudRow> rows,
        CCSPlayerController p,
        string cmd,
        string title,
        string flag,
        string[] prefix,
        bool curator = false,
        CCSPlayerController? t = null
    )
    {
        if (!Allowed(p, "css_" + cmd, flag, curator))
            return;
        rows.Add(new(title, () =>
            {
                var actor = Runtime.Sessions.Get(p.Slot);
                var target = t == null ? null : Runtime.Sessions.Get(t.Slot);
                string[] fields = cmd switch
                {
                    "addadmin" =>
                    [
                        "SteamID администратора",
                        "Имя администратора",
                        "Флаги или группы через запятую",
                        "Иммунитет (число)",
                        "Срок в днях (0 — навсегда)",
                    ],
                    "addgroup" => ["Имя группы", "Флаги через запятую", "Иммунитет (число)"],
                    "cvar" => ["Имя переменной", "Новое значение"],
                    "vote" =>
                    [
                        "Вопрос голосования",
                        "Первый вариант ответа",
                        "Второй вариант ответа",
                    ],
                    _ => [title],
                };
                var values = new List<string>();
                var voteDone = false;
                void Next(int index)
                {
                    if (
                        !Runtime.Sessions.IsCurrent(actor)
                        || t != null && !Runtime.Sessions.IsCurrent(target)
                        || !Allowed(p, "css_" + cmd, flag, curator)
                    )
                    {
                        AdminHud.Notice(p, "Права или подключение изменились");
                        return;
                    }
                    if (index == fields.Length)
                    {
                        if (cmd == "vote" && !voteDone)
                        {
                            AdminHud.Prompt(
                                p,
                                "Ещё вариант ответа или «готово»",
                                answer =>
                                {
                                    if (answer.Equals("готово", StringComparison.OrdinalIgnoreCase))
                                        voteDone = true;
                                    else if (
                                        values
                                            .Skip(1)
                                            .Contains(answer, StringComparer.OrdinalIgnoreCase)
                                    )
                                    {
                                        AdminHud.Notice(p, "Такой вариант уже есть");
                                    }
                                    else
                                        values.Add(answer);
                                    Next(index);
                                },
                                () => Show(p)
                            );
                            return;
                        }
                        if (cmd == "rcon")
                        {
                            var line = HudRconText.Build(Registered("css_rcon"), values[0]);
                            if (line == null)
                            {
                                AdminHud.Notice(
                                    p,
                                    "Укажите одну команду с парными кавычками, без цепочек и переводов строк"
                                );
                                return;
                            }
                            Confirm(
                                p,
                                cmd,
                                flag,
                                values[0],
                                () => p.ExecuteClientCommandFromServer(line),
                                () => Show(p),
                                curator,
                                t
                            );
                            return;
                        }
                        var args = values.ToArray();
                        if (GroupCommands.Contains(cmd) && !GroupArgumentValid(cmd, args))
                        {
                            AdminHud.Notice(p, "Недопустимое значение");
                            return;
                        }
                        if (
                            HudCommandText.Build(
                                Registered("css_" + cmd),
                                prefix.Concat(args).ToArray()
                            ) == null
                        )
                        {
                            AdminHud.Notice(p, "Недопустимый символ в параметрах");
                            return;
                        }
                        Confirm(
                            p,
                            cmd,
                            flag,
                            string.Join(" · ", values),
                            () => Send(p, cmd, prefix.Concat(args).ToArray()),
                            () => Show(p),
                            curator,
                            t
                        );
                        return;
                    }
                    AdminHud.Prompt(
                        p,
                        fields[index],
                        text =>
                        {
                            if (cmd == "addadmin" && index == 4)
                            {
                                if (!int.TryParse(text, out var days) || days < 0 || days > 36500)
                                {
                                    AdminHud.Notice(p, "Укажите число дней от 0 до 36500");
                                    Next(index);
                                    return;
                                }
                                text = days == 0 ? "0" : days + "d";
                            }
                            if (
                                cmd == "vote"
                                && index >= 2
                                && values.Skip(1).Contains(text, StringComparer.OrdinalIgnoreCase)
                            )
                            {
                                AdminHud.Notice(p, "Такой вариант уже есть");
                                Next(index);
                                return;
                            }
                            values.Add(text);
                            Next(index + 1);
                        },
                        () => Show(p)
                    );
                }
                Next(0);
            }));
    }

    private static void Add(
        List<HudRow> rows,
        CCSPlayerController p,
        string cmd,
        string title,
        string flag,
        Action run,
        bool curator = false,
        CCSPlayerController? target = null,
        bool confirm = true
    )
    {
        if (!Allowed(p, "css_" + cmd, flag, curator))
            return;
        rows.Add(new(title, () =>
            {
                if (confirm)
                    Confirm(p, cmd, flag, title, run, () => Show(p), curator, target);
                else if (Allowed(p, "css_" + cmd, flag, curator))
                    run();
            }));
    }

    private static HudRow DetailRow(string title, string value) =>
        new(title, Detail: value) { KeyValue = true };

    private static List<HudRow> PenaltyDetails(string target, int? duration, HudRule rule)
    {
        var rows = new List<HudRow> { DetailRow("Цель", target) };
        if (duration is int minutes)
            rows.Add(DetailRow("Срок", HudRules.DurationLabel(minutes)));
        rows.Add(DetailRow("Причина", $"{rule.Id} · {rule.Title}"));
        if (duration.HasValue)
            rows.Add(DetailRow("Область", "Все серверы 4ill"));
        if (!string.IsNullOrWhiteSpace(rule.Text))
            rows.Add(new("Текст правила", Detail: rule.Text));
        return rows;
    }

    private static void Confirm(
        CCSPlayerController p,
        string cmd,
        string flag,
        string detail,
        Action run,
        Action back,
        bool curator = false,
        CCSPlayerController? target = null,
        HudRule? policy = null,
        string? actionTitle = null,
        List<HudRow>? details = null,
        Action? completed = null
    )
    {
        var session = Runtime.Sessions.Get(p.Slot);
        var targetSession = target == null ? null : Runtime.Sessions.Get(target.Slot);
        var targetId = target?.SteamID;
        var confirmTitle = actionTitle
            ?? HudActions.All.FirstOrDefault(a => a.Key == cmd)?.Label
            ?? "Выполнить команду";
        details ??=
        [
            DetailRow("Параметры",
                target == null || detail == target.PlayerName ? detail : $"{target.PlayerName} · {detail}")
        ];
        var after = completed ?? back;
        details.Add(
            new HudRow(
                confirmTitle,
                () =>
                {
                    if (
                        !Runtime.Sessions.IsCurrent(session)
                        || !Allowed(p, "css_" + cmd, flag, curator)
                        || target != null
                            && (
                                !target.IsValid
                                || target.SteamID != targetId
                                || !Runtime.Sessions.IsCurrent(targetSession)
                                || !p.CanTarget(target)
                            )
                    )
                    {
                        AdminHud.Notice(
                            p,
                            "Права или подключение изменились. Откройте меню заново."
                        );
                        return;
                    }
                    void Execute()
                    {
                        if (
                            !Runtime.Sessions.IsCurrent(session)
                            || !Allowed(p, "css_" + cmd, flag, curator)
                            || target != null
                                && (
                                    !Runtime.Sessions.IsCurrent(targetSession)
                                    || !p.CanTarget(target)
                                )
                        )
                            return;
                        if (policy != null && !HudRules.IsCurrent(policy))
                        {
                            Render(
                                p,
                                "Основание изменилось",
                                new[] { new HudRow("Выбрать заново", back) },
                                "Правило или сроки обновлены на сайте",
                                back
                            );
                            return;
                        }
                        Render(
                            p,
                            "Команда передана",
                            new[] { new HudRow("Вернуться", after) },
                            "Результат сообщает штатный обработчик SimpleAdmin",
                            after
                        );
                        run();
                    }
                    if (policy?.RuleId > 0)
                        SiteHud.RefreshRules(p, Execute);
                    else
                        Execute();
                },
                Danger: cmd
                    is "ban"
                        or "kick"
                        or "addban"
                        or "rcon"
                        or "rr"
                        or "map"
                        or "wsmap"
                        or "deladmin"
                        or "delgroup"
                        or "pluginsmanager"
            ) { Primary = true }
        );
        Render(p, "Подтверждение", details, confirmTitle, back);
    }

    private static void Send(CCSPlayerController p, string cmd, params string[] args)
    {
        var line = HudCommandText.Build(Registered("css_" + cmd), args);
        if (line == null)
        {
            AdminHud.Notice(p, "Недопустимый символ в параметрах");
            return;
        }
        p.ExecuteClientCommandFromServer(line);
    }
}
