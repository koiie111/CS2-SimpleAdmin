using System.Diagnostics;
using Microsoft.Extensions.Logging;
using CounterStrikeSharp.API.Modules.Timers;
using System.Reflection;
using System.Runtime.CompilerServices;
using CounterStrikeSharp.API;
using CounterStrikeSharp.API.Core;
using CounterStrikeSharp.API.Core.Attributes;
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
    private const string MenuLayout = "panorama/layout/custom_game/sa_admin.vxml_c";
    private const string NoticeLayout = "panorama/layout/custom_game/sa_notice.vxml_c";

    private sealed class Screen(CCSPlayerController player)
    {
        public readonly CCSPlayerController Player = player;
        public readonly ulong SteamId = player.SteamID;
        public readonly int? UserId = player.UserId;
        public string Title = "",
            Context = "",
            Summary = "";
        public IReadOnlyList<HudRow> Rows = [];
        public Action? Back,
            OnClose;
        public int Page,
            Bank,
            PageSize = 6;
        public bool Returning;
        public HudRow? Inbox;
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
            foreach (var screen in screens.Values) { screen.Classes.Clear(); screen.Text.Clear(); }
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
        s.Title = title;
        var summary = home ? rows.FirstOrDefault(r => r.Summary) : null;
        s.Summary = summary == null ? "" : summary.Title + " · " + summary.Detail;
        s.Inbox = home ? rows.FirstOrDefault(r => r.Notifications) : null;
        s.Rows = home ? rows.Where(r => !r.Summary && !r.Notifications).ToList() : rows;
        s.PageSize =
            home ? MaxRows
            : rows.Any(r => r.Detail.Length > 240 || r.Title.Length > 240) ? 2
            : 6;
        s.Context = context;
        s.Back = back;
        s.Page = s.Returning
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
        if (s.Inbox is { } inbox)
            Text("sa_inbox_text", inbox.Title);
        Text("sa_context", s.Context);
        Class("sa_panel", "compact", s.Compact);
        Class("sa_panel", "home", s.Home);
        Class("sa_summary", "visible", s.Summary.Length > 0);
        if (s.Summary.Length > 0)
            Text("sa_summary", s.Summary);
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
                Class(id + "_detail", "visible", !string.IsNullOrEmpty(row.Detail));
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
        Text(
            "sa_page",
            s.Rows.Count > s.PageSize
                ? $"{s.Page + 1} / {(s.Rows.Count + s.PageSize - 1) / s.PageSize}"
                : ""
        );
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
        s.OnClose?.Invoke();
        if (menu is not { IsValid: true } || !s.Matches(s.Player))
            return;
        menu.SetHasClassForPlayer(s.Player, "sa_panel", "visible", false);
        menu.SetInputCaptureEnabled(s.Player, false);
        writes += 2;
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
