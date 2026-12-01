using System.Text.Json;
using CS2_SimpleAdmin_FunCommands;

namespace CS2_SimpleAdmin.Tests;

public class CustomRoundsTests
{
    [Fact]
    public void StrictMajorityUsesOriginalElectorateAndEachSteamIdOnce()
    {
        var ballot = new RoundBallot(new("moon", "", false, []), [11, 12, 13, 14]);
        Assert.True(ballot.Cast(11, true));
        Assert.False(ballot.Cast(11, true));
        Assert.False(ballot.Cast(99, true));
        Assert.True(ballot.Cast(12, false));
        Assert.False(ballot.Cast(12, true));
        Assert.True(ballot.Cast(13, true));
        Assert.False(ballot.Passed);
        Assert.True(ballot.Cast(14, true));
        Assert.True(ballot.Passed);
        Assert.Equal(3, ballot.Required);
    }

    [Fact]
    public void OldConfigGetsDefaultsAndCustomCatalogReplacesThem()
    {
        var legacy = JsonSerializer.Deserialize<Config>("{}")!;
        Assert.Equal(1, legacy.CustomRounds.MaxPerMap);
        Assert.All(legacy.CustomRounds.Presets.Values, p => Assert.NotEmpty(p.Compile()));
        var custom = JsonSerializer.Deserialize<Config>("""
            {"CustomRounds":{"Presets":{"moon_nova":{"Name":"Moon Nova","Weapon":"nova","Rules":{"sv_gravity":320}}}}}
            """)!;
        var mode = Assert.Single(custom.CustomRounds.Presets).Value.Compile();
        Assert.Equal("320", mode["sv_gravity"]);
        Assert.Equal("weapon_nova", mode["mp_ct_default_primary"]);
        Assert.Equal("weapon_nova", mode["mp_t_default_primary"]);
        Assert.Equal("", mode["mp_t_default_secondary"]);
    }

    [Theory]
    [InlineData("""{"moon_scouts":{"Weapon":"nova"}}""", "nova")]
    [InlineData("""{"moon_scouts":{"Weapon":"nova"},"flying_scoutsman":{"Weapon":"awp"}}""", "awp")]
    public void FlyingScoutsmanUsesNewCommandInExistingCatalogs(string presets, string expectedWeapon)
    {
        var options = JsonSerializer.Deserialize<CustomRoundOptions>("{\"Presets\":" + presets + "}")!;
        var entry = Assert.Single(options.Presets);
        Assert.Equal("flying_scoutsman", entry.Key);
        Assert.Equal(expectedWeapon, entry.Value.Weapon);
    }

    [Theory]
    [InlineData("sv_gravity", double.NaN)]
    [InlineData("sv_gravity", 0)]
    [InlineData("mp_damage_headshot_only", 0.5)]
    [InlineData("mp_restartgame", 1)]
    public void InvalidRulesRejectWholePreset(string key, double value)
    {
        var preset = new CustomRoundPreset { Weapon = "deagle", Rules = new() { [key] = value } };
        Assert.Throws<ArgumentException>(() => preset.Compile());
    }

    [Fact]
    public void InvalidOrEmptyLoadoutCannotBecomeAProposal()
    {
        Assert.Throws<ArgumentException>(() => new CustomRoundPreset().Compile());
        Assert.Throws<ArgumentException>(() => new CustomRoundPreset { Weapon = "c4" }.Compile());
    }
}
