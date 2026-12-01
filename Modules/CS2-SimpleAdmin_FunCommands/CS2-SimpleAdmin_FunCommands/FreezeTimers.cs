using CounterStrikeSharp.API.Core;

namespace CS2_SimpleAdmin_FunCommands;

public partial class CS2_SimpleAdmin_FunCommands
{
    private readonly record struct FreezeEffect(CBasePlayerPawn Pawn, nint Timer = 0, int CallbackId = 0);
    private readonly Dictionary<int, FreezeEffect> _freezes = [];

    private void FreezePawn(int slot, CBasePlayerPawn pawn, int duration)
    {
        if (_freezes.TryGetValue(slot, out var previous))
            ClearFreeze(slot, restoreMovement: previous.Pawn != pawn);
        pawn.Freeze();
        _freezes[slot] = new FreezeEffect(pawn);
        if (duration <= 0) return;

        var callback = FunctionReference.Create((Action)(() =>
        {
            // The native one-shot disposes itself after the callback returns.
            if (!_freezes.Remove(slot, out var effect)) return;
            try
            {
                UnfreezeIfStillFrozen(effect.Pawn);
            }
            finally
            {
                FunctionReference.Remove(effect.CallbackId);
            }
        }));
        try
        {
            var timer = NativeAPI.CreateTimer(duration, callback, 0);
            _freezes[slot] = new FreezeEffect(pawn, timer, callback.Identifier);
        }
        catch
        {
            FunctionReference.Remove(callback.Identifier);
            ClearFreeze(slot, restoreMovement: true);
            throw;
        }
    }

    private static void UnfreezeIfStillFrozen(CBasePlayerPawn pawn)
    {
        if (pawn.IsValid && pawn.MoveType == MoveType_t.MOVETYPE_INVALID)
            pawn.Unfreeze();
    }

    private void ClearFreeze(int slot, bool restoreMovement = false)
    {
        if (!_freezes.Remove(slot, out var effect)) return;
        if (effect.Timer != 0)
        {
            NativeAPI.KillTimer(effect.Timer);
            FunctionReference.Remove(effect.CallbackId);
        }
        if (restoreMovement)
            UnfreezeIfStillFrozen(effect.Pawn);
    }

    private void ClearFreezes(bool restoreMovement)
    {
        foreach (var slot in _freezes.Keys)
            ClearFreeze(slot, restoreMovement);
    }
}
