using System.Collections;
using CounterStrikeSharp.API;
using CounterStrikeSharp.API.Core;
using CounterStrikeSharp.API.Core.Translations;
using CounterStrikeSharp.API.Modules.Admin;
using CounterStrikeSharp.API.Modules.Commands;
using CounterStrikeSharp.API.Modules.Cvars;
using CounterStrikeSharp.API.Modules.Entities;
using CounterStrikeSharp.API.Modules.Menu;
using CounterStrikeSharp.API.Modules.Utils;
using CS2_SimpleAdmin.Infrastructure;
using CS2_SimpleAdmin.Managers;
using CS2_SimpleAdmin.Menus;
using CS2_SimpleAdminApi;
using Microsoft.Extensions.Logging;
using System.Globalization;
using System.Reflection;
using System.Text.Json;
using CounterStrikeSharp.API.ValveConstants.Protobuf;
using CS2_SimpleAdmin.Models;
using MenuManager;
using System.Diagnostics.CodeAnalysis;
using TimerFlags = CounterStrikeSharp.API.Modules.Timers.TimerFlags;

namespace CS2_SimpleAdmin;

public partial class CS2_SimpleAdmin
{
    /// <summary>
    /// Handles the command that shows active penalties and warns for the caller or specified player.
    /// Queries warnings and mute status, formats them locally, and sends the result to caller's chat.
    /// </summary>
    /// <param name="caller">The player issuing this command.</param>
    /// <param name="command">Command input parameters.</param>
    [CommandHelper(usage: "[#userid or name]", whoCanExecute: CommandUsage.CLIENT_ONLY)]
    public void OnPenaltiesCommand(CCSPlayerController? caller, CommandInfo command)
    {
        if (caller == null || !caller.IsValid || !caller.UserId.HasValue || DatabaseProvider == null)
            return;
        
        var steamId = caller.SteamID;

        if (!string.IsNullOrEmpty(command.GetArg(1)) && AdminManager.PlayerHasPermissions(new SteamID(caller.SteamID), "@css/kick"))
        {
            var targets = GetTarget(command);

            if (targets == null)
                return;

            var playersToTarget = targets.Players.Where(player => player is { IsValid: true, IsHLTV: false }).ToList();
            if (playersToTarget.Count != 1)
            {
                command.ReplyToCommand("Можно выбрать только одного игрока.");
                return;
            }

            var target = playersToTarget[0];
            if (!target.UserId.HasValue || !caller.CanTarget(target)) return;

            // Only the user id was reassigned before, so every lookup below used the caller's own penalties
            steamId = target.SteamID;
        }

        // PlayersInfo is filled by the async connect load; a target who joined a moment ago may not be in it yet
        if (!PlayersInfo.ContainsKey(steamId))
        {
            command.ReplyToCommand("Данные игрока ещё загружаются. Попробуйте чуть позже.");
            return;
        }

        if (!EnsureDatabaseReady(command)) return;

        // Everything native/mutable is read here, on the game thread; the worker only gets these values
        var targetInfo = PlayersInfo[steamId];
        var callerLanguage = caller.GetLanguage();
        var callerSlot = caller.Slot;
        var callerSteamId = caller.SteamID;

        if (!Runtime.TryQueueDb("penalties-info", async _ =>
        {
            try
            {
                var warns = await WarnManager.GetPlayerWarns(targetInfo, false);

                // Check if the player is muted
                var activeMutes = await MuteManager.IsPlayerMuted(targetInfo.SteamId.SteamId64.ToString());

                Dictionary<PenaltyType, List<string>> mutesList = new()
                {
                    { PenaltyType.Gag, [] },
                    { PenaltyType.Mute, [] },
                    { PenaltyType.Silence, [] }
                };

                List<string> warnsList = [];

                bool found = false;
                foreach (var warn in warns.TakeWhile(warn => (string)warn.status == "ACTIVE"))
                {
                    DateTime ends = warn.ends;
                    if (_localizer == null) continue;
                    using (new WithTemporaryCulture(callerLanguage))
                        warnsList.Add(_localizer["sa_player_penalty_info_active_warn", ends.ToLocalTime().ToString(CultureInfo.CurrentCulture), (string)warn.reason]);
                    found = true;
                }

                if (!found)
                {
                    if (_localizer != null)
                        warnsList.Add(_localizer["sa_player_penalty_info_no_active_warn"]);
                }

                if (activeMutes.Count > 0)
                {
                    foreach (var mute in activeMutes)
                    {
                        string muteType = mute.type;
                        DateTime ends = mute.ends;
                        using (new WithTemporaryCulture(callerLanguage))
                        {
                            switch (muteType)
                            {
                                // Apply mute penalty based on mute type
                                case "GAG":
                                    if (_localizer != null)
                                        mutesList[PenaltyType.Gag].Add(_localizer["sa_player_penalty_info_active_gag", ends.ToLocalTime().ToString(CultureInfo.CurrentCulture)]);
                                    break;
                                case "MUTE":
                                    if (_localizer != null)
                                        mutesList[PenaltyType.Mute].Add(_localizer["sa_player_penalty_info_active_mute", ends.ToLocalTime().ToString(CultureInfo.CurrentCulture)]);
                                    break;
                                default:
                                    if (_localizer != null)
                                        mutesList[PenaltyType.Silence].Add(_localizer["sa_player_penalty_info_active_silence", ends.ToLocalTime().ToString(CultureInfo.CurrentCulture)]);
                                    break;
                            }
                        }
                    }
                }

                if (_localizer != null)
                {
                    if (mutesList[PenaltyType.Gag].Count == 0)
                        mutesList[PenaltyType.Gag].Add(_localizer["sa_player_penalty_info_no_active_gag"]);
                    if (mutesList[PenaltyType.Mute].Count == 0)
                        mutesList[PenaltyType.Mute].Add(_localizer["sa_player_penalty_info_no_active_mute"]);
                    if (mutesList[PenaltyType.Silence].Count == 0)
                        mutesList[PenaltyType.Silence].Add(_localizer["sa_player_penalty_info_no_active_silence"]);
                }

                await Runtime.OnGameThread(() =>
                {
                    // The caller may have left (or the slot been reused) while the queries ran
                    var target = Utilities.GetPlayerFromSlot(callerSlot);
                    if (target is not { IsValid: true } || target.SteamID != callerSteamId) return;
                    target.SendLocalizedMessage(_localizer, "sa_player_penalty_info",
                    [
                        targetInfo.Name,
                        targetInfo.TotalBans,
                        targetInfo.TotalGags,
                        targetInfo.TotalMutes,
                        targetInfo.TotalSilences,
                        targetInfo.TotalWarns,
                        string.Join("\n", mutesList.SelectMany(kvp => kvp.Value)),
                        string.Join("\n", warnsList)
                    ]);
                });
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _logger?.LogError($"Error processing player information: {ex}");
            }
        }))
            command.ReplyToCommand("[CS2-SimpleAdmin] Сервер занят. Попробуйте чуть позже.");
    }

    /// <summary>
    /// Toggles the admin voice listening mode or mutes/unmutes all players' voice.
    /// Sends confirmation messages accordingly.
    /// </summary>
    /// <param name="caller">The player issuing this command.</param>
    /// <param name="command">Command input parameters.</param>
    [RequiresPermissions("@css/chat")]
    [CommandHelper(whoCanExecute: CommandUsage.CLIENT_ONLY)]
    public void OnAdminVoiceCommand(CCSPlayerController? caller, CommandInfo command)
    {
        if (caller == null || !caller.IsValid)
            return;

        if (command.ArgCount > 1)
        {
            if (command.GetArg(2).ToLower().Equals("muteAll"))
            {
                caller.SendLocalizedMessage(_localizer, "sa_admin_voice_mute_all");
                foreach (var player in Helper.GetValidPlayers().Where(p => p != caller && !AdminManager.PlayerHasPermissions(new SteamID(p.SteamID), "@css/chat")))
                {
                    player.VoiceFlags = VoiceFlags.Muted;
                }
            }
            
            if (command.GetArg(2).ToLower().Equals("unmuteAll"))
            {
                caller.SendLocalizedMessage(_localizer, "sa_admin_voice_unmute_all");
                foreach (var player in Helper.GetValidPlayers().Where(p => p != caller))
                {
                    if (PlayerPenaltyManager.GetPlayerPenalties(player.Slot, [PenaltyType.Silence, PenaltyType.Mute]).Count == 0)
                        player.VoiceFlags = VoiceFlags.Normal;
                }
            }

            return;
        }
        
        var enabled = caller.VoiceFlags.HasFlag(VoiceFlags.ListenAll);
        var messageKey = enabled 
            ? "sa_admin_voice_unlisten_all" 
            : "sa_admin_voice_listen_all";

        caller.SendLocalizedMessage(_localizer, messageKey);
        caller.VoiceFlags ^= VoiceFlags.ListenAll;
    }
    
