using System.Globalization;
using CounterStrikeSharp.API.Core;
using CounterStrikeSharp.API.Modules.Admin;
using CounterStrikeSharp.API.Modules.Commands;
using CounterStrikeSharp.API.Modules.Entities.Constants;

namespace CS2_SimpleAdmin_FunCommands;

public partial class CS2_SimpleAdmin_FunCommands
{
    // =================================
    // COMMAND HANDLERS
    // =================================

    [CommandHelper(1, "<#userid or name>")]
    [RequiresPermissions("@css/cheats")]
    private void OnNoclipCommand(CCSPlayerController? caller, CommandInfo command)
    {
        var targets = _sharedApi!.GetTarget(command);
        if (targets == null) return;

        foreach (var player in targets.Players)
        {
            if (player is not { IsValid: true, IsHLTV: false, PlayerPawn.Value.LifeState: (int)LifeState_t.LIFE_ALIVE }) continue;

            NoClip(caller, player);
        }
    }

    [RequiresPermissions("@css/cheats")]
    [CommandHelper(minArgs: 1, usage: "<#userid or name>", whoCanExecute: CommandUsage.CLIENT_AND_SERVER)]
    private void OnGodCommand(CCSPlayerController? caller, CommandInfo command)
    {
        var targets = _sharedApi!.GetTarget(command);
        if (targets == null) return;

        foreach (var player in targets.Players)
        {
            if (player is not { IsValid: true, IsHLTV: false, PlayerPawn.Value.LifeState: (int)LifeState_t.LIFE_ALIVE }) continue;

            God(caller, player);
        }
    }

    [CommandHelper(1, "<#userid or name> [duration]")]
    [RequiresPermissions("@css/slay")]
    private void OnFreezeCommand(CCSPlayerController? caller, CommandInfo command)
    {
        int.TryParse(command.GetArg(2), out var time);
        var targets = _sharedApi!.GetTarget(command);
        if (targets == null) return;

        foreach (var player in targets.Players)
        {
            if (player is not { IsValid: true, IsHLTV: false, PlayerPawn.Value.LifeState: (int)LifeState_t.LIFE_ALIVE }) continue;

            Freeze(caller, player, time);
        }
    }

    [CommandHelper(1, "<#userid or name>")]
    [RequiresPermissions("@css/slay")]
    private void OnUnfreezeCommand(CCSPlayerController? caller, CommandInfo command)
    {
        var targets = _sharedApi!.GetTarget(command);
        if (targets == null) return;

        foreach (var player in targets.Players)
        {
            if (player is not { IsValid: true, IsHLTV: false, PlayerPawn.Value.LifeState: (int)LifeState_t.LIFE_ALIVE }) continue;

            Unfreeze(caller, player);
        }
    }

    [CommandHelper(2, "<#userid or name> <weapon>")]
    [RequiresPermissions("@css/cheats")]
    private void OnGiveWeaponCommand(CCSPlayerController? caller, CommandInfo command)
    {
        var weaponName = command.GetArg(2);
        if (Enum.TryParse(weaponName, true, out CsItem weapon))
        {
            var targets = _sharedApi!.GetTarget(command);
            if (targets == null) return;

            foreach (var player in targets.Players)
            {
                if (player is not { IsValid: true, IsHLTV: false, PlayerPawn.Value.LifeState: (int)LifeState_t.LIFE_ALIVE }) continue;
                if (!caller.CanTarget(player)) continue;

                player.GiveNamedItem(weapon);
                LogAndShowActivity(caller, player, "fun_admin_give_message", "css_give", weapon.ToString());
            }
        }
    }

    [CommandHelper(1, "<#userid or name>")]
    [RequiresPermissions("@css/slay")]
    private void OnStripWeaponsCommand(CCSPlayerController? caller, CommandInfo command)
    {
        var targets = _sharedApi!.GetTarget(command);
        if (targets == null) return;

        foreach (var player in targets.Players)
        {
            if (player is not { IsValid: true, IsHLTV: false, PlayerPawn.Value.LifeState: (int)LifeState_t.LIFE_ALIVE }) continue;
            if (!caller.CanTarget(player)) continue;

            player.RemoveWeapons();
            LogAndShowActivity(caller, player, "fun_admin_strip_message", "css_strip");
        }
    }

    [CommandHelper(2, "<#userid or name> <hp>")]
    [RequiresPermissions("@css/slay")]
    private void OnSetHpCommand(CCSPlayerController? caller, CommandInfo command)
    {
        if (int.TryParse(command.GetArg(2), out var hp))
        {
            var targets = _sharedApi!.GetTarget(command);
            if (targets == null) return;

            foreach (var player in targets.Players)
            {
                if (player is not { IsValid: true, IsHLTV: false, PlayerPawn.Value.LifeState: (int)LifeState_t.LIFE_ALIVE }) continue;
                if (!caller.CanTarget(player)) continue;

                player.SetHp(hp);
                LogAndShowActivity(caller, player, "fun_admin_hp_message", "css_hp", hp.ToString());
            }
        }
    }

