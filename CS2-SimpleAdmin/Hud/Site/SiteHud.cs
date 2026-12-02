using System.Collections.Concurrent;
using System.Text.Json;
using CounterStrikeSharp.API;
using CounterStrikeSharp.API.Core;
using CounterStrikeSharp.API.Modules.Admin;
using CS2_SimpleAdmin.Infrastructure;

namespace CS2_SimpleAdmin.Hud.Site;

internal sealed record HudSiteLink(string Title, string Url);

internal sealed record HudSiteRuleAction(
    string Key,
    string Type,
    string Label,
    int[] Durations,
    string Hash,
    int Version,
    bool Current
);

internal sealed record HudSiteRule(
    int Id,
    string Section,
    string Text,
    string SourceHash,
    IReadOnlyList<HudSiteRuleAction> Actions,
    string Number
);

internal static class SiteHud
{
    private sealed class Recipient(PlayerSession session, CancellationToken token)
    {
        public PlayerSession Session = session;
        public CancellationTokenSource Stop = CancellationTokenSource.CreateLinkedTokenSource(
            token
        );
        public volatile int SiteRole = -1;
        public long HomeVersion;
        public DateTime NextBootstrap;
        public HudSiteLink[] Links = [];
        public long Cursor;
        public bool Toasts = true;
        public bool Initialized;
        public readonly HudSiteHomeData Home = new();
    }

    private static readonly ConcurrentDictionary<int, Recipient> Recipients = new();
    private static readonly Dictionary<int, int> Views = new(); // Game thread only.
    private static CancellationTokenSource? _stop;
    private static HudSiteClient? _client;
    private static RuntimeContext? _runtime;
    private static long _generation;
    private static long _dispatches,
        _nonemptyBatches;

    public static string Describe() =>
        $"HUD site: enabled={_client != null && _runtime?.IsCurrent == true} http_started={HudSiteClient.HttpStarted} dispatch={Interlocked.Read(ref _dispatches)} batches_nonempty={Interlocked.Read(ref _nonemptyBatches)}";

    private static HudSiteSchedule _schedule = new();
    private static JsonElement _closeReasons;
    // Null until the first successful response. An empty catalogue is a valid site policy.
    private static volatile HudSiteRule[]? _rulesSnapshot;
    public static IReadOnlyList<HudSiteRule>? RulesSnapshot => _rulesSnapshot;

    public static void Initialize(HudSiteOptions options)
    {
        Shutdown();
        if (!options.Enabled)
            return;
        try
        {
            _client = new(options);
        }
        catch (ArgumentException)
        {
            return;
        }
        _runtime = Runtime.Context;
        _stop = CancellationTokenSource.CreateLinkedTokenSource(_runtime.Token);
        _ = Poll(_client, _runtime, _stop.Token);
        _schedule = new();
        _ = RefreshReferences(_client, _runtime, _stop.Token);
    }

    public static void Shutdown()
    {
        Interlocked.Increment(ref _generation);
        _stop?.Cancel();
        _stop?.Dispose();
        _stop = null;
        _client?.Dispose();
        _client = null;
        foreach (var recipient in Recipients.Values)
            recipient.Stop.Cancel();
        Recipients.Clear();
        Views.Clear();
        _rulesSnapshot = null;
    }

    public static void Track(CCSPlayerController player)
    {
        var session = Runtime.Sessions.Get(player.Slot);
        if (session == null || session.SteamId == 0)
            return;
        if (!AdminManager.PlayerHasPermissions(player, "@css/generic"))
        {
            Untrack(player.Slot);
            return;
        }
        Recipients.AddOrUpdate(
            player.Slot,
            _ => new(session, _stop?.Token ?? default),
            (_, old) =>
            {
                if (ReferenceEquals(old.Session, session))
                    return old;
                old.Stop.Cancel();
                return new(session, _stop?.Token ?? default);
            }
        );
    }

    public static void RefreshRecipients()
    {
        foreach (var player in Utilities.GetPlayers())
            if (player.IsValid && !player.IsBot && !player.IsHLTV)
                Track(player);
    }

    public static void ResetMap()
    {
        foreach (var recipient in Recipients.Values)
            recipient.Stop.Cancel();
        Recipients.Clear();
        Views.Clear();
        Interlocked.Increment(ref _generation);
    }

    public static void Untrack(int slot)
    {
        if (Recipients.TryRemove(slot, out var recipient))
            recipient.Stop.Cancel();
        Views.Remove(slot);
    }

