using CounterStrikeSharp.API.Core;
using CounterStrikeSharp.API.Modules.Timers;

namespace CS2_SimpleAdmin_FunCommands;

public partial class CS2_SimpleAdmin_FunCommands
{
    private readonly record struct MovementEffect(
        CCSPlayerController Player, int Slot, float? Speed, float? Gravity);

    private readonly Dictionary<uint, MovementEffect> _movementEffects = [];
    private FunctionReference? _movementCallback;
    private nint _movementTimer;

    // Keep only BCL values across plugin load contexts. A pawn serial changes on respawn.
    private const string ReloadKey = "CS2-SimpleAdmin.FunCommands.MovementOnReload";

    private void SaveReloadedMovement(bool hotReload)
    {
        var saved = new List<(int Slot, uint Controller, uint Pawn, float? Speed, float? Gravity)>();
        if (hotReload)
        {
            foreach (var (id, effect) in _movementEffects)
                if (effect.Player.IsValid && effect.Player.PawnIsAlive)
                    saved.Add((effect.Slot, id, effect.Player.PlayerPawn.Raw, effect.Speed, effect.Gravity));
        }
        AppContext.SetData(ReloadKey, saved.Count > 0 ? saved : null);
    }

    private void RestoreReloadedMovement(bool hotReload)
    {
        var saved = AppContext.GetData(ReloadKey) as List<(int Slot, uint Controller, uint Pawn, float? Speed, float? Gravity)>;
        AppContext.SetData(ReloadKey, null);
        if (!hotReload || saved == null) return;
        foreach (var effect in saved)
        {
            var player = CounterStrikeSharp.API.Utilities.GetPlayerFromSlot(effect.Slot);
            if (player is not { IsValid: true, PawnIsAlive: true } || player.EntityHandle.Raw != effect.Controller ||
                player.PlayerPawn.Raw != effect.Pawn) continue;
            if (effect.Speed is float speed) ApplyMovementEffect(player, speed, true);
            if (effect.Gravity is float gravity) ApplyMovementEffect(player, gravity, false);
        }
    }

    private void ApplyMovementEffect(CCSPlayerController player, float value, bool speed)
    {
        var pawn = player.PlayerPawn.Value;
        if (pawn == null) return;

        if (speed)
            pawn.VelocityModifier = value;
        else
            pawn.ActualGravityScale = value;

        var id = player.EntityHandle.Raw;
        if (!_movementEffects.TryGetValue(id, out var effect))
        {
            if (value == 1f) return;
            effect = new MovementEffect(player, player.Slot, null, null);
        }

        float? requested = value == 1f ? null : value;
        effect = speed ? effect with { Speed = requested } : effect with { Gravity = requested };
        if (effect.Speed == null && effect.Gravity == null)
        {
            _movementEffects.Remove(id);
            StopMovementTimerIfIdle();
            return;
        }

        if (_movementTimer == 0)
        {
            // Own the callback explicitly: Timer.Kill only releases the native timer.
            _movementCallback ??= FunctionReference.Create(MaintainMovementEffects);
            _movementTimer = NativeAPI.CreateTimer(0.12f, _movementCallback, (int)TimerFlags.REPEAT);
        }
        _movementEffects[id] = effect;
    }

    private void MaintainMovementEffects()
    {
        foreach (var (id, effect) in _movementEffects)
        {
            var player = effect.Player;
            if (!player.IsValid || player.Connected != PlayerConnectedState.PlayerConnected)
            {
                // Dictionary.Remove is allowed during enumeration on .NET 8.
                _movementEffects.Remove(id);
                continue;
            }

            var pawn = player.PlayerPawn.Value;
            if (pawn is not { LifeState: (int)LifeState_t.LIFE_ALIVE })
                continue;

            if (effect.Speed is float speed && Math.Abs(pawn.VelocityModifier - speed) > 0.0001f)
                pawn.VelocityModifier = speed;
            if (effect.Gravity is float gravity && Math.Abs(pawn.ActualGravityScale - gravity) > 0.0001f)
                pawn.ActualGravityScale = gravity;
        }

        StopMovementTimerIfIdle();
    }

    private static void RestoreMovement(MovementEffect effect)
    {
        if (!effect.Player.IsValid || effect.Player.PlayerPawn.Value is not { IsValid: true } pawn)
            return;

        // Leave values subsequently changed by the engine or another plugin alone.
        if (effect.Speed is float speed && pawn.VelocityModifier == speed)
            pawn.VelocityModifier = 1f;
        if (effect.Gravity is float gravity && pawn.ActualGravityScale == gravity)
            pawn.ActualGravityScale = 1f;
    }

    private void StopMovementTimerIfIdle()
    {
        if (_movementEffects.Count != 0 || _movementTimer == 0) return;

        NativeAPI.KillTimer(_movementTimer);
        _movementTimer = 0;
    }
}