    [CommandHelper(2, "<#userid or name> <speed>")]
    [RequiresPermissions("@css/slay")]
    private void OnSetSpeedCommand(CCSPlayerController? caller, CommandInfo command)
    {
        if (float.TryParse(command.GetArg(2), NumberStyles.Float, CultureInfo.InvariantCulture, out var speed) && float.IsFinite(speed))
        {
            var targets = _sharedApi!.GetTarget(command);
            if (targets == null) return;

            foreach (var player in targets.Players)
            {
                if (player is not { IsValid: true, IsHLTV: false, PlayerPawn.Value.LifeState: (int)LifeState_t.LIFE_ALIVE }) continue;
                if (!caller.CanTarget(player)) continue;

                ApplyMovementEffect(player, speed, speed: true);

                LogAndShowActivity(caller, player, "fun_admin_speed_message", "css_speed", speed.ToString(CultureInfo.InvariantCulture));
            }
        }
    }

    [CommandHelper(2, "<#userid or name> <gravity>")]
    [RequiresPermissions("@css/slay")]
    private void OnSetGravityCommand(CCSPlayerController? caller, CommandInfo command)
    {
        if (float.TryParse(command.GetArg(2), NumberStyles.Float, CultureInfo.InvariantCulture, out var gravity) && float.IsFinite(gravity))
        {
            var targets = _sharedApi!.GetTarget(command);
            if (targets == null) return;

            foreach (var player in targets.Players)
            {
                if (player is not { IsValid: true, IsHLTV: false, PlayerPawn.Value.LifeState: (int)LifeState_t.LIFE_ALIVE }) continue;
                if (!caller.CanTarget(player)) continue;

                ApplyMovementEffect(player, gravity, speed: false);

                LogAndShowActivity(caller, player, "fun_admin_gravity_message", "css_gravity", gravity.ToString(CultureInfo.InvariantCulture));
            }
        }
    }

    [CommandHelper(2, "<#userid or name> <money>")]
    [RequiresPermissions("@css/slay")]
    private void OnSetMoneyCommand(CCSPlayerController? caller, CommandInfo command)
    {
        if (int.TryParse(command.GetArg(2), out var money))
        {
            var targets = _sharedApi!.GetTarget(command);
            if (targets == null) return;

            foreach (var player in targets.Players)
            {
                if (player is not { IsValid: true, IsHLTV: false, Connected: PlayerConnectedState.PlayerConnected }) continue;
                if (!caller.CanTarget(player)) continue;

                player.SetMoney(money);
                LogAndShowActivity(caller, player, "fun_admin_money_message", "css_money", money.ToString());
            }
        }
    }

    [CommandHelper(2, "<#userid or name> <size>")]
    [RequiresPermissions("@css/slay")]
    private void OnSetResizeCommand(CCSPlayerController? caller, CommandInfo command)
    {
        if (float.TryParse(command.GetArg(2), NumberStyles.Float, CultureInfo.InvariantCulture, out var size))
        {
            var targets = _sharedApi!.GetTarget(command);
            if (targets == null) return;

            foreach (var player in targets.Players)
            {
                if (player is not { IsValid: true, IsHLTV: false, PlayerPawn.Value.LifeState: (int)LifeState_t.LIFE_ALIVE }) continue;

                Resize(caller, player, size);
            }
        }
    }

    // =================================
    // HELPER METHOD FOR ACTIVITIES WITH INDIVIDUAL COMMAND LOGGING
    // =================================

    private void LogAndShowActivity(CCSPlayerController? caller, CCSPlayerController target,
        string messageKey, string baseCommand, string? argument = null, string? activityArgument = null)
    {
        var targetName = target.PlayerName;
        ShowActivity(caller, targetName, messageKey, activityArgument ?? argument);
        LogActivityCommand(caller, target, targetName, baseCommand, argument);
    }

    private void ShowActivity(CCSPlayerController? caller, string targetName, string messageKey, string? argument = null)
    {
        if (caller != null && _sharedApi!.IsAdminSilent(caller)) return;

        var callerName = caller?.PlayerName ?? "Console";
        object[] args = argument == null ? ["CALLER", targetName] : ["CALLER", targetName, argument];
        if (Localizer != null)
            _sharedApi!.ShowAdminActivityLocalized(Localizer, messageKey, callerName, false, args);
        else
            _sharedApi!.ShowAdminActivity(messageKey, callerName, false, args);
    }

    private void LogActivityCommand(CCSPlayerController? caller, CCSPlayerController target,
        string targetName, string baseCommand, string? argument)
    {
        var logTarget = string.IsNullOrEmpty(targetName) ? target.SteamID.ToString() : targetName;
        var logCommand = argument == null ? $"{baseCommand} {logTarget}" : $"{baseCommand} {logTarget} {argument}";
        _sharedApi!.LogCommand(caller, logCommand);
    }
}