    public static void AddMainRows(CCSPlayerController player, List<HudRow> rows, Action back)
    {
        if (_client == null)
            return;
        Track(player);
        Recipients.TryGetValue(player.Slot, out var recipient);
        if (recipient?.SiteRole < 2 || recipient == null)
        {
            if (recipient?.SiteRole == -1)
                rows.Add(new("Доступ сайта", Detail: "Проверяем права…"));
            return;
        }
        if (_client.HasPending(player.SteamID.ToString()))
            rows.Add(new("Сверить ожидающее действие", () => Reconcile(player, back)));
        rows.Add(CreateInboxRow(player, recipient, back));
        rows.Insert(1, new HudRow("Репорты", () => ReportsHome(player, back), Icon: "report_server")
        {
            Featured = true,
            Badge = recipient.Home.Available >= 0 ? recipient.Home.Available : null,
        });
        rows.AddRange([
            new HudRow(
                "Команда",
                () => Team(player, back),
                Icon: "team_team"
            ) { Badge = recipient.Home.ChatUnread > 0 ? recipient.Home.ChatUnread : null },
            new HudRow(
                "Репорты за неделю",
                Detail: string.IsNullOrEmpty(recipient.Home.WeekSummary)
                    ? "Обновляется…"
                    : recipient.Home.WeekProgressPercent.HasValue
                        ? recipient.Home.WeekCaption
                        : recipient.Home.WeekSummary,
                Summary: true
            )
            {
                ProgressPercent = recipient.Home.WeekProgressPercent,
                Trailing = recipient.Home.WeekProgressLabel,
            },
        ]);
    }

    private static HudRow CreateInboxRow(CCSPlayerController player, Recipient recipient, Action back) =>
        new("Уведомления · " + recipient.Home.Unread, () => Notifications(player, back), Notifications: true)
        {
            Badge = recipient.Home.Unread,
        };

    internal static HudRow? InboxRow(CCSPlayerController player, Action back) =>
        AdminHud.Available && _client != null
        && Recipients.TryGetValue(player.Slot, out var recipient) && recipient.SiteRole >= 2
            ? CreateInboxRow(player, recipient, back)
            : null;

    public static void HomeShown(CCSPlayerController player)
    {
        if (Recipients.TryGetValue(player.Slot, out var recipient))
            recipient.HomeVersion = AdminHud.Version(player);
    }

    private static void Reconcile(CCSPlayerController p, Action back) =>
        Request(p, "pending.reconcile", null, data =>
            Show(
                p,
                "Результат подтверждён",
                [new("Продолжить", back)],
                data.TryGetProperty("punishment", out var punishment)
                && Text(punishment, "status") is "failed" or "unknown"
                    ? "Репорт закрыт, результат наказания не подтверждён. Проверьте отдельно."
                    : "Сайт вернул сохранённый результат операции",
                back
            )
        );

    private static void ReportsHome(CCSPlayerController p, Action back) =>
        Show(
            p,
            "Репорты",
            [
                new("Очередь", () => Reports(p, () => ReportsHome(p, back))),
                new("Мои проверки", () => Reports(p, () => ReportsHome(p, back), "mine")),
                new("Мои решения", () => Reports(p, () => ReportsHome(p, back), "closed")),
            ],
            back: back
        );

    private static void Team(CCSPlayerController p, Action back)
    {
        var rows = new List<HudRow>
        {
            new("Админский чат", () => Chat(p, () => Team(p, back))),
            new("Уведомления", () => Notifications(p, () => Team(p, back))),
            new("Мои предупреждения", () => Warnings(p, () => Team(p, back))),
        };
        if (Recipients.TryGetValue(p.Slot, out var recipient))
            rows.AddRange(
                recipient.Links.Select(link => Link(p, link.Title, link.Url, () => Team(p, back)))
            );
        Show(p, "Команда", rows, "Разделы сайта по вашей роли", back);
    }

    internal static bool SafeResourceUrl(string value) =>
        !value.Any(char.IsControl)
        && Uri.TryCreate(value, UriKind.Absolute, out var uri)
        && uri.Scheme == "https"
        && uri.Host.Equals("4ill.ru", StringComparison.OrdinalIgnoreCase)
        && string.IsNullOrEmpty(uri.UserInfo);

    private static HudRow Link(CCSPlayerController p, string title, string url, Action back) =>
        new(
            title,
            SafeResourceUrl(url)
                ? () =>
                {
                    p.PrintToChat(url);
                    p.PrintToConsole(url);
                    back();
                }
                : null,
            SafeResourceUrl(url) ? "Вывести ссылку в личный чат и консоль" : "Ссылка недоступна"
        );

    private static string Date(JsonElement data, string field) =>
        Id(data, field) > 0
            ? DateTimeOffset
                .FromUnixTimeSeconds(Id(data, field))
                .UtcDateTime.ToString("dd.MM.yyyy HH:mm 'UTC'")
            : "—";

    private static string ServerLabel(JsonElement data, bool includeMap = true) =>
        data.TryGetProperty("server", out var server)
            ? Text(server, "name")
                + " · "
                + Text(server, "address")
                + (
                    !includeMap || Text(server, "current_map") == ""
                        ? ""
                        : " · сейчас " + Text(server, "current_map")
                )
            : "";

