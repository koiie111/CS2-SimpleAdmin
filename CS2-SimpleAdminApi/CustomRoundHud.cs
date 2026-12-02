using CounterStrikeSharp.API.Core;

namespace CS2_SimpleAdmin.Hud;

public sealed record HudPreset(string Id, string Title, string Description, bool ReplacesWeapons);

public readonly record struct HudRoundElectorate(int Eligible, int Minimum)
{
    public int Majority => Eligible / 2 + 1;
}

public interface ICustomRoundHud
{
    IReadOnlyList<HudPreset> Presets(CCSPlayerController player);
    HudRoundElectorate Electorate();
    string Schedule(CCSPlayerController player, string id);
}
