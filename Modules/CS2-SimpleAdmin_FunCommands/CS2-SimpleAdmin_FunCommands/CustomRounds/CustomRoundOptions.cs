using System.Globalization;
using System.Text.Json.Serialization;

namespace CS2_SimpleAdmin_FunCommands;

public sealed class CustomRoundOptions : IJsonOnDeserialized
{
    public bool Enabled { get; set; } = true;
    public int MaxPerMap { get; set; } = 1;
    public int MinimumPlayers { get; set; } = 2;
    public int ProposalCooldownSeconds { get; set; } = 90;
    public Dictionary<string, CustomRoundPreset> Presets { get; set; } = CustomRoundPreset.Defaults();

    void IJsonOnDeserialized.OnDeserialized()
    {
        if (Presets != null && Presets.Remove("moon_scouts", out var previous) &&
            !Presets.Keys.Contains("flying_scoutsman", StringComparer.OrdinalIgnoreCase))
            Presets.Add("flying_scoutsman", previous);
    }
}

public sealed class CustomRoundPreset
{
    // Use Name for custom display text. Built-in IDs have localized names.
    public string Name { get; set; } = "";
    public string Description { get; set; } = "";
    public string? Weapon { get; set; }
    public Dictionary<string, double> Rules { get; set; } = new();

    internal static Dictionary<string, CustomRoundPreset> Defaults() => new()
    {
        ["moon"] = new() { Rules = new() { ["sv_gravity"] = 320 } },
        ["heavy"] = new() { Rules = new() { ["sv_gravity"] = 1200 } },
        ["highjump"] = new() { Rules = new() { ["sv_jump_impulse"] = 430, ["sv_falldamage_scale"] = 0 } },
        ["ice"] = new() { Rules = new() { ["sv_friction"] = 1.2 } },
        ["bunnyhop"] = new() { Rules = new() { ["sv_autobunnyhopping"] = 1, ["sv_enablebunnyhopping"] = 1, ["sv_airaccelerate"] = 80 } },
        ["headshots"] = new() { Rules = new() { ["mp_damage_headshot_only"] = 1 } },
        ["precision"] = new() { Rules = new() { ["weapon_accuracy_nospread"] = 1 } },
        ["knives"] = new() { Weapon = "knife" },
        ["deagle"] = new() { Weapon = "deagle" },
        ["scouts"] = new() { Weapon = "ssg08" },
        ["awp"] = new() { Weapon = "awp" },
        ["shotguns"] = new() { Weapon = "nova" },
        ["revolvers"] = new() { Weapon = "revolver" },
        ["flying_scoutsman"] = new() { Weapon = "ssg08", Rules = new() { ["sv_gravity"] = 320 } },
        ["deagle_hs"] = new() { Weapon = "deagle", Rules = new() { ["mp_damage_headshot_only"] = 1 } }
    };

    // Values of integer / boolean rules must be integral. No executable config strings.
    private static readonly Dictionary<string, (double Min, double Max, bool Integral)> Limits = new()
    {
        ["sv_gravity"] = (100, 1600, false),
        ["sv_jump_impulse"] = (100, 500, false),
        ["sv_falldamage_scale"] = (0, 2, false),
        ["sv_airaccelerate"] = (1, 150, false),
        ["sv_friction"] = (0.5, 10, false),
        ["sv_enablebunnyhopping"] = (0, 1, true),
        ["sv_autobunnyhopping"] = (0, 1, true),
        ["mp_damage_headshot_only"] = (0, 1, true),
        ["weapon_accuracy_nospread"] = (0, 1, true)
    };

    private static readonly HashSet<string> Pistols = new(StringComparer.Ordinal)
        { "deagle", "revolver", "usp_silencer", "glock", "hkp2000", "p250", "elite", "tec9", "fiveseven", "cz75a" };
    private static readonly HashSet<string> Primaries = new(StringComparer.Ordinal)
        { "ssg08", "awp", "nova", "xm1014", "mag7", "sawedoff", "ak47", "m4a1", "m4a1_silencer", "famas", "galilar", "aug", "sg556",
          "mp9", "mp7", "mp5sd", "mac10", "ump45", "p90", "bizon", "negev", "m249", "scar20", "g3sg1" };

    internal Dictionary<string, string> Compile()
    {
        var settings = new Dictionary<string, string>();
        if (Rules == null) throw new ArgumentException("Rules must be an object");
        foreach (var (key, value) in Rules)
        {
            if (!Limits.TryGetValue(key, out var limit) || !double.IsFinite(value) ||
                value < limit.Min || value > limit.Max || (limit.Integral && value != Math.Truncate(value)))
                throw new ArgumentException($"Unsupported rule or value: {key} = {value}");
            settings.Add(key, value.ToString("R", CultureInfo.InvariantCulture));
        }

        if (Weapon != null)
        {
            var pistol = Pistols.Contains(Weapon);
            var primary = Primaries.Contains(Weapon);
            if (!pistol && !primary && Weapon != "knife") throw new ArgumentException($"Unsupported weapon: {Weapon}");
            foreach (var team in new[] { "t", "ct" })
            {
                settings.Add($"mp_{team}_default_primary", primary ? $"weapon_{Weapon}" : "");
                settings.Add($"mp_{team}_default_secondary", pistol ? $"weapon_{Weapon}" : "");
                settings.Add($"mp_{team}_default_grenades", "");
            }
            settings.Add("mp_buytime", "0");
            settings.Add("mp_buy_allow_guns", "0");
            settings.Add("mp_buy_allow_grenades", "0");
        }
        if (settings.Count == 0) throw new ArgumentException("Empty preset");
        return settings;
    }
}

internal sealed record RoundMode(string Id, string Name, bool WeaponRound, Dictionary<string, string> Settings);

internal sealed class RoundBallot(RoundMode mode, HashSet<ulong> eligible)
{
    internal RoundMode Mode { get; } = mode;
    private readonly HashSet<ulong> _voted = [];
    internal int Yes { get; private set; }
    internal int Required { get; } = eligible.Count / 2 + 1;
    internal bool Passed => Yes >= Required;

    internal bool Cast(ulong steamId, bool yes)
    {
        if (!eligible.Contains(steamId) || !_voted.Add(steamId)) return false;
        if (yes) Yes++;
        return true;
    }
}
