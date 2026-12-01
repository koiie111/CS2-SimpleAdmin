using CS2_SimpleAdmin.Hud;
using CounterStrikeSharp.API;
using CounterStrikeSharp.API.Core;
using CounterStrikeSharp.API.Core.Attributes.Registration;
using CounterStrikeSharp.API.Core.Translations;
using CounterStrikeSharp.API.Modules.Admin;
using CounterStrikeSharp.API.Modules.Commands;
using CounterStrikeSharp.API.Modules.Menu;
using CS2_SimpleAdminApi;
using Microsoft.Extensions.Logging;

namespace CS2_SimpleAdmin_FunCommands;

public partial class CS2_SimpleAdmin_FunCommands : ICustomRoundHud
{
    private const string ProposePermission = "@fun/customround";
    private readonly Dictionary<string, RoundMode> _roundModes = new(StringComparer.OrdinalIgnoreCase);
    private RoundBallot? _ballot;
    private RoundMode? _activeMode;
    private readonly RoundSettings _roundSettings = new();
    private RoundSettings? _equipmentReset;
    private int _roundsPlayed;
    private long _nextProposal;

    private RoundMode? _scheduledMode;
    private bool CustomRoundBusy =>
        _scheduledMode != null || _ballot != null || _activeMode != null || _equipmentReset != null;
    private bool _intermission;
    private readonly Dictionary<int,(ulong SteamId,long Version)> _openVotes = [];
    private static readonly Dictionary<string,string> ModeDescriptions = new() {
        ["moon"] = "Пониженная гравитация. Прыжки выше и длиннее обычных.",
        ["heavy"] = "Повышенная гравитация. Прыжки ниже, приземление быстрее.",
        ["highjump"] = "Усиленный прыжок без урона от падения.",
        ["ice"] = "Пониженное трение. После разгона сложнее остановиться.",
        ["bunnyhop"] = "Автоматические повторные прыжки и усиленный разгон в воздухе.",
        ["headshots"] = "Урон проходит только при попадании в голову.",
        ["precision"] = "У оружия отключён разброс пуль.",
        ["knives"] = "Обе команды играют только с ножами.",
        ["deagle"] = "Каждый игрок начинает с Desert Eagle.",
        ["scouts"] = "Каждый игрок получает снайперскую винтовку SSG 08.",
        ["awp"] = "Каждый игрок получает AWP.",
        ["shotguns"] = "Обе команды начинают с дробовиком Nova.",
        ["revolvers"] = "Обе команды получают револьвер R8.",
        ["flying_scoutsman"] = "SSG 08 для обеих команд и пониженная гравитация.",
        ["deagle_hs"] = "Desert Eagle для всех. Урон проходит только в голову.",
    };
    public IReadOnlyList<HudPreset> Presets(CCSPlayerController player)
    {
        if (_sharedApi?.CuratorRoundAccess(player)!=true) return [];
        using var culture=new WithTemporaryCulture(player.GetLanguage());
        return _roundModes.Values.Select(mode => new HudPreset(mode.Id,RoundName(mode),
            !string.IsNullOrWhiteSpace(Config.CustomRounds.Presets[mode.Id].Description) ? Config.CustomRounds.Presets[mode.Id].Description :
            ModeDescriptions.GetValueOrDefault(mode.Id) ?? string.Join(", ",mode.Settings.Select(x=>x.Key+" = "+x.Value)),
            mode.WeaponRound)).ToArray();
    }
    public HudRoundElectorate Electorate() => new(
        _sharedApi?.GetValidPlayers().Where(IsVoter).Select(p => p.SteamID).Distinct().Count() ?? 0,
        Math.Max(1, Config.CustomRounds.MinimumPlayers));

