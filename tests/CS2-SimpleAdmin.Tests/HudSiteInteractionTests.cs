using CS2_SimpleAdmin.Hud.Site;

namespace CS2_SimpleAdmin.Tests;

public sealed class HudSiteInteractionTests
{
    [Fact]
    public void DoubleClickCannotExecuteTwoMutations()
    {
        var gate = new HudSiteScreenGate();
        gate.Bind(10);
        var writes = 0;
        Parallel.For(0, 20, _ =>
        {
            if (gate.TryConsume(10, true))
                Interlocked.Increment(ref writes);
        });
        Assert.Equal(1, writes);
    }

    [Fact]
    public void LateClickAfterBackOrReconnectCannotExecute()
    {
        var gate = new HudSiteScreenGate();
        gate.Bind(10);
        Assert.False(gate.TryConsume(11, true));
        Assert.False(gate.TryConsume(10, false));
        Assert.True(gate.TryConsume(10, true));
    }

    [Theory]
    [InlineData("https://4ill.ru/report/42", true)]
    [InlineData("https://4ill.ru/php/modules/admin_chat/file.php?id=18", true)]
    [InlineData("https://evil.example/report/42", false)]
    [InlineData("https://4ill.ru@evil.example/report/42", false)]
    [InlineData("javascript:alert(1)", false)]
    [InlineData("https://4ill.ru/report/42\nquit", false)]
    public void ResourceLinksNeverExecuteCommandsOrLeaveTheSite(string url, bool expected) =>
        Assert.Equal(expected, SiteHud.SafeResourceUrl(url));
}