    /// <summary>
    /// Opens the admin menu for the caller.
    /// </summary>
    /// <param name="caller">The player issuing the command.</param>
    /// <param name="command">Command input parameters.</param>
    [RequiresPermissions("@css/generic")]
    [CommandHelper(whoCanExecute: CommandUsage.CLIENT_ONLY)]
    public void OnAdminCommand(CCSPlayerController? caller, CommandInfo command)
    {
        if (caller == null || !caller.IsValid)
            return;

        if (Hud.AdminHud.Configured) Hud.Game.GameHud.Show(caller);
        else AdminMenu.OpenMenu(caller);
    }

    /// <summary>
    /// Displays admin help text read from a file.
    /// Outputs lines one at a time as replies to the command.
    /// </summary>
    /// <param name="caller">The player issuing the command.</param>
    /// <param name="command">Command input parameters.</param>
    [RequiresPermissions("@css/generic")]
    public void OnAdminHelpCommand(CCSPlayerController? caller, CommandInfo command)
    {
        // The file is read in the background (RefreshAdminHelpInBackground); this callback only prints the managed
        // copy: at most AdminHelpCache.MaxLines lines, no disk access.
        RefreshAdminHelpInBackground();
        if (!AdminHelp.IsLoaded)
        {
            command.ReplyToCommand("[CS2-SimpleAdmin] Список команд ещё загружается. Попробуйте чуть позже.");
            return;
        }

        foreach (var line in AdminHelp.Lines)
            command.ReplyToCommand(line);
        if (AdminHelp.OmittedLines > 0)
            command.ReplyToCommand($"Остальные команды ({AdminHelp.OmittedLines}) доступны в admin_help.txt.");
    }

    internal static readonly AdminHelpCache AdminHelp = new();

    /// <summary>Queues a background (re)read of admin_help.txt; the game thread never waits for it.</summary>
    internal void RefreshAdminHelpInBackground()
    {
        var path = ModuleDirectory + "/admin_help.txt";
        Runtime.Http?.TryEnqueue("admin-help", _ =>
        {
            AdminHelp.Refresh(path, static line => line.ReplaceColorTags());
            return Task.CompletedTask;
        });
    }

    /// <summary>
    /// Handles adding a new admin with specified SteamID, name, flags, immunity, and duration.
    /// </summary>
    /// <param name="caller">The player issuing the command.</param>
    /// <param name="command">Command input parameters.</param>
    [CommandHelper(minArgs: 4, usage: "<steamid> <name> <flags/groups> <immunity> <duration>", whoCanExecute: CommandUsage.CLIENT_AND_SERVER)]
    [RequiresPermissions("@css/root")]
    public void OnAddAdminCommand(CCSPlayerController? caller, CommandInfo command)
    {
        if (DatabaseProvider == null) return;

        if (!Helper.ValidateSteamId(command.GetArg(1), out var steamId) || steamId == null)
        {
            command.ReplyToCommand($"Неверный SteamID64.");
            return;
        }

        var steamid = steamId.SteamId64.ToString();

        if (command.GetArg(2).Length <= 0)
        {
            command.ReplyToCommand($"Неверный ник игрока.");
            return;
        }
        if (!command.GetArg(3).Contains('@') && !command.GetArg(3).Contains('#'))
        {
            command.ReplyToCommand($"Неверный флаг или группа.");
            return;
        }

        var name = command.GetArg(2);
        var flags = command.GetArg(3);
        var globalAdmin = command.GetArg(4).ToLower().Equals("-g") || command.GetArg(5).ToLower().Equals("-g") ||
                          command.GetArg(6).ToLower().Equals("-g");
        int.TryParse(command.GetArg(4), out var immunity);
        var time = Math.Max(0, Helper.ParsePenaltyTime(command.GetArg(5)));

        AddAdmin(caller, steamid, name, flags, immunity, time, globalAdmin, command);
    }

    /// <summary>
    /// Adds admin permissions and groups for a player.
    /// </summary>
    /// <param name="caller">The player issuing the command.</param>
    /// <param name="steamid">SteamID as string identifying the player.</param>
    /// <param name="name">Player's name.</param>
    /// <param name="flags">Comma-separated admin flags/groups.</param>
    /// <param name="immunity">Admin immunity level.</param>
    /// <param name="time">Duration of permission (default 0 = permanent).</param>
    /// <param name="globalAdmin">Whether admin is global.</param>
    /// <param name="command">Optional command info for confirmation messages.</param>
    public static void AddAdmin(CCSPlayerController? caller, string steamid, string name, string flags, int immunity, int time = 0, bool globalAdmin = false, CommandInfo? command = null)
    {
        if (DatabaseProvider == null) return;
        
        var flagsList = flags.Split(',').Select(flag => flag.Trim()).ToList();
        if (!TryQueuePenaltyWork(caller, command, "admin-add", _ => Instance.PermissionManager.AddAdminBySteamId(steamid, name, flagsList, immunity, time, globalAdmin),
                globalAdmin ? OperationScope.Global : OperationScope.Server)) return; // a global admin row has no server_id by design

        Helper.LogCommand(caller, $"css_addadmin {steamid} {name} {flags} {immunity} {time}");

        var msg = $"Added '{flags}' flags to '{name}' ({steamid})";
        if (command != null)
            command.ReplyToCommand(msg);
        else if (caller != null && caller.IsValid)
            caller.PrintToChat(msg);
        else
            Server.PrintToConsole(msg);
    }

    /// <summary>
    /// Handles removing an admin's flags and groups by SteamID.
    /// </summary>
    /// <param name="caller">The player issuing the command.</param>
    /// <param name="command">Command input parameters.</param>
    [CommandHelper(minArgs: 1, usage: "<steamid>", whoCanExecute: CommandUsage.CLIENT_AND_SERVER)]
    [RequiresPermissions("@css/root")]
    public void OnDelAdminCommand(CCSPlayerController? caller, CommandInfo command)
    {
        if (DatabaseProvider == null) return;

        if (!Helper.ValidateSteamId(command.GetArg(1), out var steamId) || steamId == null)
        {
            command.ReplyToCommand($"Неверный SteamID64.");
            return;
        }

        var globalDelete = command.GetArg(2).ToLower().Equals("-g");

        RemoveAdmin(caller, steamId.SteamId64.ToString(), globalDelete, command);
    }

    /// <summary>
    /// Removes admin permissions and groups for a player.
    /// </summary>
    /// <param name="caller">The player issuing the command.</param>
    /// <param name="steamid">SteamID as string identifying the player.</param>
    /// <param name="globalDelete">Whether to delete globally.</param>
    /// <param name="command">Optional command info.</param>
    public void RemoveAdmin(CCSPlayerController? caller, string steamid, bool globalDelete = false, CommandInfo? command = null)
    {
        if (DatabaseProvider == null) return;
        if (!TryQueuePenaltyWork(caller, command, "admin-delete", _ => PermissionManager.DeleteAdminBySteamId(steamid, globalDelete),
                globalDelete ? OperationScope.Global : OperationScope.Server)) return;

        AddTimer(2, () =>
        {
            if (string.IsNullOrEmpty(steamid) || !SteamID.TryParse(steamid, out var steamId) ||
                steamId == null) return;
            if (PermissionManager.AdminCache.ContainsKey(steamId))
            {
                PermissionManager.AdminCache.TryRemove(steamId, out _);
            }

            AdminManager.ClearPlayerPermissions(steamId);
            AdminManager.RemovePlayerAdminData(steamId);
        }, CounterStrikeSharp.API.Modules.Timers.TimerFlags.STOP_ON_MAPCHANGE);

        Helper.LogCommand(caller, $"css_deladmin {steamid}");

        var msg = $"Removed flags from '{steamid}'";
        if (command != null)
            command.ReplyToCommand(msg);
        else if (caller != null && caller.IsValid)
            caller.PrintToChat(msg);
        else
            Server.PrintToConsole(msg);
    }

