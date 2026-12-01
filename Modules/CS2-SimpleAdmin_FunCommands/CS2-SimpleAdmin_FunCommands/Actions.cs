using System.Globalization;
using CounterStrikeSharp.API;
using CounterStrikeSharp.API.Core;

namespace CS2_SimpleAdmin_FunCommands;

public partial class CS2_SimpleAdmin_FunCommands
{
    private void God(CCSPlayerController? caller, CCSPlayerController player)
    {
        if (!player.IsValid || !caller.CanTarget(player)) return;

        var slot = player.Slot;
        var id = player.EntityHandle.Raw;
        if (_godPlayers.TryGetValue(slot, out var current) && current == id)
            _godPlayers.Remove(slot);
        else
            _godPlayers[slot] = id;

        LogAndShowActivity(caller, player, "fun_admin_god_message", "css_god");
    }

    private void NoClip(CCSPlayerController? caller, CCSPlayerController player)
    {
        if (!player.IsValid || !caller.CanTarget(player)) return;

        player.Pawn.Value?.ToggleNoclip();
        LogAndShowActivity(caller, player, "fun_admin_noclip_message", "css_noclip");
    }

    private void Freeze(CCSPlayerController? caller, CCSPlayerController player, int time)
    {
        if (!player.IsValid || !caller.CanTarget(player)) return;

        if (player.Pawn.Value is not { IsValid: true } pawn) return;
        FreezePawn(player.Slot, pawn, time);
        var targetName = player.PlayerName;
        ShowActivity(caller, targetName, "fun_admin_freeze_message");
        LogActivityCommand(caller, player, targetName, "css_freeze", time.ToString());
    }

    private void Unfreeze(CCSPlayerController? caller, CCSPlayerController player)
    {
        if (!player.IsValid || !caller.CanTarget(player)) return;

        ClearFreeze(player.Slot);
        player.Pawn.Value?.Unfreeze();
        LogAndShowActivity(caller, player, "fun_admin_unfreeze_message", "css_unfreeze");
    }

    private void Resize(CCSPlayerController? caller, CCSPlayerController player, float size)
    {
        if (!player.IsValid || !caller.CanTarget(player)) return;

        var invariantSize = size.ToString(CultureInfo.InvariantCulture);
        var pawn = player.PlayerPawn.Value;
        if (pawn?.CBodyComponent?.SceneNode is { } sceneNode)
        {
            sceneNode.GetSkeletonInstance().Scale = size;
            pawn.AcceptInput("SetScale", null, null, invariantSize);

            Server.NextWorldUpdate(() =>
            {
                if (player.IsValid && player.PlayerPawn.Value is { IsValid: true } currentPawn)
                    Utilities.SetStateChanged(currentPawn, "CBaseEntity", "m_CBodyComponent");
            });
        }

        LogAndShowActivity(caller, player, "fun_admin_resize_message", "css_resize", size.ToString(), invariantSize);
    }
}
