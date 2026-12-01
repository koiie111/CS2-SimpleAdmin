namespace CS2_SimpleAdmin.Hud.Site;

// The live reference worker and tests share this clock-driven scheduling state.
internal sealed class HudSiteSchedule(Func<DateTimeOffset>? clock = null)
{
    private readonly Func<DateTimeOffset> _clock = clock ?? (() => DateTimeOffset.UtcNow);
    private DateTimeOffset _rulesAt;
    private readonly Dictionary<long, DateTimeOffset> _actors = [];

    internal (bool Rules, long[] Actors) Plan(IEnumerable<long> authorizedSessions)
    {
        var ids = authorizedSessions.ToHashSet();
        foreach (var id in _actors.Keys.Where(id => !ids.Contains(id)).ToArray())
            _actors.Remove(id);
        foreach (var id in ids)
            _actors.TryAdd(id, default);
        if (ids.Count == 0)
            return (false, []);
        var now = _clock();
        var rules = now >= _rulesAt;
        if (rules)
            _rulesAt = now.AddMinutes(5);
        var due = _actors.Where(pair => now >= pair.Value).Select(pair => pair.Key).ToArray();
        foreach (var id in due)
            _actors[id] = now.AddMinutes(1);
        return (rules, due);
    }
}