    private static void Show(
        CCSPlayerController player,
        string title,
        IEnumerable<HudRow> rows,
        string context = "",
        Action? back = null
    )
    {
        var session = Runtime.Sessions.Get(player.Slot);
        var gate = new HudSiteScreenGate();
        Action Guard(Action action) =>
            () =>
            {
                if (gate.TryConsume(AdminHud.Version(player), Runtime.Sessions.IsCurrent(session)))
                    action();
            };
        var viewRows = rows;
        if (InboxRow(player, () => Show(player, title, viewRows, context, back)) is { } inbox)
            rows = rows.Append(inbox);
        AdminHud.Show(
            player,
            title,
            rows.Select(row => row with { Select = row.Select == null ? null : Guard(row.Select) }),
            context,
            back == null ? null : Guard(back)
        );
        gate.Bind(AdminHud.Version(player));
    }

    private static string Text(JsonElement item, string key, string fallback = "") =>
        item.ValueKind == JsonValueKind.Object && item.TryGetProperty(key, out var value)
            ? value.ToString()
            : fallback;

    private static long Id(JsonElement item, string key = "id") =>
        long.TryParse(Text(item, key), out var id) ? id : 0;

    private static IEnumerable<JsonElement> Items(JsonElement data, string key) =>
        data.ValueKind == JsonValueKind.Object
        && data.TryGetProperty(key, out var list)
        && list.ValueKind == JsonValueKind.Array
            ? list.EnumerateArray().ToArray()
            : [];

    private static Dictionary<string, object?> Args(params (string, object?)[] entries) =>
        entries.ToDictionary(x => x.Item1, x => x.Item2);

    private static void Request(
        CCSPlayerController player,
        string action,
        Dictionary<string, object?>? args,
        Action<JsonElement> show
    )
    {
        var client = _client;
        var runtime = _runtime;
        var session = Runtime.Sessions.Get(player.Slot);
        if (
            client == null
            || runtime == null
            || session == null
            || !Recipients.TryGetValue(player.Slot, out var recipient)
            || recipient.SiteRole < 2
            || !AdminManager.PlayerHasPermissions(player, "@css/generic")
        )
            return;
        var revision = Views.GetValueOrDefault(player.Slot) + 1;
        Views[player.Slot] = revision;
        var generation = _generation;
        var token = recipient.Stop.Token;
        Show(player, "Загрузка…", [], "4ill");
        var screenVersion = AdminHud.Version(player);
        _ = Task.Run(Run, token);
        async Task Run()
        {
            JsonElement result = default;
            string? error = null;
            try
            {
                result = await client
                    .Call(action, session.SteamId.ToString(), args, token)
                    .ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                return;
            }
            catch (HudSitePendingException)
            {
                error =
                    "Результат пока неизвестен. Сверьте исходную операцию: новый request_id не создаётся.";
            }
            catch (Exception)
            {
                error =
                    "Не удалось получить результат. Действие могло сохраниться: обновите просмотр перед повтором.";
            }
            try
            {
                await runtime
                    .PostAsync(() =>
                    {
                        Interlocked.Increment(ref _dispatches);
                        if (
                            recipient.SiteRole < 2
                            || recipient.Stop.IsCancellationRequested
                            || generation != _generation
                            || !Runtime.Sessions.IsCurrent(session)
                            || Views.GetValueOrDefault(session.Slot) != revision
                        )
                            return;
                        var current = Utilities.GetPlayerFromSlot(session.Slot);
                        if (
                            current == null
                            || !current.IsValid
                            || AdminHud.Version(current) != screenVersion
                            || !AdminManager.PlayerHasPermissions(current, "@css/generic")
                        )
                            return;
                        if (error != null)
                        {
                            var errors = new List<HudRow>
                            {
                                new("Главное меню", () =>
                                    global::CS2_SimpleAdmin.Hud.Game.GameHud.Show(current)
                                ),
                            };
                            if (client.HasPending(session.SteamId.ToString()))
                                errors.Insert(
                                    0,
                                    new("Сверить ожидающее действие", () =>
                                        Reconcile(current, () =>
                                            global::CS2_SimpleAdmin.Hud.Game.GameHud.Show(current)
                                        )
                                    )
                                );
                            Show(current, "Сайт 4ill", errors, error);
                        }
                        else
                        {
                            try
                            {
                                show(result);
                            }
                            catch (Exception)
                            {
                                Show(
                                    current,
                                    "Сайт 4ill",
                                    [
                                        new("Главное меню", () =>
                                            global::CS2_SimpleAdmin.Hud.Game.GameHud.Show(current)
                                        ),
                                    ],
                                    "Ответ сайта не соответствует версии клиента."
                                );
                            }
                        }
                    })
                    .ConfigureAwait(false);
            }
            catch (OperationCanceledException) { }
        }
    }

