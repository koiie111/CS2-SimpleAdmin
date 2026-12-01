using CounterStrikeSharp.API.Core;
using System.Text.Json.Serialization;

namespace CS2_SimpleAdmin;

public class DurationItem
{
    [JsonPropertyName("name")]
    public required string Name { get; set; }

    [JsonPropertyName("duration")]
    public int Duration { get; set; }
}

public class AdminFlag
{
    [JsonPropertyName("name")]
    public required string Name { get; set; }

    [JsonPropertyName("flag")]
    public required string Flag { get; set; }
}

public class DiscordPenaltySetting
{
    [JsonPropertyName("name")]
    public required string Name { get; set; }

    [JsonPropertyName("value")]
    public string? Value { get; set; } = "";
}

public class Discord
{
    [JsonPropertyName("DiscordLogWebhook")]
    public string DiscordLogWebhook { get; set; } = "";

    [JsonPropertyName("DiscordPenaltyBanSettings")]
    public DiscordPenaltySetting[] DiscordPenaltyBanSettings { get; set; } =
    [
        new() { Name = "Color", Value = "" },
        new() { Name = "Webhook", Value = "" },
        new() { Name = "ThumbnailUrl", Value = "" },
        new() { Name = "ImageUrl", Value = "" },
        new() { Name = "Footer", Value = "" },
        new() { Name = "Time", Value = "{relative}" },
    ];

    [JsonPropertyName("DiscordPenaltyMuteSettings")]
    public DiscordPenaltySetting[] DiscordPenaltyMuteSettings { get; set; } =
    [
        new() { Name = "Color", Value = "" },
        new() { Name = "Webhook", Value = "" },
        new() { Name = "ThumbnailUrl", Value = "" },
        new() { Name = "ImageUrl", Value = "" },
        new() { Name = "Footer", Value = "" },
        new() { Name = "Time", Value = "{relative}" },
    ];

    [JsonPropertyName("DiscordPenaltyGagSettings")]
    public DiscordPenaltySetting[] DiscordPenaltyGagSettings { get; set; } =
    [
        new() { Name = "Color", Value = "" },
        new() { Name = "Webhook", Value = "" },
        new() { Name = "ThumbnailUrl", Value = "" },
        new() { Name = "ImageUrl", Value = "" },
        new() { Name = "Footer", Value = "" },
        new() { Name = "Time", Value = "{relative}" },
    ];

    [JsonPropertyName("DiscordPenaltySilenceSettings")]
    public DiscordPenaltySetting[] DiscordPenaltySilenceSettings { get; set; } =
    [
        new() { Name = "Color", Value = "" },
        new() { Name = "Webhook", Value = "" },
        new() { Name = "ThumbnailUrl", Value = "" },
        new() { Name = "ImageUrl", Value = "" },
        new() { Name = "Footer", Value = "" },
        new() { Name = "Time", Value = "{relative}" },
    ];

    [JsonPropertyName("DiscordPenaltyWarnSettings")]
    public DiscordPenaltySetting[] DiscordPenaltyWarnSettings { get; set; } =
    [
        new() { Name = "Color", Value = "" },
        new() { Name = "Webhook", Value = "" },
        new() { Name = "ThumbnailUrl", Value = "" },
        new() { Name = "ImageUrl", Value = "" },
        new() { Name = "Footer", Value = "" },
        new() { Name = "Time", Value = "{relative}" },
    ];
    
    [JsonPropertyName("DiscordAssociatedAccountsSettings")]
    public DiscordPenaltySetting[] DiscordAssociatedAccountsSettings { get; set; } =
    [
        new() { Name = "Color", Value = "" },
        new() { Name = "Webhook", Value = "" },
        new() { Name = "ThumbnailUrl", Value = "" },
        new() { Name = "ImageUrl", Value = "" },
        new() { Name = "Footer", Value = "" },
        new() { Name = "Time", Value = "{relative}" },
    ];
}

public class CustomServerCommandData
{
    [JsonPropertyName("Flag")]
    public string Flag { get; set; } = "@css/generic";

    [JsonPropertyName("DisplayName")]
    public string DisplayName { get; set; } = "";

    [JsonPropertyName("Command")]
    public string Command { get; set; } = "";

    [JsonPropertyName("ExecuteOnClient")]
    public bool ExecuteOnClient { get; set; } = false;
}

public class MenuConfig
{
    [JsonPropertyName("MenuType")] public string MenuType { get; set; } = "selectable";

    [JsonPropertyName("Durations")]
    public DurationItem[] Durations { get; set; } =
    [
        new() { Name = "1 минута", Duration = 1 },
        new() { Name = "5 минут", Duration = 5 },
        new() { Name = "15 минут", Duration = 15 },
        new() { Name = "1 час", Duration = 60 },
        new() { Name = "1 день", Duration = 60 * 24 },
        new() { Name = "7 дней", Duration = 60 * 24 * 7 },
        new() { Name = "14 дней", Duration = 60 * 24 * 14 },
        new() { Name = "30 дней", Duration = 60 * 24 * 30 },
        new() { Name = "Навсегда", Duration = 0 }
    ];