    /// <summary>
    /// Adds a new admin group with specified flags and immunity settings.
    /// </summary>
    /// <param name="caller">The player issuing the command.</param>
    /// <param name="command">Command input parameters.</param>
    [CommandHelper(minArgs: 3, usage: "<group_name> <flags> <immunity>", whoCanExecute: CommandUsage.CLIENT_AND_SERVER)]
    [RequiresPermissions("@css/root")]
    public void OnAddGroup(CCSPlayerController? caller, CommandInfo command)
    {
        if (DatabaseProvider == null) return;

        if (!command.GetArg(1).StartsWith("#"))
        {
            command.ReplyToCommand($"Название группы должно начинаться с #.");
            return;
        }

        if (!command.GetArg(2).StartsWith($"@") && !command.GetArg(2).StartsWith($"#"))
        {
            command.ReplyToCommand($"Неверный флаг или группа.");
            return;
        }

        var groupName = command.GetArg(1);
        var flags = command.GetArg(2);
        int.TryParse(command.GetArg(3), out var immunity);
        var globalGroup = command.GetArg(4).ToLower().Equals("-g");

        AddGroup(caller, groupName, flags, immunity, globalGroup, command);
    }

    /// <summary>
    /// Adds a new admin group with specified flags and immunity level.
    /// </summary>
    /// <param name="caller">The player issuing the command.</param>
    /// <param name="name">Group name (prefix with #).</param>
    /// <param name="flags">Comma-separated flags/groups string.</param>
    /// <param name="immunity">Immunity level.</param>
    /// <param name="globalGroup">Whether group is global.</param>
    /// <param name="command">Optional command info.</param>
    private static void AddGroup(CCSPlayerController? caller, string name, string flags, int immunity, bool globalGroup, CommandInfo? command = null)
    {
        if (DatabaseProvider == null) return;

        var flagsList = flags.Split(',').Select(flag => flag.Trim()).ToList();
        if (!TryQueuePenaltyWork(caller, command, "group-add", _ => Instance.PermissionManager.AddGroup(name, flagsList, immunity, globalGroup),
                globalGroup ? OperationScope.Global : OperationScope.Server)) return;

        Helper.LogCommand(caller, $"css_addgroup {name} {flags} {immunity}");

        var msg = $"Created group '{name}' with flags '{flags}'";
        if (command != null)
            command.ReplyToCommand(msg);
        else if (caller != null && caller.IsValid)
            caller.PrintToChat(msg);
        else
            Server.PrintToConsole(msg);
    }

    /// <summary>
    /// Handles removing a group by name.
    /// </summary>
    /// <param name="caller">The player issuing the command.</param>
    /// <param name="command">Command input parameters.</param>
    [CommandHelper(minArgs: 1, usage: "<group_name>", whoCanExecute: CommandUsage.CLIENT_AND_SERVER)]
    [RequiresPermissions("@css/root")]
    public void OnDelGroupCommand(CCSPlayerController? caller, CommandInfo command)
    {
        if (DatabaseProvider == null) return;

        if (!command.GetArg(1).StartsWith($"#"))
        {
            command.ReplyToCommand($"Название группы должно начинаться с #.");
            return;
        }

        var groupName = command.GetArg(1);

        RemoveGroup(caller, groupName, command);
    }

    /// <summary>
    /// Removes a group.
    /// </summary>
    /// <param name="caller">The player issuing the command.</param>
    /// <param name="name">The group name to remove.</param>
    /// <param name="command">Optional command info for confirmation.</param>
    private void RemoveGroup(CCSPlayerController? caller, string name, CommandInfo? command = null)
    {
        if (DatabaseProvider == null) return;
        // Reload after the delete has actually completed (was: a 2 s timer racing the background delete)
        if (!TryQueuePenaltyWork(caller, command, "group-delete", async ct =>
            {
                await PermissionManager.DeleteGroup(name);
                _ = ReloadAdminsAsync();
            }, OperationScope.Global)) return; // groups are not owned by one server row

        Helper.LogCommand(caller, $"css_delgroup {name}");

        var msg = $"Removed group '{name}'";
        if (command != null)
            command.ReplyToCommand(msg);
        else if (caller != null && caller.IsValid)
            caller.PrintToChat(msg);
        else
            Server.PrintToConsole(msg);
    }

    /// <summary>
    /// Reloads admin and group data from database and json files.
    /// </summary>
    /// <param name="caller">The player issuing the reload command.</param>
    /// <param name="command">Command input parameters.</param>
    [CommandHelper(whoCanExecute: CommandUsage.CLIENT_AND_SERVER)]
    [RequiresPermissions("@css/root")]
    public void OnRelAdminCommand(CCSPlayerController? caller, CommandInfo command)
    {
        // Admins/groups are not tied to this server row being resolved: connected + migrated is enough
        if (!EnsureDatabaseReady(command, OperationScope.Global)) return;
        // Reloads are coalesced: a reload already running is followed by exactly one more
        command.ReplyToCommand("Обновляем список администраторов и групп из базы…");
        _ = ReportAdminReloadAsync(CallerRef.Capture(caller));
    }

    /// <summary>Starts a (coalesced) reload and tells the issuer how it really ended.</summary>
    private async Task ReportAdminReloadAsync(CallerRef issuer)
    {
        var context = Runtime.Context;
        try
        {
            var result = await ReloadAdminsAsync().ConfigureAwait(false);
            if (result == AdminReloadResult.Canceled) return; // plugin is unloading: nobody to tell
            await context.PostAsync(() => issuer.Notify(result == AdminReloadResult.Success
                ? "[CS2-SimpleAdmin] Admins and groups reloaded."
                : "[CS2-SimpleAdmin] Admin reload FAILED - the previous permissions stay in force (see server log).")).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
        }
    }
    
    /// <summary>
    /// Reloads bans cache.
    /// </summary>
    /// <param name="caller">The player issuing the reload command.</param>
    /// <param name="command">Command input parameters.</param>
    [CommandHelper(whoCanExecute: CommandUsage.CLIENT_AND_SERVER)]
    [RequiresPermissions("@css/root")]
    public void OnRelBans(CCSPlayerController? caller, CommandInfo command)
    {
        if (!EnsureDatabaseReady(command)) return;
        var cache = Instance.CacheManager;
        if (cache == null) return;

        // Built on a DB worker next to the current cache (which keeps serving checks), never on this thread
        var config = Config;
        var callerSlot = caller?.Slot;
        var callerSteamId = caller?.SteamID;
        if (!Runtime.TryQueueDb("reload-bans", async ct =>
            {
                string message;
                try
                {
                    await cache.ForceReInitializeCacheAsync(config, ct);
                    message = $"Список банов обновлён. Активных: {cache.Snapshot.ActiveCount}.";
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    message = "Bans reload failed, the previous cache stays active: " + ex.Message;
                }

                await Runtime.OnGameThread(() =>
                {
                    var target = callerSlot.HasValue ? Utilities.GetPlayerFromSlot(callerSlot.Value) : null;
                    if (target is { IsValid: true } && target.SteamID == callerSteamId) target.PrintToConsole(message);
                    else if (callerSlot == null) Server.PrintToConsole(message);
                });
            }))
        {
            command.ReplyToCommand("[CS2-SimpleAdmin] Сервер занят. Попробуйте чуть позже.");
            return;
        }

        command.ReplyToCommand("Обновляем список банов…");
    }

    /// <summary>
    /// Reloads admin data from the database (coalesced, see <see cref="ReloadAdminsAsync"/>).
    /// </summary>
    /// <param name="caller">The player issuing the reload command.</param>
    public void ReloadAdmins(CCSPlayerController? caller)
    {
        if (DatabaseProvider == null) return;
        _ = ReloadAdminsAsync();
    }

    /// <summary>
    /// Toggles player visibility on the server, hiding or revealing them.
    /// </summary>
    /// <param name="caller">The player issuing the hide command.</param>
    /// <param name="command">Command input parameters.</param>
    [CommandHelper(whoCanExecute: CommandUsage.CLIENT_ONLY)]
    [RequiresPermissions("@css/kick")]
    public void OnHideCommand(CCSPlayerController? caller, CommandInfo command)
    {
        if (caller == null) return;

        Helper.LogCommand(caller, command);

        if (!SilentPlayers.Add(caller.Slot))
        {
            SilentPlayers.Remove(caller.Slot);
            PublishSilentSnapshot();
            caller.PrintToChat($"Вы снова видны игрокам.");
            if (caller.TeamNum <= 1)
                caller.ChangeTeam(CsTeam.Spectator);
            SimpleAdminApi?.OnAdminToggleSilentEvent(caller.Slot, false);
        }
        else
        {
            PublishSilentSnapshot();
            HoldTeamSelectMenu();

            if (caller.PlayerPawn?.Value?.LifeState == (int)LifeState_t.LIFE_ALIVE)
                caller.PlayerPawn.Value?.CommitSuicide(true, false);

            caller.PrintToChat($"Вы скрыты от игроков.");
            ScheduleSilentTeamChanges(caller);
            SimpleAdminApi?.OnAdminToggleSilentEvent(caller.Slot, true);
        }
    }

