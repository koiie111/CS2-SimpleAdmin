using CounterStrikeSharp.API;
using CounterStrikeSharp.API.Core;
using System.Collections.Frozen;
using CounterStrikeSharp.API.Core.Attributes;
using CounterStrikeSharp.API.Core.Capabilities;
using CounterStrikeSharp.API.Modules.Commands;
using CounterStrikeSharp.API.Modules.Commands.Targeting;
using CounterStrikeSharp.API.Modules.Memory.DynamicFunctions;
using CS2_SimpleAdmin.Database;
using CS2_SimpleAdmin.Infrastructure;
using CS2_SimpleAdmin.Managers;
using CS2_SimpleAdmin.Menus;
using CS2_SimpleAdminApi;
using Microsoft.Extensions.Logging;
using MySqlConnector;

namespace CS2_SimpleAdmin;

[MinimumApiVersion(369)]
public partial class CS2_SimpleAdmin : BasePlugin, IPluginConfig<CS2_SimpleAdminConfig>
{
    // Set by the constructor CSS calls. It used to be "= new()": the static initializer then built a second plugin
    // object whose BasePlugin constructor registered listeners with CSS on every (re)load.
    internal static CS2_SimpleAdmin Instance { get; private set; } = null!;

    public CS2_SimpleAdmin()
    {
        Instance = this;
    }

