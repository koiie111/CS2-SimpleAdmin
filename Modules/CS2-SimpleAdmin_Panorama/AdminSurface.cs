using System.Diagnostics;
using Microsoft.Extensions.Logging;
using CounterStrikeSharp.API.Modules.Timers;
using System.Reflection;
using System.Runtime.CompilerServices;
using CounterStrikeSharp.API;
using CounterStrikeSharp.API.Core;
using CounterStrikeSharp.API.Core.Attributes;
using CounterStrikeSharp.API.Modules.Cvars;
using CounterStrikeSharp.API.Modules.Extensions;
using CounterStrikeSharp.API.Modules.Memory;
using CounterStrikeSharp.API.Modules.Utils;
using CS2_SimpleAdmin.Hud;
using Timer = CounterStrikeSharp.API.Modules.Timers.Timer;

namespace SimpleAdmin.Panorama;

[MinimumApiVersion(380)]
public sealed class AdminSurface : BasePlugin, IAdminHudSurface
{
    private const int MaxRows = 8;
    // The player picker shares its scroll area with the toolbar and search field.
    private const int PlayerRowsPerPage = 4;
    private const int MaxToolbar = 4;
    private const int MaxGroupActions = 6;
    private const string MenuLayout = "panorama/layout/custom_game/sa_admin.vxml_c";
    private const string NoticeLayout = "panorama/layout/custom_game/sa_notice.vxml_c";

    private sealed class Screen(CCSPlayerController player)
    {
        public readonly CCSPlayerController Player = player;
        public readonly ulong SteamId = player.SteamID;
        public readonly int? UserId = player.UserId;
        public string Title = "",
            Context = "";
        public IReadOnlyList<HudRow> Rows = [];
        public IReadOnlyList<HudRow> Toolbar = [];
        public Dictionary<HudActionGroup, HudRow[]> Groups = [];
        public Action? Back,
            OnClose;
        public int Page,
            Bank,
            PageSize = 6;
        public bool Returning;
        public HudRow? Inbox,
            Primary,
            Summary,
            Search,
            Identity;
        public int? DrawnProgressStep;
        public readonly Dictionary<(string Title, string Context), int> SavedPages = [];
        public long Version;
        public bool Compact,
            Home;
        public readonly Dictionary<string, string> Text = [];
        public readonly Dictionary<(string, string), bool> Classes = [];

        public bool Matches(CCSPlayerController p) =>
            p.IsValid && p.SteamID == SteamId && p.UserId == UserId;
    }

    private static readonly string[] HomeIcons =
    [
        "player",
        "servers",
        "shield",
        "info",
        "report_server",
        "team_team",
        "team_deathmatch",
        "bookmark_outline",
    ];
    private static readonly HudActionGroup[] ActionGroups = Enum.GetValues<HudActionGroup>();
    private CCSCustomHudLayout? menu,
        notice;
    private readonly Dictionary<int, Screen> screens = [];
    private readonly Dictionary<int, Timer> notices = [];
    private long revision,
        writes;
    private readonly InteractionSamples setup = new(), bindings = new(), managedPreparation = new(), draws = new(),
        clicks = new();
    private Timer? preparation;

    public string Describe() =>
        $"{setup.Describe("setup")}\n{bindings.Describe("bindings")}\n{managedPreparation.Describe("managed-preparation")}\n{draws.Describe("draw")}\n{clicks.Describe("click")}\nhud native writes={writes} viewers={screens.Count}\n";

    public void ResetMetrics()
    {
        draws.Reset();
        clicks.Reset();
        writes = 0;
    }

    public override string ModuleName => "SimpleAdmin Panorama";
    public override string ModuleVersion => "1.0.0";
    public override string ModuleAuthor => "4ill";
    public bool Ready { get; private set; }