    private static void Reports(CCSPlayerController p, Action back, string scope = "active") =>
        Request(p, "reports.list", Args(("scope", scope)), d =>
        {
            var rows = Items(d, "reports")
                .Select(r => new HudRow(
                    $"#{Id(r)} {Text(r, "name_intruder")}",
                    () => Report(p, Id(r), () => Reports(p, back, scope)),
                    Text(r, "reason")
                        + " · "
                        + Text(r, "name_author")
                        + " · "
                        + Date(r, "time_open")
                ))
                .ToList();
            if (scope != "closed")
                rows.Insert(
                    0,
                    new("Взять следующий", () =>
                        Request(p, "reports.take", Args(("report_id", 0)), r =>
                        {
                            if (Id(r, "report_id") > 0)
                                Report(p, Id(r, "report_id"), () => Reports(p, back));
                            else
                                Show(
                                    p,
                                    "Очередь проверок",
                                    [new("Обновить", () => Reports(p, back))],
                                    "Сейчас нет доступной проверки",
                                    back
                                );
                        })
                    )
                );
            Show(p, "Репорты", rows, ServerLabel(d), back);
        });

    private static void Report(CCSPlayerController p, long id, Action back) =>
        Request(p, "reports.view", Args(("report_id", id)), d =>
        {
            if (_closeReasons.ValueKind != JsonValueKind.Array)
            {
                Request(p, "bootstrap", null, boot =>
                {
                    _closeReasons = boot.GetProperty("close_reasons").Clone();
                    Report(p, id, back);
                });
                return;
            }
            var report = d.GetProperty("report");
            var map = d.TryGetProperty("server", out var server) ? Text(server, "current_map", "—") : "—";
            var closed = Id(report, "status") == 2;
            var header = new HudRow[]
            {
                new("Карта сейчас", Detail: map) { KeyValue = true },
                new("Автор · время", Detail: Text(report, "name_author") + " · " + Date(report, "time_open")) { KeyValue = true },
                new("Игрок", Detail: Text(report, "name_intruder")) { KeyValue = true },
                new("Причина", Detail: Text(report, "reason")) { KeyValue = true },
            };
            var rows = header.ToList();
            var notes = Items(d, "notes").ToArray();
            if (closed)
            {
                rows.Add(new("Итог проверки", Detail: Text(report, "comm")));
                rows.Add(new("Завершён", Detail: Date(report, "time_close")));
                rows.Add(new("Доказательство", Detail: Text(report, "video")));
            }
            else
            {
                if (Id(report, "status") == 0)
                    rows.Add(new("Взять в работу", () =>
                        Request(p, "reports.take", Args(("report_id", id)), _ => Report(p, id, back))
                    ));
                rows.Add(new("Заметка о проверке", () =>
                    AdminHud.Prompt(
                        p,
                        "Заметка о проверке",
                        text => Request(p, "reports.note", Args(("report_id", id), ("note", text)), _ =>
                            Report(p, id, back)
                        ),
                        () => Report(p, id, back)
                    ),
                    notes.Length == 0 ? "" : Text(notes[^1], "note")
                ));
                rows.Add(new HudRow("Вынести решение", () => Decisions(p, id, d, () => Report(p, id, back)))
                {
                    Primary = true,
                });
            }
            rows.Add(Link(p, "Карточка и доказательства на сайте ↗", Text(d, "url"), () =>
                Report(p, id, back)
            ));

            if (!closed || notes.Length > 0 || d.TryGetProperty("progress", out _))
                rows.Add(new("Прогресс проверки", () =>
                {
                    var history = new List<HudRow>();
                    if (!closed)
                    {
                        history.Add(new("Подтвердить запись проверки", () =>
                            Show(
                                p,
                                "Запись действительно включена?",
                                [new HudRow("Подтвердить", () =>
                                    Request(
                                        p,
                                        "reports.progress",
                                        Args(("report_id", id), ("recording_confirmed", true)),
                                        _ => Report(p, id, back)
                                    )
                                ) { Primary = true }],
                                "Подтверждайте только после начала записи",
                                () => Report(p, id, back)
                            )
                        ));
                        history.Add(new("SteamID проверен", () =>
                            Request(
                                p,
                                "reports.progress",
                                Args(("report_id", id), ("steamid_verified", true)),
                                _ => Report(p, id, back)
                            )
                        ));
                    }
                    if (d.TryGetProperty("progress", out var progress) && progress.ValueKind == JsonValueKind.Object)
                    {
                        history.Add(new("Запись подтверждена", Detail: Date(progress, "recording_confirmed_at")) { KeyValue = true });
                        history.Add(new("SteamID проверен", Detail: Date(progress, "steamid_verified_at")) { KeyValue = true });
                        history.Add(new("Доказательство", Detail: Text(progress, "evidence_url")) { KeyValue = true });
                        history.Add(new("Обновлено", Detail: Date(progress, "updated_at")) { KeyValue = true });
                        history.Add(new("Завершено", Detail: Date(progress, "completed_at")) { KeyValue = true });
                    }
                    history.AddRange(notes.Select(note => new HudRow(
                        "Заметка · " + Text(note, "steam_id"), Detail: Text(note, "note")
                    )));
                    Show(p, "Прогресс проверки", history, $"Репорт #{id}", () => Report(p, id, back));
                }));
            Show(
                p,
                $"Репорт #{id}",
                rows,
                ServerLabel(d, includeMap: false)
                    + (
                        Text(d, "requires_evidence") == "True"
                            ? " · Доказательство обязательно"
                            : ""
                    ),
                back
            );
        });

