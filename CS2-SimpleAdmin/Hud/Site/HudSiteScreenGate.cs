namespace CS2_SimpleAdmin.Hud.Site;

// One action owns a rendered screen. Duplicate/late network input cannot start a second write.
internal sealed class HudSiteScreenGate
{
    private long _version;
    private int _consumed;

    internal void Bind(long version) => _version = version;

    internal bool TryConsume(long currentVersion, bool currentSession) =>
        currentSession && currentVersion == _version && Interlocked.Exchange(ref _consumed, 1) == 0;
}