    public override void Load(bool hotReload)
    {
        HudProviders.Surface = this;
        RegisterListener<Listeners.OnCustomHudClicked>(Click);
        RegisterListener<Listeners.OnClientDisconnect>(CloseSlot);
        RegisterListener<Listeners.OnMapEnd>(Reset);
        RegisterListener<Listeners.OnMapStart>(_ => SchedulePreparation());
        RegisterEventHandler<EventRoundStart>(
            (_, _) =>
            {
                if (menu is not { IsValid: true } || notice is not { IsValid: true })
                    PrepareMap();
                if (Ready && screens.Count != 0)
                    foreach (var screen in screens.Values.ToArray())
                        if (screen.Matches(screen.Player))
                        {
                            if (screen.Classes.Count == 0) Draw(screen);
                        }
                return HookResult.Continue;
            }
        );
        SchedulePreparation();
    }

    private void SchedulePreparation()
    {
        Ready = false;
        preparation?.Kill();
        // A single map-scoped callback, never a polling or per-tick warmup loop.
        preparation = AddTimer(.25f, () => { preparation = null; PrepareMap(); }, TimerFlags.STOP_ON_MAPCHANGE);
    }

    private void PrepareMap()
    {
        if (menu is { IsValid: true } && notice is { IsValid: true }) { Ready = true; return; }
        long start = Stopwatch.GetTimestamp(), before = GC.GetAllocatedBytesForCurrentThread();
        try
        {
            if (menu is not { IsValid: true }) menu = Spawn(MenuLayout);
            if (notice is not { IsValid: true }) notice = Spawn(NoticeLayout);
            long bindingStart = Stopwatch.GetTimestamp(), bindingBefore = GC.GetAllocatedBytesForCurrentThread();
            try
            {
                // Materialize the schema/FastGenericNew vector wrappers before a player opens.
                // These are reads of our own hidden entities, with no global or player writes.
                _ = menu.PlayerLayoutStates.Count;
                _ = notice.PlayerLayoutStates.Count;
                _ = menu.PanelIds.Count;
                _ = menu.ClassNames.Count;
                _ = menu.DialogVariableNames.Count;
            }
            finally { bindings.Add(bindingStart, bindingBefore); }
            long managedStart = Stopwatch.GetTimestamp(), managedBefore = GC.GetAllocatedBytesForCurrentThread();
            try
            {
                foreach (var name in new[] { "SetDialogVariableStringForPlayer", "SetHasClassForPlayer", "SetInputCaptureEnabled", "IsInputCaptureEnabled" })
                    if (typeof(NativeAPI).GetMethod(name, BindingFlags.Public | BindingFlags.Static) is { } method)
                        RuntimeHelpers.PrepareMethod(method.MethodHandle);
                foreach (var method in typeof(AdminSurface).GetMethods(BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
                    if (!method.ContainsGenericParameters && !method.IsAbstract)
                        RuntimeHelpers.PrepareMethod(method.MethodHandle);
            }
            finally { managedPreparation.Add(managedStart, managedBefore); }
            foreach (var screen in screens.Values)
            {
                screen.Classes.Clear();
                screen.Text.Clear();
                screen.DrawnProgressStep = null;
            }
            Ready = true;
        }
        catch (Exception ex)
        {
            Ready = false;
            Logger.LogWarning(ex, "SimpleAdmin hidden HUD preparation failed");
        }
        finally { setup.Add(start, before); }
    }

    public override void Unload(bool hotReload)
    {
        Reset();
        if (ReferenceEquals(HudProviders.Surface, this))
            HudProviders.Surface = null;
    }

    public long Version(CCSPlayerController player) =>
        screens.TryGetValue(player.Slot, out var screen) && screen.Matches(player)
            ? screen.Version
            : -1;

    private static CCSCustomHudLayout Spawn(string path)
    {
        var handle = VirtualFunctions.UTIL_CreateEntityByName("custom_hud_layout", -1);
        if (handle == IntPtr.Zero)
            throw new InvalidOperationException("custom_hud_layout unavailable");
        var entity = new CCSCustomHudLayout(handle);
        using var keys = new CEntityKeyValues();
        keys.SetString("layout", path);
        keys.SetBool("observable", false);
        keys.SetVector("origin", 0, 0, 0);
        entity.DispatchSpawn(keys);
        return entity;
    }

    public bool Show(
        CCSPlayerController player,
        string title,
        IReadOnlyList<HudRow> rows,
        string context,
        Action? back,
        bool compact = false,
        bool home = false,
        Action? onClose = null
    )
    {
        if (!Ready || !player.IsValid || player.IsHLTV)
            return false;
        if (!screens.TryGetValue(player.Slot, out var s) || !s.Matches(player))
        {
            // Other 4ill menus own their cursor until the viewer closes them.
            foreach (
                var other in Utilities.FindAllEntitiesByDesignerName<CCSCustomHudLayout>(
                    "custom_hud_layout"
                )
            )
                if (
                    other.IsValid
                    && other.Handle != menu?.Handle
                    && player.Slot < other.PlayerLayoutStates.Count
                    && other.IsInputCaptureEnabled(player)
                )
                {
                    if (!compact)
                        player.PrintToChat("Закройте открытое игровое меню и повторите команду.");
                    return false;
                }
            screens[player.Slot] = s = new(player);
        }
        if (s.Page > 0)
            s.SavedPages[(s.Title, s.Context)] = s.Page;
        else
            s.SavedPages.Remove((s.Title, s.Context));
        if (s.SavedPages.Count > 32)
            s.SavedPages.Remove(s.SavedPages.Keys.First());
        var sameScreen = s.Title == title && s.Context == context;
        s.Title = title;
        s.Summary = rows.FirstOrDefault(r => r.Summary);
        s.Inbox = rows.FirstOrDefault(r => r.Notifications);
        s.Primary = rows.FirstOrDefault(r => r.Primary && r.Select != null);
        s.Search = rows.FirstOrDefault(r => r.Search && r.Select != null);
        s.Identity = rows.FirstOrDefault(r => r.Identity && r.KeyValue);
        s.Toolbar = rows.Where(r => r.Toolbar).Take(MaxToolbar).ToArray();
        s.Groups.Clear();
        foreach (var group in rows.Where(row => row.Group.HasValue).GroupBy(row => row.Group!.Value))
            s.Groups[group.Key] = group.Take(MaxGroupActions).ToArray();
        s.Rows = rows.Any(r => r.Summary || r.Notifications || r.Primary || r.Search || r.Identity
            || r.Toolbar || r.Group.HasValue)
            ? rows.Where(r => !r.Notifications && !ReferenceEquals(r, s.Summary)
                && !ReferenceEquals(r, s.Primary) && !ReferenceEquals(r, s.Search)
                && !ReferenceEquals(r, s.Identity) && !s.Toolbar.Contains(r)
                && !(r.Group is { } group && s.Groups[group].Contains(r))).ToList()
            : rows;
        s.PageSize = s.Search != null ? PlayerRowsPerPage
            : home || s.Primary != null ? MaxRows : 6;
        s.Context = context;
        s.Back = back;
        s.Page = (s.Returning || sameScreen)
            ? Math.Min(
                s.SavedPages.GetValueOrDefault((title, context)),
                Math.Max(0, (s.Rows.Count - 1) / s.PageSize)
            )
            : 0;
        s.Returning = false;
        s.Compact = compact;
        s.Home = home;
        s.OnClose = onClose;
        s.Version = ++revision;
        Change(s);
        return true;
    }

    private void Change(Screen s)
    {
        s.Bank ^= 1;
        Draw(s);
    }

    private void Draw(Screen s)
    {
        long start = Stopwatch.GetTimestamp(),
            before = GC.GetAllocatedBytesForCurrentThread();
        try
        {
            DrawVisible(s);
        }
        finally
        {
            draws.Add(start, before);
        }
    }

    private void DrawVisible(Screen s)
    {
        if (menu is not { IsValid: true })
            throw new InvalidOperationException("HUD layout has not been prepared for this map");
        var p = s.Player;
        if (p.Slot >= menu.PlayerLayoutStates.Count)
            return;
        void Text(string id, string value)
        {
            if (s.Text.TryGetValue(id, out var old) && old == value)
                return;
            menu.SetDialogVariableStringForPlayer(p, id, "text", value);
            writes++;
            s.Text[id] = value;
        }
        void Class(string id, string name, bool on)
        {
            if (s.Classes.TryGetValue((id, name), out var old) && old == on)
                return;
            menu.SetHasClassForPlayer(p, id, name, on);
            writes++;
            s.Classes[(id, name)] = on;
        }
        Text("sa_title", s.Title);
        Class("sa_inbox", "visible", s.Inbox != null);
        Class("sa_inbox_dot", "visible", s.Inbox?.Badge > 0);
        Text("sa_context", s.Home ? ConVar<string>.Find("hostname")?.Value ?? "4ill · CS2" : s.Context);
        Class("sa_context", "visible", s.Home || s.Context.Length > 0);
        Class("sa_panel", "compact", s.Compact);
        Class("sa_panel", "home", s.Home);
        Class("sa_shade", "visible", !s.Compact);
        Class("sa_summary", "visible", s.Home && s.Summary != null);
        Class("sa_card_summary", "visible", !s.Home && s.Summary != null);
        if (s.Summary is { } summary)
        {
            var report = s.Home ? "sa_summary" : "sa_card_summary";
            Text(report + "_title", summary.Title);
            Text(report + "_detail", summary.Detail);
            Class(report + "_detail", "visible", summary.Detail.Length > 0);
        }
        Class("sa_summary_total", "visible", s.Home && s.Summary?.Trailing.Length > 0);
        if (s.Home && s.Summary is { Trailing.Length: > 0 } total)
            Text("sa_summary_total", total.Trailing);
        Class("sa_identity", "visible", s.Identity != null);
        if (s.Identity is { } identity)
            Text("sa_identity_value", identity.Detail);
        Class("sa_search", "visible", s.Search != null);
        if (s.Search is { } search)
            Text("sa_search_text", search.Title);
        Class("sa_tools", "visible", s.Toolbar.Count > 0);
        for (var tool = 0; tool < MaxToolbar; tool++)
        {
            var id = "sa_tool_" + tool;
            Class(id, "visible", tool < s.Toolbar.Count);
            if (tool >= s.Toolbar.Count)
                continue;
            Text(id + "_text", s.Toolbar[tool].Title);
            Class(id, "selected", s.Toolbar[tool].Selected);
        }
        foreach (var group in ActionGroups)
        {
            var id = "sa_group_" + (int)group;
            Class(id, "visible", s.Groups.ContainsKey(group));
            if (!s.Groups.TryGetValue(group, out var actions))
                continue;
            for (var action = 0; action < MaxGroupActions; action++)
            {
                var button = id + "_" + action;
                Class(button, "visible", action < actions.Length);
                if (action < actions.Length)
                    Text(button + "_text", actions[action].Title);
            }
        }
        int? progressStep = s.Home && s.Summary?.ProgressPercent is int percent
            ? Math.Clamp(percent, 0, 100) / 5 * 5
            : null;
        Class("sa_progress", "visible", progressStep.HasValue);
        if (s.DrawnProgressStep != progressStep)
        {
            if (s.DrawnProgressStep is int previous)
                Class("sa_progress_fill", "progress-" + previous, false);
            if (progressStep is int current)
                Class("sa_progress_fill", "progress-" + current, true);
            s.DrawnProgressStep = progressStep;
        }
        int start = s.Page * s.PageSize;
        for (int bank = 0; bank < 2; bank++)
        {
            string prefix = "sa_" + bank + "_";
            Class(prefix + "rows", "visible", bank == s.Bank);
            if (bank != s.Bank)
                continue;
            for (int i = 0; i < MaxRows; i++)
            {
                string id = prefix + i;
                bool visible = i < s.PageSize && start + i < s.Rows.Count;
                Class(id, "visible", visible);
                if (!visible)
                    continue;
                var row = s.Rows[start + i];
                Text(id + "_title", row.Title);
                Text(id + "_detail", row.Detail);
                Class(id, "passive", row.Select == null);
                Class(id, "danger", row.Danger);
                Class(id, "featured", row.Featured);
                Class(id, "key-value", row.KeyValue);
                Class(id, "wide", s.Home && i % 2 == 0 && start + i + 1 == s.Rows.Count);
                Class(id, "player-row", row.Initials.Length > 0);
                Class(id + "_arrow", "visible", s.Home && row.Select != null && !row.Badge.HasValue);
                Class(id + "_initials", "visible", row.Initials.Length > 0);
                if (row.Initials.Length > 0)
                    Text(id + "_initials", row.Initials);
                Class(id + "_trailing", "visible", row.Trailing.Length > 0);
                if (row.Trailing.Length > 0)
                    Text(id + "_trailing", row.Trailing);
                Class(id + "_detail", "visible", !string.IsNullOrEmpty(row.Detail));
                Class(id + "_badge", "visible", row.Badge.HasValue);
                if (row.Badge is int badge)
                    Text(id + "_badge", badge.ToString());
                if (s.Home)
                {
                    var icon = string.IsNullOrEmpty(row.Icon) ? "info" : row.Icon;
                    string element = id + "_icon";
                    foreach (var name in HomeIcons)
                        if (
                            name == icon
                            || !s.Classes.TryGetValue((element, name), out var current)
                            || current
                        )
                            Class(element, name, name == icon);
                }
            }
        }
        Class("sa_back", "visible", s.Back != null);
        Class("sa_prev", "visible", s.Page > 0);
        Class("sa_next", "visible", start + s.PageSize < s.Rows.Count);
        Class("sa_page", "visible", s.Rows.Count > s.PageSize);
        Text(
            "sa_page",
            s.Rows.Count > s.PageSize
                ? $"{s.Page + 1} / {(s.Rows.Count + s.PageSize - 1) / s.PageSize}"
                : ""
        );
        Class("sa_status", "visible", s.Home);
        if (s.Home)
            Text("sa_status_text", s.Context);
        Class("sa_return", "visible", s.Home);
        Class("sa_primary", "visible", s.Primary != null);
        if (s.Primary is { } primary)
        {
            Text("sa_primary_text", primary.Title);
            Class("sa_primary", "danger", primary.Danger);
        }
        Class("sa_panel", "visible", true);
        if (!menu.IsInputCaptureEnabled(p))
        {
            menu.SetInputCaptureEnabled(p, true);
            writes++;
        }
    }

    private void Click(CCSPlayerController p, CCSCustomHudLayout layout, string button)
    {
        if (
            menu is not { IsValid: true }
            || menu.Handle != layout.Handle
            || !screens.TryGetValue(p.Slot, out var s)
            || !s.Matches(p)
        )
            return;
        long start = Stopwatch.GetTimestamp(),
            before = GC.GetAllocatedBytesForCurrentThread();
        try
        {
            Select(s, p, button);
        }
        finally
        {
            clicks.Add(start, before);
        }
    }

    private void Select(Screen s, CCSPlayerController p, string button)
    {
        switch (button)
        {
            case "sa_inbox":
                s.Inbox?.Select?.Invoke();
                return;
            case "sa_close":
                Close(p.Slot);
                return;
            case "sa_return" when s.Home:
                Close(p.Slot);
                return;
            case "sa_primary":
                s.Primary?.Select?.Invoke();
                return;
            case "sa_search":
                s.Search?.Select?.Invoke();
                return;
            case "sa_back":
                if (s.Back != null)
                {
                    s.Returning = true;
                    s.Back();
                }
                return;
            case "sa_prev" when s.Page > 0:
                s.Page--;
                Change(s);
                return;
            case "sa_next" when (s.Page + 1) * s.PageSize < s.Rows.Count:
                s.Page++;
                Change(s);
                return;
        }
        if (button.StartsWith("sa_tool_", StringComparison.Ordinal)
            && int.TryParse(button.AsSpan(8), out var tool) && tool >= 0 && tool < s.Toolbar.Count)
        {
            s.Toolbar[tool].Select?.Invoke();
            return;
        }
        if (button.StartsWith("sa_group_", StringComparison.Ordinal)
            && button.Length == 12 && button[10] == '_'
            && s.Groups.TryGetValue((HudActionGroup)(button[9] - '0'), out var actions))
        {
            var action = button[11] - '0';
            if (action >= 0 && action < actions.Length)
                actions[action].Select?.Invoke();
            return;
        }
        var prefix = "sa_" + s.Bank + "_";
        if (
            !button.StartsWith(prefix, StringComparison.Ordinal)
            || !int.TryParse(button.AsSpan(prefix.Length), out var row)
            || row < 0
            || row >= s.PageSize
        )
            return;
        var index = s.Page * s.PageSize + row;
        if (index < s.Rows.Count)
            s.Rows[index].Select?.Invoke();
    }

    public void Close(int slot)
    {
        if (!screens.Remove(slot, out var s))
            return;
        if (menu is { IsValid: true } && s.Matches(s.Player))
        {
            menu.SetInputCaptureEnabled(s.Player, false);
            menu.SetHasClassForPlayer(s.Player, "sa_panel", "visible", false);
            menu.SetHasClassForPlayer(s.Player, "sa_shade", "visible", false);
            writes += 3;
            if (s.DrawnProgressStep is int step)
            {
                menu.SetHasClassForPlayer(s.Player, "sa_progress_fill", "progress-" + step, false);
                writes++;
            }
        }
        s.OnClose?.Invoke();
    }

    public void Notice(CCSPlayerController p, string message)
    {
        if (!Ready || !p.IsValid || p.IsHLTV)
            return;
        if (notice is not { IsValid: true }) return;
        var slot = p.Slot;
        if (slot >= notice.PlayerLayoutStates.Count)
            return;
        if (notices.Remove(slot, out var old))
            old.Kill();
        notice.SetDialogVariableStringForPlayer(p, "sa_message", "text", message);
        notice.SetHasClassForPlayer(p, "sa_notice", "visible", true);
        writes += 2;
        notices[slot] = AddTimer(4f, () =>
        {
            notices.Remove(slot);
            if (p.IsValid && notice is { IsValid: true })
            {
                notice.SetHasClassForPlayer(p, "sa_notice", "visible", false);
                writes++;
            }
        });
    }

    private void CloseSlot(int slot)
    {
        Close(slot);
        if (notices.Remove(slot, out var timer))
        {
            timer.Kill();
            var p = Utilities.GetPlayerFromSlot(slot);
            if (p is { IsValid: true } && notice is { IsValid: true })
            {
                notice.SetHasClassForPlayer(p, "sa_notice", "visible", false);
                writes++;
            }
        }
    }

    public void CloseAll()
    {
        foreach (var slot in screens.Keys.Concat(notices.Keys).Distinct().ToArray())
            CloseSlot(slot);
    }

    private void Reset()
    {
        Ready = false;
        preparation?.Kill();
        preparation = null;
        CloseAll();
        if (menu is { IsValid: true })
            menu.Remove();
        if (notice is { IsValid: true })
            notice.Remove();
        menu = null;
        notice = null;
    }
}
