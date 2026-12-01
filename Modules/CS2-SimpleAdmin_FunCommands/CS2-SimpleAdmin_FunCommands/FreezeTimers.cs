using CounterStrikeSharp.API.Core;
using CounterStrikeSharp.API.Modules.Timers;

namespace CS2_SimpleAdmin_FunCommands;

public partial class CS2_SimpleAdmin_FunCommands
{
    private readonly Dictionary<int, nint> _unfreezeTimers = [];

    private void ScheduleUnfreeze(CCSPlayerController player, int time)
    {
        var referenceId = 0;
        var callback = FunctionReference.Create((Action)(() =>
        {
            try
            {
                if (player.IsValid && player.Pawn.Value is { IsValid: true } pawn)
                    pawn.Unfreeze();
            }
            finally
            {
                // CSS removes the native one-shot after this callback returns.
                _unfreezeTimers.Remove(referenceId);
                FunctionReference.Remove(referenceId);
            }
        }));
        referenceId = callback.Identifier;

        try
        {
            _unfreezeTimers.Add(referenceId,
                NativeAPI.CreateTimer(time, callback, (int)TimerFlags.STOP_ON_MAPCHANGE));
        }
        catch
        {
            FunctionReference.Remove(referenceId);
            throw;
        }
    }

    private void CancelPendingUnfreezes()
    {
        foreach (var (referenceId, timer) in _unfreezeTimers)
        {
            NativeAPI.KillTimer(timer);
            FunctionReference.Remove(referenceId);
        }

        _unfreezeTimers.Clear();
    }
}
