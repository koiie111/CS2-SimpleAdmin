using CounterStrikeSharp.API.Core;

namespace CS2_SimpleAdmin.Hud;

public enum HudActionGroup
{
    Moderation,
    PlayerActions,
    PlayerInfo,
}

public sealed record HudRow(
    string Title,
    Action? Select = null,
    string Detail = "",
    bool Danger = false,
    string Icon = "",
    bool Summary = false,
    bool Notifications = false
)
{
    public int? Badge { get; init; }
    public int? ProgressPercent { get; init; }
    public bool Featured { get; init; }
    public bool KeyValue { get; init; }
    public bool Primary { get; init; }
    public bool Toolbar { get; init; }
    public bool Selected { get; init; }
    public bool Search { get; init; }
    public bool Identity { get; init; }
    public HudActionGroup? Group { get; init; }
    public string Initials { get; init; } = "";
    public string Trailing { get; init; } = "";
}

/// <summary>Optional native provider. All calls and callbacks are confined to the game thread.</summary>
public interface IAdminHudSurface
{
    bool Ready { get; }
    long Version(CCSPlayerController player);
    bool Show(
        CCSPlayerController player,
        string title,
        IReadOnlyList<HudRow> rows,
        string context,
        Action? back,
        bool compact = false,
        bool home = false,
        Action? onClose = null
    );
    void Notice(CCSPlayerController player, string message);
    void Close(int slot);
    void CloseAll();
    string Describe();
    void ResetMetrics();
}

// This assembly is installed once under CounterStrikeSharp/shared. Modules release
// their registration on unload, including a reload performed without restarting the core.
public static class HudProviders
{
    public static IAdminHudSurface? Surface { get; set; }
    public static ICustomRoundHud? Rounds { get; set; }
}