    private static void Decisions(CCSPlayerController p, long id, JsonElement report, Action back)
    {
        Show(
            p,
            "Исход проверки",
            (
                _closeReasons.ValueKind == JsonValueKind.Array
                    ? _closeReasons.EnumerateArray().ToArray()
                    : []
            ).Select(reason => new HudRow(Text(reason, "name"), () =>
                AdminHud.Prompt(
                    p,
                    "Комментарий к решению",
                    comment =>
                        AdminHud.Prompt(
                            p,
                            Text(report, "requires_evidence")
                                .Equals("True", StringComparison.OrdinalIgnoreCase)
                                ? "Ссылка на обязательное видео"
                                : "Ссылка на доказательство (или -)",
                            evidence =>
                                Resolution(
                                    p,
                                    id,
                                    Id(reason),
                                    comment,
                                    evidence == "-" ? "" : evidence,
                                    null,
                                    back
                                ),
                            back
                        ),
                    back
                )
            )),
            "Допустимые исходы сайта",
            back
        );
    }

    private static void Resolution(
        CCSPlayerController p,
        long id,
        long reason,
        string comment,
        string evidence,
        object? punishment,
        Action back
    )
    {
        void Submit() =>
            Request(
                p,
                "reports.resolve",
                Args(
                    ("report_id", id),
                    ("close_reason_id", reason),
                    ("comment", comment),
                    ("evidence_url", evidence),
                    ("punishment", punishment)
                ),
                result =>
                {
                    var status = result.TryGetProperty("punishment", out var applied)
                        ? Text(applied, "status")
                        : "not_requested";
                    Show(
                        p,
                        "Решение сохранено",
                        [new("Открыть итог", () => Report(p, id, back))],
                        status is "failed" or "unknown"
                                ? "Репорт закрыт. Результат наказания не подтверждён: проверьте отдельно."
                            : status == "applied" ? "Репорт закрыт · наказание выдано"
                            : "Репорт закрыт · без наказания",
                        back
                    );
                }
            );
        var rows = new List<HudRow>
        {
            new(
                punishment == null ? "Закрыть без наказания" : "Подтвердить решение и наказание",
                Submit
            ),
        };
        if (punishment == null)
            foreach (var type in new[] { "ban", "silence" })
                rows.Add(
                    new(type == "ban" ? "Добавить бан" : "Добавить мут+гаг", () =>
                        AdminHud.Prompt(
                            p,
                            "Причина наказания",
                            text =>
                                Show(
                                    p,
                                    "Срок наказания",
                                    new[] { 60, 1440, 10080, 43200, 0 }.Select(
                                        minutes => new HudRow(
                                            minutes == 0 ? "Навсегда" : minutes + " мин",
                                            () =>
                                                Resolution(
                                                    p,
                                                    id,
                                                    reason,
                                                    comment,
                                                    evidence,
                                                    new
                                                    {
                                                        type,
                                                        minutes,
                                                        reason = text,
                                                    },
                                                    back
                                                )
                                        )
                                    ),
                                    "Проверьте цель и срок",
                                    back
                                ),
                            back
                        )
                    )
                );
        var summary = "Без наказания";
        if (punishment != null)
        {
            var parameters = JsonSerializer.SerializeToElement(punishment);
            summary =
                (Text(parameters, "type") == "ban" ? "Бан" : "Мут+гаг")
                + " · "
                + (
                    Id(parameters, "minutes") == 0
                        ? "навсегда"
                        : Text(parameters, "minutes") + " мин"
                )
                + " · "
                + Text(parameters, "reason");
        }
        Show(
            p,
            "Подтвердить решение · #" + id,
            rows,
            summary + " · " + comment + " · " + evidence,
            back
        );
    }

    private static void Chat(CCSPlayerController p, Action back) =>
        Request(p, "messages.list", Args(("after_id", 0)), d =>
        {
            var rows = new List<HudRow>
            {
                new HudRow("Написать", () => Compose(p, null, () => Chat(p, back))) { Primary = true },
            };
            rows.AddRange(
                Items(d, "messages")
                    .Select(message => new HudRow(
                        Text(message, "steam_id"),
                        () =>
                        {
                            var actions = new List<HudRow>
                            {
                                new("Ответить", () => Compose(p, Id(message), () => Chat(p, back))),
                            };
                            if (Text(message, "attachment_url") != "")
                                actions.Add(
                                    Link(
                                        p,
                                        "Вложение · " + Text(message, "attachment_name"),
                                        Text(message, "attachment_url"),
                                        () => Chat(p, back)
                                    )
                                );
                            Show(
                                p,
                                Text(message, "steam_id"),
                                actions,
                                Text(message, "reply_message") + "\n" + Text(message, "message"),
                                () => Chat(p, back)
                            );
                        },
                        Text(message, "message")
                    ))
            );
            rows.Add(
                new("Прочитать ленту", () =>
                    Request(p, "messages.read", Args(("through_id", Id(d, "next_cursor"))), _ =>
                        Chat(p, back)
                    )
                )
            );
            rows.Add(new("Обновить ленту", () => Chat(p, back)));
            Show(p, "Админский чат", rows, "4ill · Администрация", back);
        });

