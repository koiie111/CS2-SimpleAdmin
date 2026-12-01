using CounterStrikeSharp.API;
using CounterStrikeSharp.API.Core;
using CounterStrikeSharp.API.Core.Attributes.Registration;

namespace CS2_SimpleAdmin_FunCommands;

public partial class CS2_SimpleAdmin_FunCommands
{
    [GameEventHandler]
    public HookResult OnPlayerHurt(EventPlayerHurt @event, GameEventInfo info)
    {
        if (_godPlayers.Count == 0) return HookResult.Continue;

        var player = @event.Userid;
        if (player == null || !player.IsValid ||
            !_godPlayers.TryGetValue(player.Slot, out var id) || id != player.EntityHandle.Raw)
            return HookResult.Continue;

        @event.DmgHealth = 0;
        @event.DmgArmor = 0;

        if (player.PlayerPawn.Value is { IsValid: true } pawn)
        {
            pawn.Health = pawn.MaxHealth;
            Utilities.SetStateChanged(pawn, "CBaseEntity", "m_iHealth");
        }

        return HookResult.Continue;
    }

    [GameEventHandler]
    public HookResult OnPlayerDeath(EventPlayerDeath @event, GameEventInfo info)
    {
        if (_godPlayers.Count == 0 && _movementEffects.Count == 0) return HookResult.Continue;

        var player = @event.Userid;
        if (player == null || !player.IsValid) return HookResult.Continue;

        var id = player.EntityHandle.Raw;
        if (_godPlayers.TryGetValue(player.Slot, out var godId) && godId == id)
            _godPlayers.Remove(player.Slot);
        _movementEffects.Remove(id);
        StopMovementTimerIfIdle();
        return HookResult.Continue;
    }

    [GameEventHandler]
    public HookResult OnRoundStart(EventRoundStart @event, GameEventInfo info)
    {
        ClearPlayerEffects();
        return HookResult.Continue;
    }

    private void OnClientDisconnect(int slot)
    {
        _godPlayers.Remove(slot);

        foreach (var (id, effect) in _movementEffects)
        {
            if (effect.Slot == slot)
                _movementEffects.Remove(id);
        }
        StopMovementTimerIfIdle();
    }

    private void OnMapEnd()
    {
        ClearPlayerEffects();
        CancelPendingUnfreezes();
    }

    private void ClearPlayerEffects()
    {
        _godPlayers.Clear();
        _movementEffects.Clear();
        StopMovementTimerIfIdle();
    }
}