    [JsonPropertyName("BanReasons")]
    public List<string> BanReasons { get; set; } =
    [
        "Читы",
        "Нарушение правил голосового чата",
        "Нарушение правил текстового чата",
        "Неуважение к администрации",
        "Другая причина"
    ];

    [JsonPropertyName("KickReasons")]
    public List<string> KickReasons { get; set; } =
    [
        "Нарушение правил голосового чата",
        "Нарушение правил текстового чата",
        "Неуважение к администрации",
        "Другая причина"
    ];

    [JsonPropertyName("WarnReasons")]
    public List<string> WarnReasons { get; set; } =
    [
        "Нарушение правил голосового чата",
        "Нарушение правил текстового чата",
        "Неуважение к администрации",
        "Другая причина"
    ];

    [JsonPropertyName("MuteReasons")]
    public List<string> MuteReasons { get; set; } =
    [
        "Реклама",
        "Спам",
        "Злоупотребление камерой наблюдателя",
        "Разжигание ненависти",
        "Неуважение к администрации",
        "Другая причина"
    ];

    [JsonPropertyName("AdminFlags")]
    public AdminFlag[] AdminFlags { get; set; } =
    [
        new() { Name = "Generic", Flag = "@css/generic" },
        new() { Name = "Chat", Flag = "@css/chat" },
        new() { Name = "Change Map", Flag = "@css/changemap" },
        new() { Name = "Slay", Flag = "@css/slay" },
        new() { Name = "Kick", Flag = "@css/kick" },
        new() { Name = "Ban", Flag = "@css/ban" },
        new() { Name = "Perm Ban", Flag = "@css/permban" },
        new() { Name = "Unban", Flag = "@css/unban" },
        new() { Name = "Show IP", Flag = "@css/showip" },
        new() { Name = "Cvar", Flag = "@css/cvar" },
        new() { Name = "Rcon", Flag = "@css/rcon" },
        new() { Name = "Root (all flags)", Flag = "@css/root" }
    ];
}

public class OtherSettings
{
    [JsonPropertyName("ShowActivityType")]
    public int ShowActivityType { get; set; } = 2;

    [JsonPropertyName("TeamSwitchType")]
    public int TeamSwitchType { get; set; } = 1;

    [JsonPropertyName("KickTime")]
    public int KickTime { get; set; } = 5;

    /// <summary>No longer enforces anything: IP addresses never ban (only the SteamID64 of a ban is enforced). Kept so old configs load; 1 still stores the player's IP in new ban rows for the site.</summary>
    [JsonPropertyName("BanType")]
    public int BanType { get; set; } = 1;

    [JsonPropertyName("TimeMode")]
    public int TimeMode { get; set; } = 1;

    [JsonPropertyName("DisableDangerousCommands")]
    public bool DisableDangerousCommands { get; set; } = true;

    [JsonPropertyName("MaxBanDuration")]
    public int MaxBanDuration { get; set; } = 60 * 24 * 7;
    
    // fork: 0 = no mute limits (1.5.x had none); a positive value enables upstream's checks
    [JsonPropertyName("MaxMuteDuration")]
    public int MaxMuteDuration { get; set; } = 0;

    [JsonPropertyName("ExpireOldIpBans")]
    public int ExpireOldIpBans { get; set; } = 0;

    [JsonPropertyName("ReloadAdminsEveryMapChange")]
    public bool ReloadAdminsEveryMapChange { get; set; } = false;

    [JsonPropertyName("DisconnectedPlayersHistoryCount")]
    public int DisconnectedPlayersHistoryCount { get; set; } = 10;
    
    // fork: off by default, 1.5.x had no such notification
    [JsonPropertyName("NotifyPenaltiesToAdminOnConnect")]
    public bool NotifyPenaltiesToAdminOnConnect { get; set; } = false;
    
    [JsonPropertyName("ShowBanMenuIfNoTime")]
    public bool ShowBanMenuIfNoTime { get; set; } = true;
    
    [JsonPropertyName("UserMessageGagChatType")]
    public bool UserMessageGagChatType { get; set; } = false;

    /// <summary>
    /// Seconds a connection may stay unverified (ban/mute state not readable: database down, queue full, plugin not
    /// ready, authorization not finished) before it is disconnected. Counted from the first time the plugin sees the
    /// connection and never restarted (also not for a hot reload: from the reload). Until the check completes the player
    /// cannot publish free text. Nothing is written to the database for such a player. Clamped to 10..600.
    /// </summary>
    [JsonPropertyName("UnverifiedConnectionTimeoutSeconds")]
    public int UnverifiedConnectionTimeoutSeconds { get; set; } = 45;