    private readonly Dictionary<int, object> _pendingHideMoves = [];
    private CounterStrikeSharp.API.Modules.Timers.Timer? _teamMenuTimer;

    private void ScheduleSilentTeamChanges(CCSPlayerController player)
    {
        var slot = player.Slot;
        var activation = new object();
        _pendingHideMoves[slot] = activation;

        if (player.TeamNum > 1)
            AddTimer(0.15f, () =>
            {
                if (_pendingHideMoves.GetValueOrDefault(slot) == activation && SilentPlayers.Contains(slot) && player.IsValid)
                    player.ChangeTeam(CsTeam.Spectator);
            }, TimerFlags.STOP_ON_MAPCHANGE);

        AddTimer(0.26f, () =>
        {
            if (_pendingHideMoves.GetValueOrDefault(slot) != activation) return;
            _pendingHideMoves.Remove(slot);
            if (SilentPlayers.Contains(slot) && player.IsValid) player.ChangeTeam(CsTeam.None);
        }, TimerFlags.STOP_ON_MAPCHANGE);
    }

    private void HoldTeamSelectMenu()
    {
        if (_teamMenuTimer != null)
            _teamMenuTimer.Kill();
        else
        {
            var menu = ConVar.Find("sv_disable_teamselect_menu");
            if (menu == null || menu.GetPrimitiveValue<bool>()) return;
            menu.SetValue(true);
        }

        // Overlapping hides share the global cvar until the last transition finishes.
        _teamMenuTimer = AddTimer(0.50f, RestoreTeamSelectMenu);
    }

    private void RestoreTeamSelectMenu()
    {
        _teamMenuTimer = null;
        ConVar.Find("sv_disable_teamselect_menu")?.SetValue(false);
    }

    private void ResetHideTransitions()
    {
        _pendingHideMoves.Clear();
        if (_teamMenuTimer == null) return;
        _teamMenuTimer.Kill();
        RestoreTeamSelectMenu();
    }

    /// <summary>
    /// Toggles penalty notification visibility to admins.
    /// </summary>
    /// <param name="caller">The player toggling notification visibility.</param>
    /// <param name="command">Command input parameters.</param>
    [CommandHelper(whoCanExecute: CommandUsage.CLIENT_ONLY)]
    [RequiresPermissions("@css/kick")]
    public void OnHideCommsCommand(CCSPlayerController? caller, CommandInfo command)
    {
        if (caller == null)
            return;

        if (!AdminDisabledJoinComms.Add(caller.SteamID))
        {
            AdminDisabledJoinComms.Remove(caller.SteamID);
            command.ReplyToCommand("Уведомления о наказаниях включены.");
        }
        else
        {
            AdminDisabledJoinComms.Add(caller.SteamID);
            command.ReplyToCommand($"Уведомления о наказаниях отключены.");
        }
    }

    /// <summary>
    /// Displays detailed information about target players, including admin groups, permissions, and penalties.
    /// </summary>
    /// <param name="caller">The player issuing the command.</param>
    /// <param name="command">Command input parameters including targets.</param>
    [CommandHelper(minArgs: 1, usage: "<#userid or name>", whoCanExecute: CommandUsage.CLIENT_AND_SERVER)]
    [RequiresPermissions("@css/generic")]
    public void OnWhoCommand(CCSPlayerController? caller, CommandInfo command)
    {
        if (DatabaseProvider == null) return;

        var targets = GetTarget(command);
        if (targets == null) return;

        Helper.LogCommand(caller, command);

        var playersToTarget = targets.Players.Where(player => player is { IsValid: true, IsHLTV: false }).ToList();

        playersToTarget.ForEach(player =>
        {
            if (!player.UserId.HasValue) return;
            if (!caller!.CanTarget(player)) return;

            var playerInfo = GetPlayerInfo(player);

            // One bounded game-thread item per target (no Task.Run hop: this was already the game thread)
            Runtime.Dispatcher.TryPost(() =>
            {
                {
                    if (!player.IsValid || caller is { IsValid: false }) return;
                    Action<string> printMethod = caller == null ? Server.PrintToConsole : caller.PrintToConsole;
                    
                    var adminData = AdminManager.GetPlayerAdminData(new SteamID(player.SteamID));
                    
                    printMethod($"--------- INFO ABOUT \"{playerInfo.Name}\" ---------");
                    printMethod($"• Clan: \"{player.Clan}\" Name: \"{playerInfo.Name}\"");
                    printMethod($"• UserID: \"{playerInfo.UserId}\"");
                    printMethod($"• SteamID64: \"{playerInfo.SteamId.SteamId64}\"");
                    if (adminData != null)
                    {
                        var flags = string.Join(",", adminData._flags);
                        var groups = string.Join(",", adminData.Groups);

                        printMethod($"• Groups/Flags: \"{groups}{flags}\"");
                    }
                    printMethod($"• SteamID2: \"{playerInfo.SteamId.SteamId2}\"");
                    printMethod($"• Community link: \"{playerInfo.SteamId.ToCommunityUrl()}\"");
                    if (playerInfo.IpAddress != null && AdminManager.PlayerHasPermissions(new SteamID(caller!.SteamID), "@css/showip"))
                        printMethod($"• IP Address: \"{playerInfo.IpAddress}\"");
                    printMethod($"• Ping: \"{player.Ping}\"");
                    printMethod($"• Total Bans: \"{playerInfo.TotalBans}\"");
                    printMethod($"• Total Gags: \"{playerInfo.TotalGags}\"");
                    printMethod($"• Total Mutes: \"{playerInfo.TotalMutes}\"");
                    printMethod($"• Total Silences: \"{playerInfo.TotalSilences}\"");
                    printMethod($"• Total Warns: \"{playerInfo.TotalWarns}\"");

                    var shownAccounts = playerInfo.AccountsAssociated.Take(Managers.PlayerManager.MaxAssociatedAccountsShown).ToList();
                    foreach (var chunk in shownAccounts.ChunkBy(3))
                        printMethod($"• Associated Accounts: \"{string.Join(", ", chunk.Select(a => $"{a.PlayerName} ({a.SteamId})"))}\"");
                    if (playerInfo.AccountsAssociated.Count > shownAccounts.Count)
                        printMethod($"• Associated Accounts: +{playerInfo.AccountsAssociated.Count - shownAccounts.Count} more");

                    printMethod($"--------- END INFO ABOUT \"{player.PlayerName}\" ---------");
                }
            });
        });
    }