    public string Schedule(CCSPlayerController player,string id)
    {
        if(_sharedApi?.CuratorRoundAccess(player)!=true || !_roundModes.TryGetValue(id,out var mode)) return "Действие недоступно";
        if (CustomRoundBusy || _roundsPlayed >= Config.CustomRounds.MaxPerMap || !LiveMatch())
            return "Раунд сейчас недоступен";
        _scheduledMode=mode;
        _sharedApi.LogCommand(player,"customround direct "+id);
        return RoundName(mode)+" · назначен на следующий раунд";
    }
    private bool OpenVote(CCSPlayerController p,RoundBallot ballot)
    {
        if(!IsVoter(p) || !_intermission || _sharedApi==null) return false;
        using var culture=new WithTemporaryCulture(p.GetLanguage());
        var version=_sharedApi.OpenRoundBallot(p,RoundName(ballot.Mode),Localizer["cr_yes"],Localizer["cr_no"],yes=> MenuVote(p,ballot,yes));
        if(version>=0) _openVotes[p.Slot]=(p.SteamID,version);
        return version>=0;
    }
    private void CloseVotes()
    {
        foreach(var (slot,owner) in _openVotes)
            if(Utilities.GetPlayerFromSlot(slot) is {IsValid:true} p && p.SteamID==owner.SteamId)
                _sharedApi?.CloseRoundBallot(p,owner.Version);
        _openVotes.Clear();
    }
    private void ConfigureCustomRounds()
    {
        _scheduledMode=null;
        CloseVotes();
        _roundModes.Clear();
        _ballot = null;
        if (Config.CustomRounds is not { Enabled: true, Presets: not null } options) return;
        foreach (var (id, preset) in options.Presets)
        {
            try
            {
                if (id.Length is 0 or > 32 || !id.All(c => char.IsAsciiLetterOrDigit(c) || c is '_' or '-') ||
                    preset == null || _roundModes.ContainsKey(id)) throw new ArgumentException("Invalid or duplicate preset ID");
                _roundModes.Add(id, new RoundMode(id, preset.Name, preset.Weapon != null, preset.Compile()));
            }
            catch (ArgumentException ex) { Logger.LogWarning("Skipping custom round {Id}: {Reason}", id, ex.Message); }
        }
    }

    private string RoundName(RoundMode mode)
    {
        if (!string.IsNullOrWhiteSpace(mode.Name)) return mode.Name;
        var translated = Localizer["cr_mode_" + mode.Id];
        return translated.ResourceNotFound ? mode.Id : translated.Value;
    }

    private object CustomRoundMenu(CCSPlayerController player, MenuContext context)
    {
        var menu = _sharedApi!.CreateMenuWithBack(context, player);
        using var culture = new WithTemporaryCulture(player.GetLanguage());
        foreach (var mode in _roundModes.Values)
            _sharedApi.AddMenuOption(menu, RoundName(mode), admin => admin.ExecuteClientCommandFromServer("css_customround " + mode.Id));
        return menu;
    }

    [ConsoleCommand("css_customround", "Propose a custom round: css_customround <preset>")]
    [RequiresPermissions(ProposePermission)]
    public void OnCustomRound(CCSPlayerController? caller, CommandInfo command)
    {
        using var culture = new WithTemporaryCulture(caller.GetLanguage());
        if (_sharedApi == null || _roundModes.Count == 0) { command.ReplyToCommand(Localizer["cr_disabled"]); return; }
        if (caller!=null && _sharedApi.UsesPanoramaHud && !_sharedApi.CuratorRoundAccess(caller)) return;
        if (!_roundModes.TryGetValue(command.GetArg(1), out var mode))
        {
            command.ReplyToCommand(Localizer["cr_list", string.Join(", ", _roundModes.Keys)]);
            return;
        }

        var options = Config.CustomRounds;
        if (_roundsPlayed >= options.MaxPerMap) { command.ReplyToCommand(Localizer["cr_limit"]); return; }
        if (CustomRoundBusy || Environment.TickCount64 < _nextProposal)
        {
            command.ReplyToCommand(Localizer["cr_busy"]);
            return;
        }
        if (!LiveMatch()) { command.ReplyToCommand(Localizer["cr_live"]); return; }

        var players = _sharedApi.GetValidPlayers();
        var eligible = players.Where(IsVoter).Select(p => p.SteamID).ToHashSet();
        if (eligible.Count < Math.Max(1, options.MinimumPlayers))
        {
            command.ReplyToCommand(Localizer["cr_minimum", Math.Max(1, options.MinimumPlayers)]);
            return;
        }
        _ballot = new RoundBallot(mode, eligible);
        _nextProposal = Environment.TickCount64 + Math.Max(0, options.ProposalCooldownSeconds) * 1000L;
        _sharedApi.LogCommand(caller, "css_customround " + mode.Id);
        foreach (var player in players)
        {
            if (!IsVoter(player)) continue;
            using var voterCulture = new WithTemporaryCulture(player.GetLanguage());
            player.PrintToChat(Localizer["cr_question", RoundName(mode), _ballot.Required]);
            if (mode.WeaponRound) player.PrintToChat(Localizer["cr_arsenal"]);
            if(_sharedApi.UsesPanoramaHud && _intermission) OpenVote(player,_ballot);
        }
        command.ReplyToCommand(Localizer["cr_opened", RoundName(mode)]);
    }