    /// <summary>
    /// Command names (without trigger and without the css_ prefix, e.g. "rank", "top") that a gagged/silenced player may
    /// still run by typing a chat trigger ("!rank"). Only commands of <b>other plugins</b> that never relay player text to
    /// other players belong here. These commands can be called without arguments only; text after their name is dropped.
    /// Everything else typed with a trigger by a gagged player is dropped. This plugin's own
    /// commands are decided by a fixed list of verified keys (css_admin, css_penalties, css_history, css_who, css_players,
    /// css_warns, css_adminhelp, css_disconnected, css_hide, css_hidecomms), under any alias; names of this plugin's own
    /// commands in this list are ignored (a dangerous own command cannot be allowed here).
    /// </summary>
    [JsonPropertyName("GagAllowedChatCommands")]
    public List<string> GagAllowedChatCommands { get; set; } = new();
    
    // fork: off by default; it only adds the "associated accounts" admin notice. IP addresses never ban anybody.
    [JsonPropertyName("CheckMultiAccountsByIp")]
    public bool CheckMultiAccountsByIp { get; set; } = false;

    [JsonPropertyName("AdditionalCommandsToLog")]
    public List<string> AdditionalCommandsToLog { get; set; } = new();
    /// <summary>No longer used for enforcement (IP addresses never ban); only keeps IPs out of new ban rows.</summary>
    [JsonPropertyName("IgnoredIps")]
    public List<string> IgnoredIps { get; set; } = new();
}

public class CS2_SimpleAdminConfig : BasePluginConfig
{
    public Hud.Site.HudSiteOptions HudSite { get; set; } = new();
    [JsonPropertyName("ConfigVersion")] public override int Version { get; set; } = 25;

    [JsonPropertyName("DatabaseConfig")] 
    public DatabaseConfig DatabaseConfig { get; set; } = new();
 
    [JsonPropertyName("OtherSettings")]
    public OtherSettings OtherSettings { get; set; } = new();

    [JsonPropertyName("ServerChatExport")]
    public Infrastructure.ServerChatExportConfig ServerChatExport { get; set; } = new();

    [JsonPropertyName("EnableMetrics")]
    public bool EnableMetrics { get; set; } = true;

    [JsonPropertyName("EnableUpdateCheck")]
    public bool EnableUpdateCheck { get; set; } = true;

    [JsonPropertyName("Timezone")]
    public string Timezone { get; set; } = "Europe/Moscow";

    [JsonPropertyName("WarnThreshold")]
    public Dictionary<int, string> WarnThreshold { get; set; } = new()
    {
        { 998, "css_addban STEAMID64 60 \"3/4 Warn\"" },
        { 999, "css_ban #USERID 120 \"4/4 Warn\"" },
    };

    /// <summary>
    /// Deprecated and ignored for penalties: bans, mutes, gags, silences and warns are network-wide whatever this says
    /// (an old config with false behaves like true). The property stays so existing config files still load. Admin rights
    /// and groups keep their own per-server scope (sa_admins.server_id / sa_groups_servers).
    /// </summary>
    [JsonPropertyName("MultiServerMode")]
    public bool MultiServerMode { get; set; } = true;

    [JsonPropertyName("Discord")]
    public Discord Discord { get; set; } = new();

    [JsonPropertyName("DefaultMaps")]
    public List<string> DefaultMaps { get; set; } = new();

    [JsonPropertyName("WorkshopMaps")]
    public Dictionary<string, long?> WorkshopMaps { get; set; } = new();

    [JsonPropertyName("CustomServerCommands")]
    public List<CustomServerCommandData> CustomServerCommands { get; set; } = new();

    [JsonPropertyName("MenuConfig")]
    public MenuConfig MenuConfigs { get; set; } = new();
}


public class DatabaseConfig
{
    [JsonPropertyName("DatabaseType")]
    public string DatabaseType { get; set; } = "SQLite";
    
    [JsonPropertyName("SqliteFilePath")]
    public string SqliteFilePath { get; set; } = "cs2-simpleadmin.sqlite";

    [JsonPropertyName("DatabaseHost")]
    public string DatabaseHost { get; set; } = "";

    [JsonPropertyName("DatabasePort")]
    public int DatabasePort { get; set; } = 3306;

    [JsonPropertyName("DatabaseUser")]
    public string DatabaseUser { get; set; } = "";

    [JsonPropertyName("DatabasePassword")]
    public string DatabasePassword { get; set; } = "";

    [JsonPropertyName("DatabaseName")]
    public string DatabaseName { get; set; } = "";
    
    [JsonPropertyName("DatabaseSSlMode")]
    public string DatabaseSSlMode { get; set; } = "preferred";
}

public enum DatabaseType
{
    MySQL,
    SQLite
}
