using CS2_SimpleAdmin.Hud;
using Xunit;

namespace CS2_SimpleAdmin.Tests;

public class HudPrivateChatTests
{
    [Theory]
    [InlineData("\"hostname \"Тестовый сервер\"\"", "hostname \"Тестовый сервер\"")]
    [InlineData("hostname \"Тестовый сервер\"", "hostname \"Тестовый сервер\"")]
    [InlineData("\"ответ коллеге\"", "ответ коллеге")]
    [InlineData("!cancel", "!cancel")]
    public void PromptPreservesTheArgumentsInsideTheChatEnvelope(string raw, string expected) =>
        Assert.Equal(expected, AdminHud.PrivateChatText(raw));
}