    private static void Compose(CCSPlayerController p, long? reply, Action back) =>
        AdminHud.Prompt(
            p,
            "Сообщение команде",
            text =>
                Show(
                    p,
                    "Отправить сообщение?",
                    [
                        new("Отправить", () =>
                            Request(
                                p,
                                "messages.send",
                                Args(("message", text), ("reply_to_id", reply)),
                                _ => back()
                            )
                        ),
                    ],
                    text,
                    back
                ),
            back
        );

    private static void Notifications(CCSPlayerController p, Action back) =>
        Request(p, "notifications.list", null, d =>
        {
            if (Recipients.TryGetValue(p.Slot, out var owner))
                owner.Home.ApplyNotifications(d);
            var rows = Items(d, "notifications")
                .Select(n => new HudRow(
                    Text(n, "title"),
                    () =>
                    {
                        var actions = new List<HudRow>
                        {
                            new("Прочитать", () =>
                                Request(
                                    p,
                                    "notifications.read",
                                    Args(("ids", new[] { Id(n) })),
                                    _ => Notifications(p, back)
                                )
                            ),
                        };
                        var path = Text(n, "link");
                        var url =
                            path.StartsWith('/') && !path.StartsWith("//")
                                ? "https://4ill.ru" + path
                                : path;
                        if (SafeResourceUrl(url))
                            actions.Add(
                                Link(p, "Открыть событие на сайте", url, () =>
                                    Notifications(p, back)
                                )
                            );
                        Show(p, Text(n, "title"), actions, Text(n, "message"), () =>
                            Notifications(p, back)
                        );
                    },
                    Text(n, "message")
                ))
                .ToList();
            var ids = Items(d, "notifications").Select(n => Id(n)).Where(id => id > 0).ToArray();
            if (ids.Length > 0)
                rows.Insert(
                    0,
                    new("Прочитать показанные", () =>
                        Request(p, "notifications.read", Args(("ids", ids)), _ =>
                            Notifications(p, back)
                        )
                    )
                );
            if (Recipients.TryGetValue(p.Slot, out var recipient))
                rows.Add(new($"Уведомления: {(recipient.Toasts ? "вкл" : "выкл")}", () =>
                    {
                        recipient.Toasts = !recipient.Toasts;
                        Notifications(p, back);
                    }));
            Show(p, "Уведомления", rows, "Выберите, чтобы прочитать", back);
        });

    private static void Warnings(CCSPlayerController p, Action back) =>
        Request(p, "warnings.list", null, d =>
            Show(
                p,
                "Мои предупреждения",
                Items(d, "warnings")
                    .Select(w => new HudRow(
                        Text(w, "reason"),
                        () =>
                            Show(
                                p,
                                "Предупреждение",
                                [
                                    Link(
                                        p,
                                        "Подробности на сайте",
                                        Id(w, "id_report") > 0
                                            ? "https://4ill.ru/report/" + Id(w, "id_report")
                                            : "https://4ill.ru/warns/my",
                                        () => Warnings(p, back)
                                    ),
                                ],
                                Text(w, "reason"),
                                () => Warnings(p, back)
                            ),
                        Date(w, "time")
                    )),
                "Предупреждения о работе администратора",
                back
            )
        );

    private static readonly IReadOnlyDictionary<string, string> StatNames = new Dictionary<
        string,
        string
    >
    {
        ["waiting"] = "Ожидают проверки",
        ["available"] = "Доступны мне",
        ["overdue"] = "Просрочены",
        ["oldest_at"] = "Старейший репорт",
        ["active_count"] = "Мои активные проверки",
        ["reaction_sample"] = "Проверок в расчёте реакции",
        ["reaction_seconds"] = "Реакция, секунд",
        ["week_start"] = "Начало недели",
        ["closed_week"] = "Мои решения за неделю",
    };

    private static void Stats(CCSPlayerController p, Action back) =>
        Request(p, "stats.week", null, d =>
            Show(
                p,
                "Моя неделя",
                d.GetProperty("stats")
                    .EnumerateObject()
                    .Select(x => new HudRow(
                        StatNames.GetValueOrDefault(x.Name, x.Name),
                        Detail: x.Value.ToString()
                    )),
                "Прогресс администратора",
                back
            )
        );

    private static HudSiteRule[] ParseRules(JsonElement data) =>
        data.GetProperty("rules").EnumerateArray()
            .Select(r => new HudSiteRule(
                (int)Id(r),
                Text(r, "section"),
                Text(r, "text"),
                Text(r, "source_hash"),
                Items(r, "actions")
                    .Select(a => new HudSiteRuleAction(
                        Text(a, "key"),
                        Text(a, "type"),
                        Text(a, "label"),
                        Items(a, "durations").Select(value => value.GetInt32()).ToArray(),
                        Text(a, "hash"),
                        (int)Id(a, "version"),
                        Text(a, "current").Equals("True", StringComparison.OrdinalIgnoreCase)
                    ))
                    .ToArray(),
                Text(r, "number")
            ))
            .ToArray();