    private static bool IsVoter(CCSPlayerController? player) =>
        player is { IsValid: true, IsBot: false, IsHLTV: false, TeamNum: 2 or 3, SteamID: > 0,
            Connected: PlayerConnectedState.Connected };

    [ConsoleCommand("css_roundvote", "Vote for the proposed custom round: yes / no")]
    public void OnCustomRoundVote(CCSPlayerController? player, CommandInfo command)
    {
        using var culture = new WithTemporaryCulture(player.GetLanguage());
        if (_ballot == null) { command.ReplyToCommand(Localizer["cr_no_vote"]); return; }
        var ballot = _ballot;
        if (_sharedApi?.UsesPanoramaHud == true && !_intermission)
        {
            command.ReplyToCommand("Голосование откроется после раунда");
            return;
        }
        if (command.ArgCount == 1 && player != null)
        {
            if(_sharedApi?.UsesPanoramaHud==true && OpenVote(player,ballot)) return;
            // Explicit !roundvote remains usable with an unavailable native surface or a legacy viewer.
            var ownerSteam=player.SteamID;
            var ownerUser=player.UserId;
            bool Current(CCSPlayerController voter)=>voter.IsValid&&voter.SteamID==ownerSteam&&voter.UserId==ownerUser;

            var menu = new ChatMenu(RoundName(ballot.Mode)) { PostSelectAction = PostSelectAction.Close };
            menu.AddMenuOption(Localizer["cr_yes"], (voter, _) => {if(Current(voter)) MenuVote(voter, ballot, true);});
            menu.AddMenuOption(Localizer["cr_no"], (voter, _) => {if(Current(voter)) MenuVote(voter, ballot, false);});
            MenuManager.OpenChatMenu(player, menu);
            return;
        }
        var answer = command.GetArg(1).ToLowerInvariant();
        if (answer is not ("yes" or "no" or "да" or "нет"))
        {
            command.ReplyToCommand(Localizer["cr_question", RoundName(ballot.Mode), ballot.Required]);
            return;
        }
        command.ReplyToCommand(CastRoundVote(player, ballot, answer is "yes" or "да"));
    }

    private void MenuVote(CCSPlayerController player, RoundBallot ballot, bool yes)
    {
        using var culture = new WithTemporaryCulture(player.GetLanguage());
        player.PrintToChat(CastRoundVote(player, ballot, yes));
    }

    private string CastRoundVote(CCSPlayerController? player, RoundBallot ballot, bool yes)
    {
        if (!ReferenceEquals(ballot, _ballot)) return Localizer["cr_no_vote"];
        if (_sharedApi?.UsesPanoramaHud==true && !_intermission) return "Голосование откроется после раунда";
        if (!IsVoter(player) || !ballot.Cast(player!.SteamID, yes)) return Localizer["cr_ineligible"];
        return Localizer["cr_recorded", ballot.Yes, ballot.Required];
    }