    /// <summary>
    /// Displays a menu with disconnected players, allowing the caller to apply penalties like ban, mute, gag, or silence.
    /// </summary>
    /// <param name="caller">The player issuing the command.</param>
    /// <param name="command">The command containing parameters.</param>
    [CommandHelper(whoCanExecute: CommandUsage.CLIENT_ONLY)]
    [RequiresPermissions("@css/kick")]
    public void OnDisconnectedCommand(CCSPlayerController? caller, CommandInfo command)
    {
        if (_localizer == null || caller == null) return;

        var disconnectedMenu = Helper.CreateMenu(_localizer["sa_menu_disconnected_title"]);

        DisconnectedPlayers.ForEach(player =>
        {
            disconnectedMenu?.AddMenuOption(player.Name, (_, _) =>
            {
                var disconnectedMenuAction = Helper.CreateMenu(_localizer["sa_menu_disconnected_action_title"]);
                disconnectedMenuAction?.AddMenuOption(_localizer["sa_ban"], (_, _) =>
                {
                    DurationMenu.OpenMenu(caller, _localizer["sa_ban"], player, (_, _, duration) =>
                        ReasonMenu.OpenMenu(caller, PenaltyType.Ban, _localizer["sa_reason"], player, (_, _, reason) =>
                        {
                            caller.ExecuteClientCommandFromServer($"css_addban {player.SteamId.SteamId64} {duration} \"{reason}\"");
                            
                            // Determine message keys and arguments based on ban time
                            var (_, activityMessageKey, _, adminActivityArgs) = duration == 0
                                ? ("sa_player_ban_message_perm", "sa_admin_ban_message_perm",
                                    [reason, "CALLER"],
                                    ["CALLER", player.Name, reason])
                                : ("sa_player_ban_message_time", "sa_admin_ban_message_time",
                                    new object[] { reason, duration, "CALLER" },
                                    new object[] { "CALLER", player.Name, reason, duration });

                            // Display admin activity message if necessary
                            if (!SilentPlayers.Contains(caller.Slot))
                            {
                                Helper.ShowAdminActivity(activityMessageKey, caller.PlayerName, false ,adminActivityArgs);
                            }
                            
                            MenuApi?.CloseMenu(caller);
                        }));
                });
                disconnectedMenuAction?.AddMenuOption(_localizer["sa_mute"], (_, _) =>
                {
                    DurationMenu.OpenMenu(caller, _localizer["sa_mute"], player, (_, _, duration) =>
                        ReasonMenu.OpenMenu(caller, PenaltyType.Mute, _localizer["sa_reason"], player, (_, _, reason) =>
                        {
                            caller.ExecuteClientCommandFromServer($"css_addmute {player.SteamId.SteamId64} {duration} \"{reason}\"");
                            
                            // Determine message keys and arguments based on mute time (permanent or timed)
                            var (_, activityMessageKey, _, adminActivityArgs) = duration == 0
                                ? ("sa_player_mute_message_perm", "sa_admin_mute_message_perm",
                                    [reason, "CALLER"],
                                    ["CALLER", player.Name, reason])
                                : ("sa_player_mute_message_time", "sa_admin_mute_message_time",
                                    new object[] { reason, duration, "CALLER" },
                                    new object[] { "CALLER", player.Name, reason, duration });

                            // Display admin activity message to other players
                            if (!SilentPlayers.Contains(caller.Slot))
                            {
                                Helper.ShowAdminActivity(activityMessageKey, caller.PlayerName, false, adminActivityArgs);
                            }
                            
                            MenuApi?.CloseMenu(caller);
                        }));
                });
                disconnectedMenuAction?.AddMenuOption(_localizer["sa_gag"], (_, _) =>
                {
                    DurationMenu.OpenMenu(caller, _localizer["sa_gag"], player, (_, _, duration) =>
                        ReasonMenu.OpenMenu(caller, PenaltyType.Mute, _localizer["sa_reason"], player, (_, _, reason) =>
                        {
                            caller.ExecuteClientCommandFromServer($"css_addgag {player.SteamId.SteamId64} {duration} \"{reason}\"");
                            
                            // Determine message keys and arguments based on gag time (permanent or timed)
                            var (_, activityMessageKey, _, adminActivityArgs) = duration == 0
                                ? ("sa_player_gag_message_perm", "sa_admin_gag_message_perm",
                                    [reason, "CALLER"],
                                    ["CALLER", player.Name, reason])
                                : ("sa_player_gag_message_time", "sa_admin_gag_message_time",
                                    new object[] { reason, duration, "CALLER" },
                                    new object[] { "CALLER", player.Name, reason, duration});

                            // Display admin activity message to other players
                            if (!SilentPlayers.Contains(caller.Slot))
                            {
                                Helper.ShowAdminActivity(activityMessageKey, caller.PlayerName, false, adminActivityArgs);
                            }
                            
                            MenuApi?.CloseMenu(caller);
                        }));
                });
                disconnectedMenuAction?.AddMenuOption(_localizer["sa_silence"], (_, _) =>
                {
                    DurationMenu.OpenMenu(caller, _localizer["sa_silence"], player, (_, _, duration) =>
                        ReasonMenu.OpenMenu(caller, PenaltyType.Mute, _localizer["sa_reason"], player, (_, _, reason) =>
                        {
                            caller.ExecuteClientCommandFromServer($"css_addsilence {player.SteamId.SteamId64} {duration} \"{reason}\"");
                            
                            // Determine message keys and arguments based on silence time (permanent or timed)
                            var (_, activityMessageKey, _, adminActivityArgs) = duration == 0
                                ? ("sa_player_silence_message_perm", "sa_admin_silence_message_perm",
                                    [reason, "CALLER"],
                                    ["CALLER", player.Name, reason])
                                : ("sa_player_silence_message_time", "sa_admin_silence_message_time",
                                    new object[] { reason, duration, "CALLER" },
                                    new object[] { "CALLER", player.Name, reason, duration });

                            // Display admin activity message to other players
                            if (!SilentPlayers.Contains(caller.Slot))
                            {
                                Helper.ShowAdminActivity(activityMessageKey, caller.PlayerName, false, adminActivityArgs);
                            }
                            
                            MenuApi?.CloseMenu(caller);
                        }));
                });

                disconnectedMenuAction?.Open(caller);
            });
        });

        disconnectedMenu?.Open(caller);
    }

    /// <summary>
    /// Displays the warning menu for a player specified by a command argument,
    /// showing active and past warns with options to remove them.
    /// </summary>
    /// <param name="caller">The player issuing the command.</param>
    /// <param name="command">The command containing target player identifier.</param>
    [CommandHelper(minArgs: 1, usage: "<#userid or name>", whoCanExecute: CommandUsage.CLIENT_ONLY)]
    [RequiresPermissions("@css/kick")]
    public void OnWarnsCommand(CCSPlayerController? caller, CommandInfo command)
    {
        if (DatabaseProvider == null || _localizer == null || caller == null) return;

        var targets = GetTarget(command);
        if (targets == null) return;

        Helper.LogCommand(caller, command);

        var playersToTarget = targets.Players.Where(player => player is { IsValid: true, IsBot: false }).ToList();
        if (playersToTarget.Count > 1)
            return;

        playersToTarget.ForEach(player =>
        {
            if (!player.UserId.HasValue) return;
            if (!caller.CanTarget(player)) return;

            var userId = player.UserId.Value;
            var steamId = player.SteamID;

            var targetInfo = GetPlayerInfo(player);
            var menuTitle = _localizer["sa_admin_warns_menu_title", player.PlayerName];
            var callerSteamId = caller.SteamID;

            if (!EnsureDatabaseReady(command)) return;
            if (!QueueWarnsMenu(caller, callerSteamId, player, targetInfo, menuTitle, 1))
                command.ReplyToCommand("[CS2-SimpleAdmin] Сервер занят. Попробуйте чуть позже.");
        });
    }

    /// <summary>
    /// Reads one fixed-size page of the target's warns on a DB worker and builds/opens the menu on the game thread.
    /// The game thread creates at most <see cref="WarnManager.MenuPageSize"/> + 2 options per page no matter how long
    /// the history is; older warns are reachable with the Next/Previous options (each one a new bounded page read).
    /// </summary>
    private bool QueueWarnsMenu(CCSPlayerController caller, ulong callerSteamId, CCSPlayerController player,
        CS2_SimpleAdminApi.PlayerInfo targetInfo, string menuTitle, int page)
    {
        var steamId = targetInfo.SteamId.SteamId64;
        return Runtime.TryQueueDb("warns-menu", async ct =>
        {
            (int Total, List<Models.WarnMenuRow> Rows) result;
            try
            {
                result = await WarnManager.GetPlayerWarnsPageAsync(steamId, page, WarnManager.MenuPageSize, ct);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                RateLimitedLog.Error("warns.menu", ex, "Unable to load warns for the menu");
                return;
            }

            await Runtime.OnGameThread(() =>
            {
                if (!caller.IsValid || caller.SteamID != callerSteamId) return;
                var pages = Math.Max(1, (result.Total + WarnManager.MenuPageSize - 1) / WarnManager.MenuPageSize);
                var title = pages > 1 ? $"{menuTitle} ({page}/{pages})" : menuTitle;
                IMenu? warnsMenu = Helper.CreateMenu(title);
                foreach (var w in result.Rows)
                {
                    var active = w.Status == "ACTIVE";
                    var reason = w.Reason ?? string.Empty;
                    if (reason.Length >= Database.SharedQueries.WarnMenuReasonChars) reason += "…";
                    var warnId = w.Id;
                    warnsMenu?.AddMenuOption($"[{(active ? $"{ChatColors.LightRed}X" : $"{ChatColors.Lime}✔️")}{ChatColors.Default}] {reason}",
                        (controller, option) =>
                        {
                            if (!TryQueuePenaltyWork(controller, null, "unwarn", _ => WarnManager.UnwarnPlayer(targetInfo, warnId))) return;
                            if (player.IsValid)
                                player.PrintToChat(_localizer!["sa_admin_warns_unwarn", player.PlayerName, reason]);
                        });
                }

                if (page > 1)
                    warnsMenu?.AddMenuOption("« Previous page",
                        (controller, option) => QueueWarnsMenu(caller, callerSteamId, player, targetInfo, menuTitle, page - 1));
                if (page < pages)
                    warnsMenu?.AddMenuOption("Next page »",
                        (controller, option) => QueueWarnsMenu(caller, callerSteamId, player, targetInfo, menuTitle, page + 1));

                warnsMenu?.Open(caller);
            });
        });
    }