    internal static void StoreRules(JsonElement data) => _rulesSnapshot = ParseRules(data);

    public static void RefreshRules(CCSPlayerController player, Action done) =>
        Request(player, "rules.list", null, data =>
        {
            StoreRules(data);
            done();
        });

    private static void Rules(CCSPlayerController p, Action back)
    {
        var snapshot = RulesSnapshot ?? [];
        Show(
            p,
            "Правила CS2",
            snapshot.Select(r => new HudRow(
                r.Number + " " + r.Section,
                () => Show(p, r.Number, [new(r.Text)], "Правила 4ill", () => Rules(p, back)),
                r.Text
            )),
            snapshot.Count == 0
                ? "Правила пока недоступны · идёт фоновое обновление"
                : "Редакция сайта",
            back
        );
    }

    private static async Task RefreshReferences(
        HudSiteClient client,
        RuntimeContext runtime,
        CancellationToken token
    )
    {
        while (!token.IsCancellationRequested)
        {
            try
            {
                await Task.Delay(TimeSpan.FromSeconds(1), token).ConfigureAwait(false);
                var recipients = Recipients
                    .Values.Where(r =>
                        Runtime.Sessions.IsCurrent(r.Session) && !r.Stop.IsCancellationRequested
                    )
                    .ToArray();
                foreach (var recipient in recipients.Where(r => r.NextBootstrap <= DateTime.UtcNow))
                {
                    recipient.NextBootstrap = DateTime.UtcNow.AddMinutes(1);
                    try
                    {
                        var boot = await client
                            .Call(
                                "bootstrap",
                                recipient.Session.SteamId.ToString(),
                                null,
                                recipient.Stop.Token
                            )
                            .ConfigureAwait(false);
                        if (recipient.Stop.IsCancellationRequested)
                            continue;
                        var previousRole = recipient.SiteRole;
                        recipient.SiteRole = (int)Id(boot, "role_level");
                        _closeReasons = boot.GetProperty("close_reasons").Clone();
                        recipient.Links = Items(boot, "links")
                            .Select(link => new HudSiteLink(Text(link, "title"), Text(link, "url")))
                            .ToArray();
                        if (previousRole != recipient.SiteRole)
                            await RefreshHome(recipient, runtime).ConfigureAwait(false);
                    }
                    catch (OperationCanceledException) { }
                    catch (HttpRequestException e)
                        when (e.StatusCode == System.Net.HttpStatusCode.Forbidden)
                    {
                        if (recipient.SiteRole != 0 && !recipient.Stop.IsCancellationRequested)
                        {
                            recipient.SiteRole = 0;
                            await RefreshHome(recipient, runtime).ConfigureAwait(false);
                        }
                    }
                    catch (Exception) { }
                }
                var plan = _schedule.Plan(
                    recipients
                        .Where(r => r.SiteRole >= 2 && !r.Stop.IsCancellationRequested)
                        .Select(r => r.Session.Id)
                );
                if (plan.Rules)
                {
                    var actor = recipients.FirstOrDefault(r =>
                        r.SiteRole >= 2 && !r.Stop.IsCancellationRequested
                    );
                    if (actor != null)
                        try
                        {
                            var previousRules = RulesSnapshot;
                            var data = await client
                                .Call(
                                    "rules.list",
                                    actor.Session.SteamId.ToString(),
                                    null,
                                    actor.Stop.Token
                                )
                                .ConfigureAwait(false);
                            var rules = ParseRules(data);
                            await runtime.PostAsync(() =>
                            {
                                // A confirmation may have fetched newer rules during this poll.
                                if (!actor.Stop.IsCancellationRequested && ReferenceEquals(previousRules, RulesSnapshot))
                                    _rulesSnapshot = rules;
                            }).ConfigureAwait(false);
                        }
                        catch (OperationCanceledException) { }
                        catch (Exception) { }
                }
                foreach (var id in plan.Actors)
                {
                    var recipient = recipients.First(r => r.Session.Id == id);
                    if (recipient.Stop.IsCancellationRequested)
                        continue;
                    try
                    {
                        var data = await client
                            .Call(
                                "stats.week",
                                recipient.Session.SteamId.ToString(),
                                null,
                                recipient.Stop.Token
                            )
                            .ConfigureAwait(false);
                        if (
                            !recipient.Stop.IsCancellationRequested
                            && recipient.Home.ApplyStats(data)
                        )
                            await RefreshHome(recipient, runtime).ConfigureAwait(false);
                    }
                    catch (OperationCanceledException) { }
                    catch (Exception) { }
                }
            }
            catch (OperationCanceledException)
            {
                return;
            }
        }
    }

