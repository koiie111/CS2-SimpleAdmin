using CS2_SimpleAdmin.Hud;
using Xunit;
using System.Reflection;

namespace CS2_SimpleAdmin.Tests;

public class HudPrivateChatTests
{
    [Fact]
    public void ClosingChatAndChangingMapKeepLegacyUntilTheSlotDisconnects()
    {
        const int slot = 8;
        using var plugin = new TestPlugin(new(), new OutageProvider());
        var legacy = (HashSet<int>)typeof(AdminHud)
            .GetField("Legacy", BindingFlags.Static | BindingFlags.NonPublic)!.GetValue(null)!;
        legacy.Add(slot);
        try
        {
            AdminHud.CloseChatView(slot);
            Assert.Contains(slot, legacy);
            AdminHud.Reset(keepLegacy: true);
            Assert.Contains(slot, legacy);
            AdminHud.Forget(slot);
            Assert.DoesNotContain(slot, legacy);
        }
        finally
        {
            AdminHud.Forget(slot);
        }
    }

    [Theory]
    [InlineData("\"hostname \"Тестовый сервер\"\"", "hostname \"Тестовый сервер\"")]
    [InlineData("hostname \"Тестовый сервер\"", "hostname \"Тестовый сервер\"")]
    [InlineData("\"ответ коллеге\"", "ответ коллеге")]
    [InlineData("!cancel", "!cancel")]
    public void PromptPreservesTheArgumentsInsideTheChatEnvelope(string raw, string expected) =>
        Assert.Equal(expected, AdminHud.PrivateChatText(raw));
}