    /// <summary>
    /// Prints a player's full penalty history (bans, gags, mutes, silences, warns) to the caller's console.
    /// Accepts a SteamID64 so it also works for players who are not online.
    /// </summary>
    /// <param name="caller">The player issuing the command or null for console.</param>
    /// <param name="command">The command containing the target, an optional penalty type filter and page.</param>
    [RequiresPermissions("@css/kick")]
    [CommandHelper(minArgs: 1, usage: "<#userid or name or steamid64> [bans|gags|mutes|silences|warns] [page]", whoCanExecute: CommandUsage.CLIENT_AND_SERVER)]
    public void OnHistoryCommand(CCSPlayerController? caller, CommandInfo command)
    {
        if (DatabaseProvider == null || _localizer == null) return;

        // [type] and [page] are optional and may come in either position: "bans 2", "2", "bans"
        string? filter = null;
        var page = 1;
        for (var i = 2; i < command.ArgCount; i++)
        {
            var arg = command.GetArg(i);
            if (int.TryParse(arg, out var p) && p > 0) page = p;
            else filter = arg.ToLowerInvariant();
        }

        if (filter is not (null or "bans" or "gags" or "mutes" or "silences" or "warns"))
        {
            command.ReplyToCommand("Использование: css_history <#userid, ник или SteamID64> [bans|gags|mutes|silences|warns] [page]");
            return;
        }

        ulong steamId;
        string? name = null;

        if (Helper.ValidateSteamId(command.GetArg(1), out var parsedSteamId) && parsedSteamId != null)
        {
            if (caller != null && !caller.CanTarget(parsedSteamId)) return;

            steamId = parsedSteamId.SteamId64;
            if (PlayersInfo.TryGetValue(steamId, out var info)) name = info.Name;
        }
        else
        {
            var targets = GetTarget(command);
            if (targets == null) return;

            var players = targets.Players.Where(p => p is { IsValid: true, IsBot: false, IsHLTV: false }).ToList();
            if (players.Count != 1)
            {
                command.ReplyToCommand("Можно выбрать только одного игрока.");
                return;
            }

            var player = players[0];
            if (caller != null && !caller.CanTarget(player)) return;

            steamId = player.SteamID;
            name = player.PlayerName;
        }

        if (!EnsureDatabaseReady(command)) return;
        Helper.LogCommand(caller, command);
        QueueHistoryPrint(caller, steamId, name, filter, page, command);
    }

    /// <summary>Console page size of css_history. Older entries are reachable with the page argument.</summary>
    internal const int HistoryConsolePageSize = 50;
    /// <summary>Lines printed per game-thread item; the dispatcher budget spreads the rest over following updates.</summary>
    internal const int HistoryLinesPerUpdate = 20;

    /// <summary>
    /// Loads one page in SQL (filtered, stable order) on a DB worker, formats it there, and prints it on the game
    /// thread in chunks of <see cref="HistoryLinesPerUpdate"/> lines, each chunk re-checking the caller.
    /// </summary>
    internal void QueueHistoryPrint(CCSPlayerController? caller, ulong steamId, string? name, string? filter, int page,
        CommandInfo? command)
    {
        var callerSlot = caller?.Slot;
        var callerSteamId = caller?.SteamID;
        var localizer = _localizer!;

        var accepted = Runtime.TryQueueDb("history", async ct =>
        {
            var result = await PlayerManager.GetPenaltyHistoryPage(steamId, filter, page, HistoryConsolePageSize, ct);
            // Offline players are only known by SteamID; borrow the name stored on their latest record
            var displayName = name ?? (result.Rows.Count > 0 ? result.Rows[0].Player_Name : null) ?? steamId.ToString();
            var lines = FormatHistory(localizer, displayName, steamId, result, filter);

            for (var i = 0; i < lines.Count; i += HistoryLinesPerUpdate)
            {
                var chunk = lines.GetRange(i, Math.Min(HistoryLinesPerUpdate, lines.Count - i));
                await Runtime.OnGameThread(() =>
                {
                    if (callerSlot == null)
                    {
                        foreach (var line in chunk) Server.PrintToConsole(line);
                        return;
                    }

                    // The caller may have left or the slot been reused while the query ran
                    var target = Utilities.GetPlayerFromSlot(callerSlot.Value);
                    if (target is not { IsValid: true } || target.SteamID != callerSteamId) return;
                    foreach (var line in chunk) target.PrintToConsole(line);
                });
            }
        });

        if (!accepted)
            command?.ReplyToCommand("[CS2-SimpleAdmin] Сервер занят. Попробуйте чуть позже.");
    }

    /// <summary>Formats one history page as console lines (worker thread; pure).</summary>
    internal static List<string> FormatHistory(Microsoft.Extensions.Localization.IStringLocalizer localizer, string name,
        ulong steamId, PlayerManager.HistoryPage result, string? filter)
    {
        var lines = new List<string>(result.Rows.Count + 2);
        if (result.Total == 0)
        {
            lines.Add(localizer["sa_history_none", name]);
            return lines;
        }

        lines.Add(localizer["sa_history_header", name, steamId, result.Total]);
        foreach (var r in result.Rows)
            lines.Add(FormatHistoryRow(r));

        if (result.Pages > 1)
        {
            var next = result.Page < result.Pages
                ? $" - next: css_history {steamId}{(filter != null ? " " + filter : "")} {result.Page + 1}"
                : "";
            lines.Add($"----- page {result.Page}/{result.Pages}{next} -----");
        }

        return lines;
    }

    internal static string FormatHistoryRow(PenaltyHistoryRow r)
    {
        var duration = r.Duration == 0 ? "perm" : $"{r.Duration}m";
        var line = $"[{Date(r.Created)}] {r.Type,-7} {r.Status,-8} {duration,-6} by {r.Admin_Name}: {r.Reason}";
        if (r.Lift_Date != null)
            line += $" | lifted {Date(r.Lift_Date)} by {r.Lift_Admin ?? "?"}: {r.Lift_Reason}";
        return line;

        static string Date(object? value) => PlayerManager.ToDateTime(value)?.ToString("yyyy-MM-dd HH:mm") ?? "?";
    }

    /// <summary>
    /// Lists players currently connected to the server with options to output JSON or filter duplicate IPs.
    /// </summary>
    /// <param name="caller">The player issuing the command or null for console.</param>
    /// <param name="command">The command containing output options.</param>
    [CommandHelper(whoCanExecute: CommandUsage.CLIENT_AND_SERVER)]
    [RequiresPermissions("@css/generic")]
    [UnconditionalSuppressMessage("Trimming", "IL2026:Members annotated with 'RequiresUnreferencedCodeAttribute' require dynamic access otherwise can break functionality when trimming application code", Justification = "<Pending>")]
    public void OnPlayersCommand(CCSPlayerController? caller, CommandInfo command)
    {
        var isJson = command.GetArg(1).ToLower().Equals("-json");
        var isDuplicate = command.GetArg(1).ToLower().Equals("-duplicate") || command.GetArg(2).ToLower().Equals("-duplicate");

        var playersToTarget = isDuplicate
            ? Helper.GetValidPlayers().GroupBy(player => player.IpAddress?.Split(":")[0] ?? "Unknown")
                .Where(group => group.Count() > 1)
                .SelectMany(group => group)
                .ToList()
            : Helper.GetValidPlayers();

        if (!isJson)
        {
            if (caller != null)
            {
                caller.PrintToConsole("--------- PLAYER LIST ---------");
                foreach (var player in playersToTarget)
                {
                    caller.PrintToConsole(
                        $"• [#{player.UserId}] \"{player.PlayerName}\" (IP Address: \"{(AdminManager.PlayerHasPermissions(new SteamID(caller.SteamID), "@css/showip") ? player.IpAddress?.Split(":")[0] : "Unknown")}\" SteamID64: \"{player.SteamID}\")");
                };
                caller.PrintToConsole("--------- END PLAYER LIST ---------");
            }
            else
            {
                Server.PrintToConsole("--------- PLAYER LIST ---------");
                foreach (var player in playersToTarget)
                {
                    Server.PrintToConsole($"• [#{player.UserId}] \"{player.PlayerName}\" (IP Address: \"{player.IpAddress?.Split(":")[0]}\" SteamID64: \"{player.SteamID}\")");
                };
                Server.PrintToConsole("--------- END PLAYER LIST ---------");
            }
        }
        else
        {
            var options = new JsonSerializerOptions
            {
                PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
                WriteIndented = false
            };

            var playerDtos = playersToTarget
                .Where(player => player.UserId.HasValue)
                .Select(player =>
                {
                    var matchStats = player.ActionTrackingServices?.MatchStats;

                    return new PlayerDto(
                        player.UserId.GetValueOrDefault(0),
                        player.PlayerName,
                        player.SteamID.ToString(),
                        AdminManager.PlayerHasPermissions(new SteamID(caller!.SteamID), "@css/showip")
                            ? player.IpAddress?.Split(":")[0] ?? "Unknown"
                            : "Unknown",
                        player.Ping,
                        AdminManager.PlayerHasPermissions(new SteamID(player.SteamID), "@css/ban")
                        || AdminManager.PlayerHasPermissions(new SteamID(player.SteamID), "@css/generic"),
                        new PlayerStats(
                            player.Score,
                            matchStats?.Kills ?? 0,
                            matchStats?.Deaths ?? 0,
                            player.MVPs
                        )
                    );
                })
                .ToList();

            var playersJson = JsonSerializer.Serialize(playerDtos, options);

            if (caller != null)
                caller.PrintToConsole(playersJson);
            else
                Server.PrintToConsole(playersJson);
        }
    }