    private static Task RefreshHome(Recipient recipient, RuntimeContext runtime)
    {
        if (recipient.HomeVersion == 0 || recipient.Stop.IsCancellationRequested)
            return Task.CompletedTask;
        var version = recipient.HomeVersion;
        return runtime.PostAsync(() =>
        {
            Interlocked.Increment(ref _dispatches);
            if (
                recipient.Stop.IsCancellationRequested
                || !Runtime.Sessions.IsCurrent(recipient.Session)
            )
                return;
            var player = Utilities.GetPlayerFromSlot(recipient.Session.Slot);
            if (player is { IsValid: true } && AdminHud.Version(player) == version)
                global::CS2_SimpleAdmin.Hud.Game.GameHud.Show(player);
        });
    }

    private static async Task Poll(
        HudSiteClient client,
        RuntimeContext runtime,
        CancellationToken token
    )
    {
        var failures = 0;
        var continueBatch = false;
        while (!token.IsCancellationRequested)
        {
            try
            {
                await Task.Delay(
                        TimeSpan.FromSeconds(
                            continueBatch && failures == 0
                                ? 0
                                : Math.Min(120, 15 * Math.Pow(2, failures))
                        ),
                        token
                    )
                    .ConfigureAwait(false);
                var recipients = Recipients
                    .Values.Where(r =>
                        Runtime.Sessions.IsCurrent(r.Session)
                        && r.SiteRole >= 2
                        && !r.Stop.IsCancellationRequested
                    )
                    .Take(64)
                    .ToArray();
                if (recipients.Length == 0)
                {
                    continueBatch = false;
                    continue;
                }
                var mapGeneration = _generation;
                using var batchStop = CancellationTokenSource.CreateLinkedTokenSource(
                    recipients.Select(r => r.Stop.Token).Append(token).ToArray()
                );
                var data = await client
                    .Call(
                        "notifications.batch",
                        null,
                        Args(
                            (
                                "players",
                                recipients
                                    .Select(r => new
                                    {
                                        steam_id = r.Session.SteamId.ToString(),
                                        after_id = r.Initialized ? r.Cursor : -1,
                                    })
                                    .ToArray()
                            )
                        ),
                        batchStop.Token
                    )
                    .ConfigureAwait(false);
                if (mapGeneration != _generation)
                    continue;
                failures = 0;
                continueBatch = false;
                if (Items(data, "players").Any(group => Items(group, "notifications").Any()))
                    Interlocked.Increment(ref _nonemptyBatches);
                var changedHomes = new HashSet<Recipient>();
                var cursors = new List<(Recipient Recipient, long Cursor)>();
                var deliveries = new List<(Recipient, JsonElement)>();
                foreach (var group in Items(data, "players"))
                {
                    var recipient = recipients.FirstOrDefault(r =>
                        r.Session.SteamId.ToString() == Text(group, "steam_id")
                    );
                    if (recipient == null)
                        continue;
                    if (recipient.Home.ApplyNotifications(group))
                        changedHomes.Add(recipient);
                    if (recipient.Initialized && recipient.Toasts)
                        foreach (var notice in Items(group, "notifications"))
                            deliveries.Add((recipient, notice));
                    recipient.Initialized = true;
                    cursors.Add((recipient, Id(group, "next_cursor")));
                    continueBatch |= Text(group, "has_more")
                        .Equals("True", StringComparison.OrdinalIgnoreCase);
                }
                // No empty dispatcher tasks: a healthy idle server only sends one HTTP batch every 15 seconds.
                if (deliveries.Count == 0)
                {
                    foreach (var (recipient, cursor) in cursors)
                        recipient.Cursor = Math.Max(recipient.Cursor, cursor);
                    foreach (var recipient in changedHomes)
                        await RefreshHome(recipient, runtime).ConfigureAwait(false);
                    continue;
                }
                await runtime
                    .PostAsync(() =>
                    {
                        Interlocked.Increment(ref _dispatches);
                        if (mapGeneration != _generation)
                            return;
                        foreach (var group in deliveries.GroupBy(delivery => delivery.Item1))
                        {
                            var recipient = group.Key;
                            var notice = group.Last().Item2;
                            if (
                                recipient.Stop.IsCancellationRequested
                                || recipient.SiteRole < 2
                                || !recipient.Toasts
                                || !Runtime.Sessions.IsCurrent(recipient.Session)
                            )
                                continue;
                            var player = Utilities.GetPlayerFromSlot(recipient.Session.Slot);
                            if (player is { IsValid: true })
                                AdminHud.Notice(
                                    player,
                                    Text(notice, "title")
                                        + " · "
                                        + Text(notice, "message")
                                        + (group.Count() > 1 ? $" · Ещё: {group.Count() - 1}" : "")
                                );
                        }
                    })
                    .ConfigureAwait(false);
                foreach (var (recipient, cursor) in cursors)
                    recipient.Cursor = Math.Max(recipient.Cursor, cursor);
                foreach (var recipient in changedHomes)
                    await RefreshHome(recipient, runtime).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                if (token.IsCancellationRequested)
                    return;
            }
            catch (Exception)
            {
                failures = Math.Min(3, failures + 1);
            }
        }
    }
}
