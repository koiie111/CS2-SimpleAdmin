using CounterStrikeSharp.API;
using CounterStrikeSharp.API.Core;
using CounterStrikeSharp.API.Modules.Commands;
using CounterStrikeSharp.API.Modules.Menu;
using CS2_SimpleAdmin.Infrastructure;
using Microsoft.Extensions.Logging;

namespace CS2_SimpleAdmin.Hud;

internal static class AdminHud
{
    private sealed record PromptState(
        PlayerSession Session,
        long Version,
        Action<string> Submit,
        Action Cancel,
        CounterStrikeSharp.API.Modules.Timers.Timer Timeout
    );

    private static readonly Dictionary<int, PromptState> Prompts = [];
    private static readonly Dictionary<int, int> ConsumedChatTicks = [];
    private static readonly HashSet<int> Legacy = [];
    private static readonly Dictionary<int, long> ChatViews = [];
    private static long chatRevision = -1;

    public static bool InLegacy(CCSPlayerController player) =>
        Legacy.Contains(player.Slot) || !Available;

    internal static void OpenLegacy(CCSPlayerController? player, CommandInfo info)
    {
        if (
            player is not { IsValid: true }
            || !Configured
            || !Game.GameHud.Allowed(player, "css_admin", "@css/generic")
        )
            return;
        Surface?.Close(player.Slot);
        Legacy.Add(player.Slot);
        Game.GameHud.Show(player);
    }

    public static bool Configured =>
        string.Equals(
            CS2_SimpleAdmin.CurrentConfig.MenuConfigs.MenuType,
            "panorama",
            StringComparison.OrdinalIgnoreCase
        );
    internal static IAdminHudSurface? Surface => Configured ? HudProviders.Surface : null;
    public static bool Available => Surface is { Ready: true };

    public static long Version(CCSPlayerController player) =>
        ChatViews.TryGetValue(player.Slot, out var chat) ? chat : Surface?.Version(player) ?? -1;

    public static bool Show(
        CCSPlayerController player,
        string title,
        IEnumerable<HudRow> rows,
        string context = "",
        Action? back = null,
        bool home = false
    )
    {
        int slot = player.Slot;
        ClearPrompt(slot);
        var options = rows.ToList();
        if (!Legacy.Contains(player.Slot) && Surface is { Ready: true } hud)
        {
            ChatViews.Remove(player.Slot);
            try
            {
                return hud.Show(player, title, options, context, back, home: home, onClose: () =>
                    ClearPrompt(slot)
                );
            }
            catch (Exception ex)
            {
                CS2_SimpleAdmin.Instance.Logger.LogWarning(ex, "Panorama menu unavailable");
                hud.Close(player.Slot);
                Legacy.Add(player.Slot);
            }
        }
        long version = ChatViews[player.Slot] = --chatRevision;
        var fallback = new ChatMenu(title) { PostSelectAction = PostSelectAction.Nothing };
        if (context.Length != 0)
            fallback.AddMenuOption(context, (_, _) => { }, true);
        foreach (var option in options)
            fallback.AddMenuOption(
                option.Title + (option.Detail.Length == 0 ? "" : " · " + option.Detail),
                (p, _) =>
                {
                    if (Version(p) == version)
                        option.Select?.Invoke();
                },
                option.Select == null
            );
        if (back != null)
            fallback.AddMenuOption("Назад", (p, _) =>
            {
                if (Version(p) == version)
                    back();
            });
        fallback.AddMenuOption("Закрыть", (p, _) =>
        {
            if (Version(p) != version)
                return;
            CloseChatView(p.Slot);
            CounterStrikeSharp.API.Modules.Menu.MenuManager.CloseActiveMenu(p);
        });
        fallback.Open(player);
        return true;
    }

    public static void Notice(CCSPlayerController player, string message)
    {
        if (!InLegacy(player) && Surface is { Ready: true } hud)
            hud.Notice(player, message);
        else if (player.IsValid)
            player.PrintToChat(message);
    }