    private static bool LiveMatch() =>
        Utilities.FindAllEntitiesByDesignerName<CCSGameRulesProxy>("cs_gamerules").FirstOrDefault()?.GameRules
            is { WarmupPeriod: false, GameRestart: false, EndMatchOnRoundReset: false };

    private void AnnounceRound(string key, RoundMode mode)
    {
        foreach (var player in _sharedApi!.GetValidPlayers())
        {
            if (player.IsBot || player.IsHLTV) continue;
            using var culture = new WithTemporaryCulture(player.GetLanguage());
            player.PrintToChat(Localizer[key, RoundName(mode)]);
        }
    }

    [GameEventHandler(HookMode.Pre)]
    public HookResult OnCustomRoundPrestart(EventRoundPrestart ev, GameEventInfo info)
    {
        // A restart can skip round_end. The old rules must be gone before processing another ballot.
        if (_activeMode != null) FinishCustomRound();
        _intermission=false;
        CloseVotes();
        var ballot = _ballot;
        var mode = _scheduledMode ?? ballot?.Mode;
        bool passed = _scheduledMode!=null || ballot?.Passed==true;
        _scheduledMode=null;
        if(mode==null) return HookResult.Continue;
        _ballot = null;
        if (!passed || !LiveMatch())
        {
            AnnounceRound("cr_rejected", mode);
            return HookResult.Continue;
        }
        try
        {
            if (mode.WeaponRound)
            {
                _equipmentReset = new RoundSettings();
                _equipmentReset.Apply(new Dictionary<string, string> { ["mp_equipment_reset_rounds"] = "1" });
            }
            _roundSettings.Apply(mode.Settings);
        }
        catch (Exception ex)
        {
            RestoreCustomSettings(_roundSettings);
            ReleaseEquipmentReset();
            Logger.LogError(ex, "Unable to apply custom round {Id}", mode.Id);
            AnnounceRound("cr_failed", mode);
            return HookResult.Continue;
        }
        _activeMode = mode;
        _roundsPlayed++;
        Logger.LogInformation("Custom round {Id} started ({Yes} yes, {Required} required)", mode.Id, ballot?.Yes, ballot?.Required);
        AnnounceRound("cr_started", mode);
        return HookResult.Continue;
    }

    [GameEventHandler]
    public HookResult OnCustomRoundEnd(EventRoundEnd ev, GameEventInfo info)
    {
        _intermission=true;
        if(_ballot!=null && _sharedApi?.UsesPanoramaHud==true)
            foreach(var p in _sharedApi.GetValidPlayers()) OpenVote(p,_ballot);
        if (_activeMode != null) FinishCustomRound();
        return HookResult.Continue;
    }

    [GameEventHandler]
    public HookResult OnCustomRoundPoststart(EventRoundPoststart ev, GameEventInfo info)
    {
        // CS2 has issued the ordinary starting loadout to survivors on the following round.
        if (_equipmentReset != null && _activeMode == null) ReleaseEquipmentReset();
        return HookResult.Continue;
    }

    private void FinishCustomRound()
    {
        var finished = _activeMode!;
        _activeMode = null;
        RestoreCustomSettings(_roundSettings);
        AnnounceRound("cr_ended", finished);
    }

    private void RestoreCustomSettings(RoundSettings settings) =>
        settings.Restore(ex => Logger.LogError(ex, "Unable to restore custom round ConVar"));

    private void ReleaseEquipmentReset()
    {
        if (_equipmentReset == null) return;
        RestoreCustomSettings(_equipmentReset);
        _equipmentReset = null;
    }

    [ListenerHandler<Listeners.OnMapEnd>]
    public void ResetCustomRounds()
    {
        CloseVotes(); _intermission=false; _scheduledMode=null;
        _ballot = null;
        _activeMode = null;
        _roundsPlayed = 0;
        _nextProposal = 0;
        RestoreCustomSettings(_roundSettings);
        ReleaseEquipmentReset();
    }
}
