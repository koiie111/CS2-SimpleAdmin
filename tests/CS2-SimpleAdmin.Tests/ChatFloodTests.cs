using System.Text.Json;
using CS2_SimpleAdmin.Infrastructure;

namespace CS2_SimpleAdmin.Tests;

public sealed class ChatFloodTests
{
    private static readonly string[] Triggers = ["!", "/"];
    private static readonly ChatFloodOptions Default = new() { Enabled = true };
    private readonly ChatFlood _chat = new();

    public ChatFloodTests() => Apply(Default);
    private void Apply(ChatFloodOptions options) => _chat.Apply(options, ["css_vip", "css_knife", "css_ws"]);
    private FloodDecision Say(string s, long ms, bool team = false, int slot = 1, ulong id = 100) =>
        _chat.Check(slot, id, team, s, ms, Triggers);

    [Theory]
    [InlineData("Привет", "привет", "ПРИВЕТ")]
    [InlineData("Привет", "Привет!", "Привет!!!")]
    [InlineData("Куплю авик", "  куплю   авик", "КУПЛЮ\tавик!  ")]
    [InlineData("да", "Да ?!", "ДА…")]
    [InlineData("!", "!", "!")]
    public void NormalizesAcrossChannelsAndBlocksBeforeDelivery(string a, string b, string c)
    {
        Assert.False(Say(a, 0).Blocked);
        Assert.False(Say(b, 5, true).Blocked);
        Assert.Equal(new FloodDecision(true, 10), Say(c, 9));
        Assert.Equal(new FloodDecision(true), Say("новый текст", 10, true));
        Assert.False(Say("ещё", 100, slot: 2, id: 101).Blocked);
        Assert.Equal(new FloodDecision(true, 7), Say("другое", 3009));
        Assert.Equal(new FloodDecision(true, 1), Say("другое", 10008));
        Assert.False(Say("другое", 10009).Blocked);
    }

    [Fact]
    public void SlidingWindowAndInterleaving()
    {
        Assert.False(Say("На A", 0).Blocked);
        Assert.False(Say("На Б", 1000).Blocked);
        Assert.False(Say("На миду", 2000).Blocked);
        Assert.False(Say("На A", 3000).Blocked);
        Assert.False(Say("На A", 5000).Blocked);
        Assert.True(Say("На A", 7999).Blocked);
    }

    [Fact]
    public void OnlyRecognizedCommandsAreExempt()
    {
        for (int i = 0; i < 10; ++i) Assert.False(Say("!vip", i).Blocked);
        Assert.False(Say("!привет", 11).Blocked);
        Assert.False(Say("!привет", 12).Blocked);
        Assert.True(Say("!привет", 13).Blocked);
        Assert.False(Say("/knife", 14).Blocked);
        Assert.False(Say("!WS", 15).Blocked);
        Assert.True(Say("!fake hello", 16).Blocked);
        Assert.True(Say("!vipfake", 17).Blocked);
        Assert.True(Say("!!vip", 18).Blocked);
        Assert.True(Say("! vip", 19).Blocked);
    }

    [Fact]
    public void IgnoredLinesAndSeparateIdentity()
    {
        foreach (var s in new[] {"", " ", "?", "!", "А", "A", "ааа", "аа", "!", "?"})
            Assert.False(Say(s, 1).Blocked);
        Assert.True(Say("?", 2).Blocked);
        Assert.False(Say("?", 3, id: 101).Blocked);
        _chat.Forget(1);
        Assert.Equal(0, _chat.ActiveHistories);
        Say("a", 4); Say("a", 5); Say("a", 6);
        _chat.Clear();
        Assert.False(Say("a", 7).Blocked);
    }

    [Fact]
    public void FileProfileAndRuntimeReload()
    {
        var o = ChatFloodOptions.Parse("""{"Enabled":true,"Allowed":3,"WindowSeconds":2,"CooldownSeconds":4}""");
        Apply(o);
        for (int i = 0; i < 3; ++i) Assert.False(Say("a", i).Blocked);
        Assert.Equal(new FloodDecision(true, 4), Say("a", 3));
        Apply(o with { SharedChannels = false, CooldownSeconds = 1 });
        Assert.True(Say("b", 2000, true).Blocked);
        Assert.True(Say("a", 4002).Blocked);
        Assert.False(Say("a", 4003).Blocked);
        Apply(o with { Enabled = false });
        for (int i = 0; i < 50; ++i) Assert.False(Say("x", 5000).Blocked);
        Assert.Equal(0, _chat.ActiveHistories);
    }