    /// <summary>
    /// Issues a kick to one or multiple players specified in the command arguments.
    /// </summary>
    /// <param name="caller">The player issuing the kick command.</param>
    /// <param name="command">The command with target player(s) and optional reason.</param>
    [RequiresPermissions("@css/kick")]
    [CommandHelper(minArgs: 0, usage: "<#userid or name> [reason]", whoCanExecute: CommandUsage.CLIENT_AND_SERVER)]
    public void OnKickCommand(CCSPlayerController? caller, CommandInfo command)
    {
        if (command.ArgCount < 2 && caller is { IsValid: true } && Hud.AdminHud.Configured) { Hud.Game.GameHud.Players(caller, "kick"); return; }
        var callerName = caller == null ? _localizer?["sa_console"] ?? "Консоль" : caller.PlayerName;

        var targets = GetTarget(command);

        if (targets == null) return;
        var playersToTarget = targets.Players
            .Where(player => player is { IsValid: true, IsHLTV: false }).ToList();

        if (playersToTarget.Count > 1 && Config.OtherSettings.DisableDangerousCommands || playersToTarget.Count == 0)
        {
            return;
        }

        var reason = command.ArgCount >= 2 
            ? string.Join(" ", Enumerable.Range(2, command.ArgCount - 2).Select(command.GetArg)).Trim() 
            : _localizer?["sa_unknown"] ?? "Неизвестно";

        reason = string.IsNullOrWhiteSpace(reason) ? _localizer?["sa_unknown"] ?? "Неизвестно" : reason;

        playersToTarget.ForEach(player =>
        {
            if (!player.IsValid)
                return;

            if (caller!.CanTarget(player))
            {
                Kick(caller, player, reason, callerName, command);
            }
        });
        
        Helper.LogCommand(caller, command);
    }

    
    /// <summary>
    /// Kicks a specified player immediately with reason, notifying the server and logging the action.
    /// </summary>
    /// <param name="caller">The player issuing the kick.</param>
    /// <param name="player">The player to be kicked.</param>
    /// <param name="reason">The reason for the kick.</param>
    /// <param name="callerName">Optional name of the kick issuer for notifications.</param>
    /// <param name="command">Optional command for logging.</param>
    public void Kick(CCSPlayerController? caller, CCSPlayerController player, string? reason = "Unknown", string? callerName = null, CommandInfo? command = null)
    {
        if (!player.IsValid) return;
        if (!caller.CanTarget(player)) return;
        if (!player.UserId.HasValue) return;
        
        // Set default caller name if not provided
        callerName ??= caller != null ? caller.PlayerName : _localizer?["sa_console"] ?? "Консоль";
        reason ??= _localizer?["sa_unknown"] ?? "Неизвестно";
        
        var playerInfo = GetPlayerInfo(player);
        var adminInfo = caller != null && caller.UserId.HasValue ? GetPlayerInfo(caller) : null;
        
        // Determine message keys and arguments for the kick notification
        var (messageKey, activityMessageKey, centerArgs, adminActivityArgs) =
            ("sa_player_kick_message", "sa_admin_kick_message",
                new object[] { reason, "CALLER" },
                new object[] { "CALLER", player.PlayerName, reason });

        // Display center message to the kicked player
        Helper.DisplayCenterMessage(player, messageKey, callerName, centerArgs);

        // Display admin activity message to other players
        if (caller == null || !SilentPlayers.Contains(caller.Slot))
        {
            Helper.ShowAdminActivity(activityMessageKey, callerName, false, adminActivityArgs);
        }

        // Schedule the kick for the player
        if (player.UserId.HasValue)
        {
            Helper.KickPlayer(player.UserId.Value, NetworkDisconnectionReason.NETWORK_DISCONNECT_KICKED, Config.OtherSettings.KickTime);
        }

        // Log the command and send Discord notification
        if (command == null)
            Helper.LogCommand(caller, $"css_kick {(string.IsNullOrEmpty(player.PlayerName) ? player.SteamID.ToString() : player.PlayerName)} {reason}");
        
        SimpleAdminApi?.OnPlayerPenaltiedEvent(playerInfo, adminInfo, PenaltyType.Kick, reason, -1, null);
    }

    /// <summary>
    /// Changes the current map to the specified map name or workshop map ID.
    /// </summary>
    /// <param name="caller">The player issuing the map change.</param>
    /// <param name="command">The command containing the map name or ID.</param>
    [RequiresPermissions("@css/changemap")]
    [CommandHelper(minArgs: 1, usage: "<mapname>", whoCanExecute: CommandUsage.CLIENT_AND_SERVER)]
    public void OnMapCommand(CCSPlayerController? caller, CommandInfo command)
    {
        var map = command.GetCommandString.Split(" ")[1];
        ChangeMap(caller, map, command);
    }

    /// <summary>
    /// Changes to a specified map, validating it or handling workshop maps, and notifying the server and admins.
    /// </summary>
    /// <param name="caller">The player issuing the change.</param>
    /// <param name="map">The map name or identifier.</param>
    /// <param name="command">Optional command object for logging and replies.</param>
    public void ChangeMap(CCSPlayerController? caller, string map, CommandInfo? command = null)
    {
        var callerName = caller != null ? caller.PlayerName : _localizer?["sa_console"] ?? "Консоль";
        map = map.ToLower();

        if (map.StartsWith("ws:"))
        {
            var issuedCommand = long.TryParse(map.Replace("ws:", ""), out var mapId)
                ? $"host_workshop_map {mapId}"
                : $"ds_workshop_changelevel {map.Replace("ws:", "")}";

            AddTimer(3.0f, () =>
            {
                Server.ExecuteCommand(issuedCommand);
            }, CounterStrikeSharp.API.Modules.Timers.TimerFlags.STOP_ON_MAPCHANGE);
        }
        else
        {
            if (!Server.IsMapValid(map))
            {
                var msg = $"Map {map} not found.";
                if (command != null)
                    command.ReplyToCommand(msg);
                else if (caller != null && caller.IsValid)
                    caller.PrintToChat(msg);
                else
                    Server.PrintToConsole(msg);
                return;
            }

            AddTimer(3.0f, () =>
            {
                Server.ExecuteCommand($"changelevel {map}");
            }, CounterStrikeSharp.API.Modules.Timers.TimerFlags.STOP_ON_MAPCHANGE);
        }

        var (activityMessageKey, adminActivityArgs) =
            ("sa_admin_changemap_message",
                new object[] { "CALLER", map });

        // Display admin activity message to other players
        if (caller == null || !SilentPlayers.Contains(caller.Slot))
        {
            Helper.ShowAdminActivity(activityMessageKey, callerName, false, adminActivityArgs);
        }

        Helper.LogCommand(caller, command?.GetCommandString ?? $"css_map {map}");
    }

    /// <summary>
    /// Changes the current map to a workshop map specified by name or ID.
    /// </summary>
    /// <param name="caller">The player issuing the command.</param>
    /// <param name="command">The command containing the workshop map identifier.</param>
    [CommandHelper(1, "<name or id>")]
    [RequiresPermissions("@css/changemap")]
    public void OnWorkshopMapCommand(CCSPlayerController? caller, CommandInfo command)
    {
        var map = command.GetArg(1);
        ChangeWorkshopMap(caller, map, command);
    }