    private static CS2_SimpleAdminConfig? _configWithoutPlugin;
    internal static FrozenSet<string> AllowedForeignChatCommands = Array.Empty<string>().ToFrozenSet(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Config of the running plugin. Code that has no plugin instance (unit tests, tools) gets a config set via
    /// <see cref="UseConfigWithoutPlugin"/>.
    /// </summary>
    internal static CS2_SimpleAdminConfig CurrentConfig =>
        (Instance as CS2_SimpleAdmin)?.Config ?? _configWithoutPlugin ?? throw new InvalidOperationException("plugin not loaded");

    internal static void UseConfigWithoutPlugin(CS2_SimpleAdminConfig config) => _configWithoutPlugin = config;

    public override string ModuleName => "CS2-SimpleAdmin" + (Helper.IsDebugBuild ? " (DEBUG)" : " (RELEASE)");
    public override string ModuleDescription => "Simple admin plugin for Counter-Strike 2 :)";
    public override string ModuleAuthor => "daffyy";
    // fork: CI stamps "<VERSION>-fork.<run>" so the loaded build is visible in css_plugins list
    public override string ModuleVersion =>
        (typeof(CS2_SimpleAdmin).Assembly
            .GetCustomAttributes(typeof(System.Reflection.AssemblyInformationalVersionAttribute), false)
            .FirstOrDefault() as System.Reflection.AssemblyInformationalVersionAttribute)?.InformationalVersion.Split('+')[0]
        ?? "1.9.0";
    
    public override void Load(bool hotReload)
    {
        Instance = this;
        GameThread.Capture();
        Runtime.Restart();
        if (hotReload)
        {
            ServerLoaded = false;
            _serverLoading = false;
            
            CacheManager?.Dispose();
            CacheManager = new CacheManager();
            
            // OnGameServerSteamAPIActivated();
            OnMapStart(string.Empty);

        }

        // Players who are already connected (hot reload, css_plugins load mid-map) get their sessions right now, not after a
        // timer: from here on their connection is "unverified" (no free text, see ChatGuard) until their penalties are read
        // from the shared database, and their verification deadline starts counting. CounterStrikeSharp loads a reloaded
        // plugin into a fresh AssemblyLoadContext, so nothing of the previous instance's penalty state can be carried over;
        // the database is the only source, and until it answers the conservative state is "no text".
        AdoptConnectedPlayers();
        _cBasePlayerControllerSetPawnFunc = new MemoryFunctionVoid<CBasePlayerController, CCSPlayerPawn, bool, bool>(GameData.GetSignature("CBasePlayerController_SetPawn"));

        SimpleAdminApi = new Api.CS2_SimpleAdminApi();
        Capabilities.RegisterPluginCapability(ICS2_SimpleAdminApi.PluginCapability, () => SimpleAdminApi);

        PlayersTimer?.Kill();
        PlayersTimer = null;
        PlayerManager.CheckPlayersTimer();
        
        // Diagnostics: queue sizes, handler/apply latency percentiles, DB/HTTP counters (@css/root)
        AddCommand("css_admin_legacy", "Open the admin HUD in chat for this connection", Hud.AdminHud.OpenLegacy);
        AddCommand("css_sa_antiflood", "Настройки антифлуда [reload]", OnFloodCommand);
        AddCommand("css_sa_perf", "CS2-SimpleAdmin performance counters ([reset])", OnPerfCommand);

        Menus.MenuManager.Instance.InitializeDefaultCategories();
        BasicMenu.Initialize();
        if (Hud.AdminHud.Configured) Hud.Site.SiteHud.Initialize(Config.HudSite);
    }

    /// <summary>Game thread: starts the verified-connection flow for every human that is connected right now.</summary>
    private void AdoptConnectedPlayers()
    {
        PlayersInfo.Clear();
        CachedPlayers.Clear();
        BotPlayers.Clear();
        Runtime.Sessions.Clear();

        CCSPlayerController[] connected;
        try
        {
            connected = Utilities.GetPlayers().Where(p => p.IsValid && p is { Connected: PlayerConnectedState.Connected, IsHLTV: false }).ToArray();
        }
        catch (NativeException)
        {
            // Cold server start: CounterStrikeSharp loads plugins before the game globals exist
            // ("Global Variables not initialized yet"), and nobody can be connected yet.
            return;
        }

        foreach (var player in connected)
        {
            if (player.IsBot)
            {
                BotPlayers.Add(player);
                continue;
            }

            CachedPlayers.Add(player);
            PlayerManager.LoadPlayerData(player, true);
        }
    }

    public override void OnAllPluginsLoaded(bool hotReload)
    {
        try
        {
            MenuApi = Hud.AdminHud.Configured ? null : MenuCapability.Get();
        }
        catch (Exception ex)
        {
            Logger.LogError("Unable to load required plugins ... \n{exception}", ex.Message);
            Unload(false);
        }

        RegisterEvents();
        AddTimer(0.5f, () =>
        {
            RegisterCommands.InitializeCommands();
            if (_floodRevision == 0) QueueFloodProfile(true);
        });
        // Admins are reloaded by ServerManager once ServerId is known (or on its failure paths).
        // Loading the plugin mid-map (css_plugins load) fires no map start, so kick server loading off ourselves.
        AddTimer(5.0f, () =>
        {
            if (!ServerLoaded) OnGameServerSteamAPIActivated();
        });

        if (!CoreConfig.UnlockConCommands)
        {
            _logger?.LogError(
                $"⚠️ Warning: 'UnlockConCommands' is disabled in core.json. " +
                $"Players will not be automatically banned when kicked and will be able " +
                $"to rejoin the server for 60 seconds. " +
                $"To enable instant banning, set 'UnlockConCommands': true"
            );
        }
    }

    private ServerChatExport? _chatExport;

    public void OnConfigParsed(CS2_SimpleAdminConfig config)
    {
        _logger = Logger; // fork: before UpdateConfig so its warnings are logged
        Helper.UpdateConfig(config);
        Helper.MigrateLegacyDatabaseConfig(config);
        Helper.ApplyLegacyOtherSettings(config);

        Config = config;
        Hud.Site.SiteHud.Shutdown();
        AllowedForeignChatCommands = ChatGate.PrepareForeign(config.OtherSettings.GagAllowedChatCommands);

        bool missing = false;
        var cssPath = Path.Combine(Server.GameDirectory, "csgo", "addons", "counterstrikesharp");
        var pluginsPath = Path.Combine(cssPath, "plugins");
        var sharedPath = Path.Combine(cssPath, "shared");

        bool nativeMenus = string.Equals(config.MenuConfigs.MenuType, "panorama", StringComparison.OrdinalIgnoreCase);
        foreach (var plugin in _requiredPlugins.Where(_ => !nativeMenus))
        {
            var pluginDirPath = Path.Combine(pluginsPath, plugin);
            var pluginDllPath = Path.Combine(pluginDirPath, $"{plugin}.dll");

            if (!Directory.Exists(pluginDirPath))
            {
                _logger?.LogError(
                    $"❌ Plugin directory '{plugin}' missing at: {pluginDirPath}"
                );
                missing = true;
            }

            if (!File.Exists(pluginDllPath))
            {
                _logger?.LogError(
                    $"❌ Plugin DLL '{plugin}.dll' missing at: {pluginDllPath}"
                );
                missing = true;
            }
        }

        foreach (var shared in _requiredShared.Where(name => !nativeMenus || name is "CS2-SimpleAdminApi" or "MenuManagerApi"))
        {
            var sharedDirPath = Path.Combine(sharedPath, shared);
            var sharedDllPath = Path.Combine(sharedDirPath, $"{shared}.dll");

            if (!Directory.Exists(sharedDirPath))
            {
                _logger?.LogError(
                    $"❌ Shared library directory '{shared}' missing at: {sharedDirPath}"
                );
                missing = true;
            }

            if (!File.Exists(sharedDllPath))
            {
                _logger?.LogError(
                    $"❌ Shared library DLL '{shared}.dll' missing at: {sharedDllPath}"
                );
                missing = true;
            }
        }
        
        if (missing)
        {
            Server.ExecuteCommand($"css_plugins unload {ModuleDirectory}");
            return;
        }

        Instance = this;
        GameThread.Capture();
        Runtime.Restart();
        
    if (Config.DatabaseConfig.DatabaseType.Contains("mysql", StringComparison.CurrentCultureIgnoreCase))
    {
        if (string.IsNullOrWhiteSpace(config.DatabaseConfig.DatabaseHost) ||
            string.IsNullOrWhiteSpace(config.DatabaseConfig.DatabaseName) ||
            string.IsNullOrWhiteSpace(config.DatabaseConfig.DatabaseUser))
        {
            throw new Exception("[CS2-SimpleAdmin] You need to setup MySQL credentials in config!");
        }

        var builder = new MySqlConnectionStringBuilder()
        {
            Server = config.DatabaseConfig.DatabaseHost,
            Database = config.DatabaseConfig.DatabaseName,
            UserID = config.DatabaseConfig.DatabaseUser,
            Password = config.DatabaseConfig.DatabasePassword,
            Port = (uint)config.DatabaseConfig.DatabasePort,
            SslMode = Enum.TryParse(config.DatabaseConfig.DatabaseSSlMode, true, out MySqlSslMode sslMode)
                        ? sslMode
                        : MySqlSslMode.Preferred,
            Pooling = true,
            // Deadlines for every connect/query, so a stalled DB frees the bounded DB workers instead of holding them
            ConnectionTimeout = 10,
            DefaultCommandTimeout = 30,
            // Rows edited by the site may contain 0000-00-00 dates; read them as DateTime.MinValue instead of failing the whole cache load
            ConvertZeroDateTime = true,
        };

        DbConnectionString = builder.ConnectionString;
        DatabaseProvider = new MySqlDatabaseProvider(DbConnectionString);
    }
    else 
    {
        if (string.IsNullOrWhiteSpace(config.DatabaseConfig.SqliteFilePath))
        {
            throw new Exception("[CS2-SimpleAdmin] You need to specify SQLite file path in config!");
        }
        
        DatabaseProvider = new SqliteDatabaseProvider(ModuleDirectory + "/" + config.DatabaseConfig.SqliteFilePath);
    }

        // No waiting here: OnConfigParsed runs on the server thread, also when the plugin is (re)loaded on a live
        // server. Connect + migrations run in the background; commands report the state until it is ready.
        Time.Configure(config.DatabaseConfig.DatabaseType, config.Timezone);
        Runtime.Start(DatabaseProvider is SqliteDatabaseProvider);
        StartDatabaseInitialization();

        if (!Directory.Exists(ModuleDirectory + "/data"))
        {
            Directory.CreateDirectory(ModuleDirectory + "/data");
        }

        _ = _chatExport?.Stop();
        _chatExport = ServerChatExport.Start(config.ServerChatExport, Path.Combine(ModuleDirectory, "data"), Logger);
        _localizer = Localizer;

        if (!string.IsNullOrEmpty(Config.Discord.DiscordLogWebhook))
            DiscordWebhookClientLog = new DiscordManager(Config.Discord.DiscordLogWebhook);

        if (Config.EnableUpdateCheck)
            Runtime.Http?.TryEnqueue("update-check", _ => PluginInfo.CheckVersion(ModuleVersion, Logger));

        RefreshAdminHelpInBackground(); // css_adminhelp prints this managed copy; no file I/O on the game thread
        
        PermissionManager = new PermissionManager(DatabaseProvider);
        BanManager = new BanManager(DatabaseProvider);
        MuteManager = new MuteManager(DatabaseProvider);
        WarnManager = new WarnManager(DatabaseProvider);
    }

    internal static TargetResult? GetTarget(CommandInfo command, int argument = 1)
    {
        var matches = command.GetArgTargetResult(argument);

        if (!matches.Any())
        {
            command.ReplyToCommand($"Игрок {command.GetArg(argument)} не найден.");
            return null;
        }

        if (command.GetArg(argument).StartsWith('@'))
            return matches;

        if (matches.Count() == 1)
            return matches;

        command.ReplyToCommand($"Найдено несколько игроков по запросу «{command.GetArg(argument)}».");
        return null;
    }

    public override void Unload(bool hotReload)
    {
        Hud.AdminHud.Reset();
        Hud.Site.SiteHud.Shutdown();
        CustomCommandRegistry.RegisterWithServer = null;
        // Cancel and invalidate background work first; never wait for it here (game thread).
        _ = _chatExport?.Stop();
        _chatExport = null;
        _flood.Clear();
        _floodRevision = 0;
        Runtime.Stop();
        PeriodicMaintenance.Reset();
        CacheManager?.Dispose();
        CacheManager = null;
        PlayersTimer?.Kill();
        PlayersTimer = null;
        PlayerPenaltyManager.RemoveAllPenalties();
        
        ResetHideTransitions();
        UnregisterEvents();
        
        if (hotReload)
            PlayersInfo.Clear();
        else
            Server.ExecuteCommand($"css_plugins unload {ModuleDirectory}");
    }
}