    [Fact]
    public void SwitchesAreIndependent()
    {
        Apply(Default with { Allowed = 1, SharedChannels = false, IgnoreCase = false, CollapseWhitespace = false,
            TrimPunctuation = false, ConsecutiveOnly = true, BlockAllText = false, Remind = false });
        foreach (var s in new[] { "тест", "Тест", "Тест!", "Тест! ", "тест" })
            Assert.False(Say(s, 1).Blocked);
        Assert.True(Say("тест", 2).Blocked);
        Assert.False(Say("тест", 3, true).Blocked);
        Assert.False(Say("другое", 4).Blocked);
        Assert.Equal(new FloodDecision(true), Say("тест", 2000));
    }

    [Fact]
    public void DisabledChannelExceptionsAndExtension()
    {
        Apply(Default with { Allowed = 1, PublicChat = false, ExemptSteamIds = [234], ExtraCommands = ["menu"],
            Notify = false, ExtendOnAttempt = true });
        for (int i = 0; i < 4; ++i)
        {
            Assert.False(Say("a", i).Blocked);
            Assert.False(Say("b", i, true, id: 234).Blocked);
            Assert.False(Say("!menu", i, true).Blocked);
        }
        Assert.False(Say("a", 10, true).Blocked);
        Assert.Equal(new FloodDecision(true), Say("a", 11, true));
        Assert.True(Say("b", 9011, true).Blocked);
        Assert.True(Say("b", 10011, true).Blocked);
        Assert.False(Say("b", 20011, true).Blocked);
    }

    [Fact]
    public void BoundedHistorySurvivesLargeBursts()
    {
        for (int i = 0; i < 3000; ++i) Assert.False(Say("фраза " + i, i).Blocked);
        Assert.Equal(1, _chat.ActiveHistories);
        Assert.False(Say("фраза 2999", 3000).Blocked);
        Assert.True(Say("фраза 2999", 3001).Blocked);
    }

    [Theory]
    [InlineData("""{"Allowed":0}""")]
    [InlineData("""{"CooldownSeconds":301}""")]
    [InlineData("""{"WindowSeconds":0}""")]
    [InlineData("""{"ExtraCommands":["bad name"]}""")]
    [InlineData("""{"ExemptPermissions":null}""")]
    [InlineData("""{"Enabled":true,"PublicChat":false,"TeamChat":false}""")]
    [InlineData("""{"Message":"нет подстановки"}""")]
    public void RejectsInvalidConfig(string json) => Assert.Throws<InvalidDataException>(() => ChatFloodOptions.Parse(json));

    [Fact]
    public void ShippedProfileEnablesTheApprovedRules()
    {
        var path = Path.Combine(AppContext.BaseDirectory, "antiflood.example.json");
        var profile = ChatFloodOptions.Parse(File.ReadAllText(path));
        Apply(profile);
        Assert.True(profile.Enabled && profile.SharedChannels && profile.PublicChat && profile.TeamChat);
        Assert.False(Say("Привет", 0).Blocked);
        Assert.False(Say("другое", 1000).Blocked);
        Assert.False(Say("Привет!", 2000, true).Blocked);
        Assert.Equal(new FloodDecision(true, 10), Say("ПРИВЕТ", 4999));
        Assert.False(Say("/vip", 5000).Blocked);
        Assert.True(Say("любой текст", 6000, true).Blocked);
        Assert.False(Say("любой текст", 14999).Blocked);
    }

    [Fact]
    public void CanCountCommandsAndPreserveCooldownWhenHistoryChanges()
    {
        Apply(Default with { ExemptCommands = false, Allowed = 1 });
        Assert.False(Say("!vip", 0).Blocked);
        Assert.True(Say("!vip", 200).Blocked);
        Apply(Default with { IgnoreCase = false });
        Assert.True(Say("проверка", 400).Blocked);
        Assert.False(Say("проверка", 10200).Blocked);
    }

    [Fact]
    public void RejectsMalformedOrUnknownSettings()
    {
        Assert.Throws<JsonException>(() => ChatFloodOptions.Parse("{"));
        Assert.Throws<JsonException>(() => ChatFloodOptions.Parse("""{"Enabeld":true}"""));
        Assert.Throws<JsonException>(() => ChatFloodOptions.Parse("""{"Allowed":"2"}"""));
        Assert.False(ChatFloodOptions.Parse("{}").Enabled);
    }
}