    /// <summary>
    /// Changes to a specified workshop map by name or ID and notifies admins.
    /// </summary>
    /// <param name="caller">The player issuing the command.</param>
    /// <param name="map">The workshop map identifier.</param>
    /// <param name="command">Optional command for logging.</param>
    public void ChangeWorkshopMap(CCSPlayerController? caller, string map, CommandInfo? command = null)
    {
        map = map.ToLower();
        var callerName = caller != null ? caller.PlayerName : _localizer?["sa_console"] ?? "Консоль";

        // Determine the workshop command
        var issuedCommand = long.TryParse(map, out var mapId)
            ? $"host_workshop_map {mapId}"
            : $"ds_workshop_changelevel {map}";

        // Define the admin activity message and arguments
        var activityMessageKey = "sa_admin_changemap_message";

        // Display admin activity message to other players
        if (caller == null || !SilentPlayers.Contains(caller.Slot))
        {
            Helper.ShowAdminActivity(activityMessageKey, callerName, false, ["CALLER", map]);
        }

        // Add timer to execute the map change command after a delay
        AddTimer(3.0f, () =>
        {
            Server.ExecuteCommand(issuedCommand);
        }, CounterStrikeSharp.API.Modules.Timers.TimerFlags.STOP_ON_MAPCHANGE);

        // Log the command for the change
        Helper.LogCommand(caller, command?.GetCommandString ?? $"css_wsmap {map}");
    }

    /// <summary>
    /// Allows changing a console variable's value.
    /// </summary>
    /// <param name="caller">The player issuing the command.</param>
    /// <param name="command">The command with cvar name and value.</param>
    [CommandHelper(2, "<cvar> <value>")]
    [RequiresPermissions("@css/cvar")]
    public void OnCvarCommand(CCSPlayerController? caller, CommandInfo command)
    {
        var cvar = ConVar.Find(command.GetArg(1));
        var callerName = caller == null ? _localizer?["sa_console"] ?? "Консоль" : caller.PlayerName;

        if (cvar == null)
        {
            command.ReplyToCommand($"Переменная «{command.GetArg(1)}» не найдена.");
            return;
        }

        if (cvar.Name.Equals("sv_cheats") && !AdminManager.PlayerHasPermissions(new SteamID(caller!.SteamID), "@css/cheats"))
        {
            command.ReplyToCommand($"У вас нет прав на изменение «{command.GetArg(1)}».");
            return;
        }

        Helper.LogCommand(caller, command);
        var value = command.GetArg(2);
        Server.ExecuteCommand($"{cvar.Name} {value}");
        command.ReplyToCommand($"{callerName} изменил значение {cvar.Name} на {value}.");
        Logger.LogInformation($"{callerName} изменил значение {cvar.Name} на {value}.");
    }

    /// <summary>
    /// Executes an RCON command on the server.
    /// </summary>
    /// <param name="caller">The player issuing the command.</param>
    /// <param name="command">The command string to execute via RCON.</param>
    [CommandHelper(1, "<command>")]
    [RequiresPermissions("@css/rcon")]
    public void OnRconCommand(CCSPlayerController? caller, CommandInfo command)
    {
        var callerName = caller == null ? _localizer?["sa_console"] ?? "Консоль" : caller.PlayerName;
        Helper.LogCommand(caller, command);
        Server.ExecuteCommand(command.ArgString);
        command.ReplyToCommand($"{callerName} выполнил команду {command.ArgString}.");
        Logger.LogInformation($"{callerName} executed command ({command.ArgString}).");
    }

    /// <summary>
    /// Restarts the game.
    /// </summary>
    /// <param name="caller">The player or console initiating the restart.</param>
    /// <param name="command">The restart command info.</param>
    [RequiresPermissions("@css/generic")]
    [CommandHelper(minArgs: 0, usage: "", whoCanExecute: CommandUsage.CLIENT_AND_SERVER)]
    public void OnRestartCommand(CCSPlayerController? caller, CommandInfo command)
    {
        RestartGame(caller);
    }

    /// <summary>
    /// Opens plugin manager menu for the caller with options to load or unload plugins.
    /// </summary>
    /// <param name="caller">The player opening the plugin manager.</param>
    /// <param name="commandInfo">The command parameters.</param>
    [RequiresPermissions("@css/root")]
    [CommandHelper(whoCanExecute: CommandUsage.CLIENT_ONLY)]
    public void OnPluginManagerCommand(CCSPlayerController? caller, CommandInfo commandInfo)
    {
        if (caller == null || (MenuApi == null && !Hud.AdminHud.Configured))
            return;
        
        var pluginManager = Helper.GetPluginManager();
        if (pluginManager == null)
        {
            Logger.LogError("Unable to access PluginManager.");
            return;
        }

        var getLoadedPluginsMethod = pluginManager.GetType().GetMethod("GetLoadedPlugins", BindingFlags.Public | BindingFlags.Instance);
        if (getLoadedPluginsMethod?.Invoke(pluginManager, null) is not IEnumerable plugins)
        {
            Logger.LogError("Unable to retrieve plugins.");
            return;
        }

        var pluginsMenu = Helper.CreateMenu(Localizer["sa_menu_pluginsmanager_title"]);
        
        foreach (var plugin in plugins)
        {
            var pluginType = plugin.GetType();

            // Accessing each property with the Type of the plugin
            var pluginId = pluginType.GetProperty("PluginId")?.GetValue(plugin);
            var state = pluginType.GetProperty("State")?.GetValue(plugin)?.ToString();
            var path = pluginType.GetProperty("FilePath")?.GetValue(plugin)?.ToString();
            path = Path.GetFileName(Path.GetDirectoryName(path));

            // Access nested properties within "Plugin" (like ModuleName, ModuleVersion, etc.)
            var nestedPlugin = pluginType.GetProperty("Plugin")?.GetValue(plugin);
            if (nestedPlugin == null) continue;
            
            var status = state?.ToUpper() != "UNLOADED" ? "ON" : "OFF";
            var allowedMenuTypes = new[] { "chat", "console" };

            if (!allowedMenuTypes.Contains(Config.MenuConfigs.MenuType) && MenuApi?.GetMenuType(caller) >= MenuType.CenterMenu)
                status = state?.ToUpper() != "UNLOADED" ? "<font color='lime'>ON</font>" : "<font color='red'>OFF</font>";
            var nestedType = nestedPlugin.GetType();
            var moduleName = nestedType.GetProperty("ModuleName")?.GetValue(nestedPlugin)?.ToString() ?? "Unknown";
            var moduleVersion = nestedType.GetProperty("ModuleVersion")?.GetValue(nestedPlugin)?.ToString();
            // var moduleAuthor = nestedType.GetProperty("ModuleAuthor")?.GetValue(nestedPlugin)?.ToString();
            // var moduleDescription = nestedType.GetProperty("ModuleDescription")?.GetValue(nestedPlugin)?.ToString();

            pluginsMenu?.AddMenuOption($"({status}) [{moduleName} {moduleVersion}]", (_, _) =>
            {
                if (state?.ToUpper() != "UNLOADED")
                {
                    caller.SendLocalizedMessage(Localizer, "sa_menu_pluginsmanager_unloaded", moduleName);
                    Server.ExecuteCommand($"css_plugins unload {pluginId}");
                }
                else
                {
                    caller.SendLocalizedMessage(Localizer, "sa_menu_pluginsmanager_loaded", moduleName);
                    Server.ExecuteCommand($"css_plugins load {path}");
                }

                AddTimer(0.1f, () => OnPluginManagerCommand(caller, commandInfo));
            });
                
            // Console.WriteLine($"[#{pluginId}:{state?.ToUpper()}]: \"{moduleName ?? "Unknown"}\" ({moduleVersion ?? "Unknown"}) by {moduleAuthor}");
        }
        
        pluginsMenu?.Open(caller);
    }

    /// <summary>
    /// Restarts the game process by issuing the restart game command to the server and logging the action.
    /// </summary>
    /// <param name="admin">The admin or console requesting the restart.</param>
    public static void RestartGame(CCSPlayerController? admin)
    {
        Helper.LogCommand(admin, "css_restartgame");

        // TODO: Localize
        var name = admin == null ? _localizer?["sa_console"] ?? "Консоль" : admin.PlayerName;
        Server.PrintToChatAll($"[SA] {name}: Restarting game...");
        Server.ExecuteCommand("mp_restartgame 2");
    }
}
