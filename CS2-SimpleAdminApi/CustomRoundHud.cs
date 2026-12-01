using CounterStrikeSharp.API.Core;

namespace CS2_SimpleAdmin.Hud;

public sealed record HudPreset(string Id, string Title, string Description, bool ReplacesWeapons);

public interface ICustomRoundHud
{
    IReadOnlyList<HudPreset> Presets(CCSPlayerController player);
    string Schedule(CCSPlayerController player, string id);
}