    public static void Prompt(
        CCSPlayerController player,
        string title,
        Action<string> submit,
        Action cancel
    )
    {
        if (
            !Configured
            || Runtime.Sessions.Get(player.Slot) is not { } session
            || session.SteamId != player.SteamID
        )
            return;
        var slot = player.Slot;
        if (
            !Show(
                player,
                title,
                [new("Отмена", cancel)],
                "Введите текст в чат · отмена: !cancel",
                cancel
            )
        )
            return;
        var version = Version(player);
        var timeout = CS2_SimpleAdmin.Instance.AddTimer(45, () =>
        {
            if (!Prompts.Remove(slot))
                return;
            if (
                ReferenceEquals(Runtime.Sessions.Get(slot), session)
                && player.IsValid
                && Version(player) == version
            )
                cancel();
        });
        Prompts[slot] = new(session, version, submit, cancel, timeout);
    }

    // Source's chat transport may surround the entire message with one pair of quotes.
    // Read the original tail so a quoted RCON argument or a multi-word message survives tokenization.
    internal static string PrivateChatText(string raw)
    {
        var text = raw.Trim();
        return text.Length >= 2 && text[0] == '"' && text[^1] == '"'
            ? text[1..^1].Trim()
            : text;
    }

    public static bool Consume(CCSPlayerController player, CommandInfo info)
    {
        var slot = player.Slot;
        if (!Prompts.ContainsKey(slot) && !ConsumedChatTicks.ContainsKey(slot))
            return false;
        var name = info.GetArg(0);
        if (
            !name.Equals("say", StringComparison.OrdinalIgnoreCase)
            && !name.Equals("say_team", StringComparison.OrdinalIgnoreCase)
        )
            return false;
        var tick = Server.TickCount;
        if (ConsumedChatTicks.TryGetValue(slot, out var last))
        {
            if (last == tick)
                return true;
            ConsumedChatTicks.Remove(slot);
        }
        if (!Prompts.TryGetValue(slot, out var prompt))
            return false;
        // The engine can deliver the same say through two command dispatches in one tick.
        ConsumedChatTicks[slot] = tick;
        ClearPrompt(slot);
        if (
            !ReferenceEquals(Runtime.Sessions.Get(player.Slot), prompt.Session)
            || Version(player) != prompt.Version
        )
            return true;
        var text = PrivateChatText(info.ArgString);
        if (
            string.IsNullOrEmpty(text)
            || text is "!cancel" or "отмена"
            || text.Length > 2000
            || text.Any(char.IsControl)
        )
            prompt.Cancel();
        else
            prompt.Submit(text);
        return true;
    }

    internal static void ClearPrompt(int slot)
    {
        if (Prompts.Remove(slot, out var prompt))
            prompt.Timeout.Kill();
    }

    internal static void CloseChatView(int slot)
    {
        Game.GameHud.Forget(slot);
        ClearPrompt(slot);
        ChatViews.Remove(slot);
    }

    internal static void Forget(int slot)
    {
        CloseChatView(slot);
        ConsumedChatTicks.Remove(slot);
        Legacy.Remove(slot);
    }

    internal static void Reset(bool keepLegacy = false)
    {
        Game.GameHud.Reset();
        foreach (var prompt in Prompts.Values)
            prompt.Timeout.Kill();
        Prompts.Clear();
        if (!keepLegacy)
            Legacy.Clear();
        ChatViews.Clear();
        ConsumedChatTicks.Clear();
        Surface?.CloseAll();
    }
}

internal sealed class PanoramaMenu(
    string title,
    Action<CCSPlayerController>? back,
    Action<CCSPlayerController>? reset
) : BaseMenu(title)
{
    public override void Open(CCSPlayerController player)
    {
        if (!AdminHud.Available)
        {
            var fallback = new ChatMenu(Title) { PostSelectAction = PostSelectAction };
            foreach (var option in MenuOptions)
                fallback.AddMenuOption(option.Text, option.OnSelect, option.Disabled);
            if (back != null)
                fallback.AddMenuOption("Назад", (p, _) => back(p));
            fallback.Open(player);
            return;
        }
        var rows = MenuOptions.Select(option => new HudRow(
            option.Text,
            option.Disabled
                ? null
                : () =>
                {
                    var version = AdminHud.Version(player);
                    option.OnSelect(player, option);
                    if (AdminHud.Version(player) != version)
                        return;
                    if (PostSelectAction == PostSelectAction.Close)
                        AdminHud.Surface?.Close(player.Slot);
                    else if (PostSelectAction == PostSelectAction.Reset)
                    {
                        if (reset != null)
                            reset(player);
                        else
                            Open(player);
                    }
                }
        ));
        AdminHud.Show(player, Title, rows, back: back == null ? null : () => back(player));
    }
}
