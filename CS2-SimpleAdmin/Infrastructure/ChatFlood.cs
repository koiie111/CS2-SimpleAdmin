using System.Collections.Frozen;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace CS2_SimpleAdmin.Infrastructure;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
internal sealed record ChatFloodOptions
{
    // An installation without the optional profile keeps the previous chat behaviour.
    public bool Enabled { get; set; }
    public int Allowed { get; set; } = 2;
    public int WindowSeconds { get; set; } = 5;
    public int CooldownSeconds { get; set; } = 10;
    public bool PublicChat { get; set; } = true;
    public bool TeamChat { get; set; } = true;
    public bool SharedChannels { get; set; } = true;
    public bool IgnoreCase { get; set; } = true;
    public bool CollapseWhitespace { get; set; } = true;
    public bool TrimPunctuation { get; set; } = true;
    public bool ConsecutiveOnly { get; set; }
    public bool BlockAllText { get; set; } = true;
    public bool ExtendOnAttempt { get; set; }
    public bool ExemptCommands { get; set; } = true;
    public string[] ExtraCommands { get; set; } = [];
    public ulong[] ExemptSteamIds { get; set; } = [];
    public string[] ExemptPermissions { get; set; } = [];
    public bool Notify { get; set; } = true;
    public bool Remind { get; set; } = true;
    public string Message { get; set; } = " {lightred}[Антифлуд] {default}Подождите ещё {0} сек. перед отправкой сообщения.";

    internal static ChatFloodOptions Parse(string json)
    {
        var o = JsonSerializer.Deserialize(json, ChatFloodJson.Default.ChatFloodOptions)
            ?? throw new InvalidDataException("Пустой профиль антифлуда.");
        if (o.Allowed is < 1 or > 32 || o.WindowSeconds is < 1 or > 60 || o.CooldownSeconds is < 1 or > 300)
            throw new InvalidDataException("Допустимые значения: Allowed 1–32, WindowSeconds 1–60, CooldownSeconds 1–300.");
        if (o.Enabled && !o.PublicChat && !o.TeamChat)
            throw new InvalidDataException("Включите хотя бы один канал чата.");
        if (o.Message is not { Length: > 0 and <= 240 } || !o.Message.Contains("{0}", StringComparison.Ordinal)
            || o.Message.AsSpan().ContainsAny('\r', '\n', '\0'))
            throw new InvalidDataException("Укажите одну строку Message с подстановкой {0}.");
        if (o.ExemptSteamIds is not { Length: <= 4096 } || o.ExemptSteamIds.Contains(0UL)
            || o.ExemptPermissions is not { Length: <= 32 } || o.ExemptPermissions.Any(p => string.IsNullOrWhiteSpace(p) || p[0] != '@')
            || o.ExtraCommands is not { Length: <= 512 } || o.ExtraCommands.Any(c => string.IsNullOrWhiteSpace(c)
                || c.Length > 64 || c.Any(ch => !char.IsAsciiLetterOrDigit(ch) && ch != '_')))
            throw new InvalidDataException("Проверьте исключения, имена команд и права доступа.");
        return o;
    }
}

[JsonSerializable(typeof(ChatFloodOptions))]
internal partial class ChatFloodJson : JsonSerializerContext;

internal readonly record struct FloodDecision(bool Blocked, int NoticeSeconds = 0);

// Owned by the game thread. No timers, frame callbacks, I/O or scanning other players.
internal sealed class ChatFlood
{
    internal const int Capacity = 128;
    private readonly Dictionary<(int Slot, bool Team), History> _players = new();
    public ChatFloodOptions Options { get; private set; } = new();
    internal int ActiveHistories => _players.Count;
    private FrozenSet<ulong> _exempt = FrozenSet<ulong>.Empty;
    private FrozenSet<string> _commands = FrozenSet<string>.Empty;

    public void Apply(ChatFloodOptions options, IEnumerable<string> registered)
    {
        var commands = registered.Concat(options.ExtraCommands).Select(ChatTriggers.StripPrefix)
            .ToFrozenSet(StringComparer.OrdinalIgnoreCase);
        var exempt = options.ExemptSteamIds.ToFrozenSet();
        if (!options.Enabled) Clear();
        else if (Options.SharedChannels != options.SharedChannels)
        {
            // A pause cannot be evaded by switching to the other channel on reload.
            var previous = _players.ToArray();
            Clear();
            foreach (var (key, old) in previous)
            {
                if (old.Until == 0) continue;
                Transfer(key.Slot, false, old);
                if (!options.SharedChannels) Transfer(key.Slot, true, old);
            }
        }
        else
        {
            foreach (var history in _players.Values) history.ClearMessages();
        }
        _commands = commands;
        _exempt = exempt;
        Options = options;
    }

    private void Transfer(int slot, bool team, History old)
    {
        if (!_players.TryGetValue((slot, team), out var prior) || prior.Until < old.Until)
            _players[(slot, team)] = new History(old.SteamId) { Until = old.Until, BlockedKey = old.BlockedKey };
    }

    public void Clear() => _players.Clear();
    public void Forget(int slot)
    {
        _players.Remove((slot, false));
        _players.Remove((slot, true));
    }

    internal bool IsCommand(ReadOnlySpan<char> text, string[] triggers)
    {
        var prefix = 0;
        foreach (var t in triggers)
            if (t.Length > prefix && text.StartsWith(t, StringComparison.Ordinal)) prefix = t.Length;
        if (prefix == 0) return false;
        var name = text[prefix..];
        var end = name.IndexOfAny(" \t\r\n");
        if (end >= 0) name = name[..end];
        if (name.StartsWith("css_", StringComparison.OrdinalIgnoreCase)) name = name[4..];
        return !name.IsEmpty && _commands.Count != 0 && _commands.GetAlternateLookup<ReadOnlySpan<char>>().Contains(name);
    }

    public FloodDecision Check(int slot, ulong steamId, bool team, ReadOnlySpan<char> text, long nowMs, string[] triggers)
    {
        var o = Options;
        if (!o.Enabled || !(team ? o.TeamChat : o.PublicChat) || text.IsWhiteSpace() || _exempt.Contains(steamId)
            || (o.ExemptCommands && IsCommand(text, triggers))) return default;

        var channel = (slot, team && !o.SharedChannels);
        if (!_players.TryGetValue(channel, out var h) || h.SteamId != steamId)
            _players[channel] = h = new History(steamId);
        if (nowMs < h.Until && o.BlockAllText) return h.Reject(o, nowMs, false);

        // CS2 limits the chat line. Keep even malformed input bounded.
        if (text.Length > 1024) text = text[..1024];
        Span<char> buffer = stackalloc char[text.Length];
        var key = Normalize(text, buffer, o);
        if (nowMs < h.Until && key.SequenceEqual(h.BlockedKey)) return h.Reject(o, nowMs, false);
        if (h.Until != 0 && nowMs >= h.Until) h.EndPause();

        h.Expire(nowMs - o.WindowSeconds * 1000L);
        if (o.ConsecutiveOnly && h.Count > 0 && !key.SequenceEqual(h.Last)) h.ClearMessages();
        int hash = string.GetHashCode(key, StringComparison.Ordinal);
        int matches = 0;
        string? existing = null;
        for (int i = 0; i < h.Count; ++i)
        {
            var entry = h.Entries[(h.Head + i) % Capacity];
            if (entry.Hash != hash || !key.SequenceEqual(entry.Text)) continue;
            existing = entry.Text;
            if (++matches < o.Allowed) continue;
            h.ClearMessages();
            h.BlockedKey = existing;
            return h.Reject(o, nowMs, true);
        }
        h.Add(existing ?? key.ToString(), hash, nowMs);
        return default;
    }

    internal static ReadOnlySpan<char> Normalize(ReadOnlySpan<char> text, Span<char> buffer, ChatFloodOptions o)
    {
        int n = 0;
        foreach (var c in text)
        {
            if (o.CollapseWhitespace && char.IsWhiteSpace(c))
            {
                if (n > 0 && buffer[n - 1] != ' ') buffer[n++] = ' ';
                continue;
            }
            buffer[n++] = o.IgnoreCase ? char.ToUpperInvariant(c) : c;
        }
        if (o.CollapseWhitespace && n > 0 && buffer[n - 1] == ' ') --n;
        if (o.TrimPunctuation)
        {
            int end = n;
            while (end > 0 && (char.IsPunctuation(buffer[end - 1]) || (o.CollapseWhitespace && buffer[end - 1] == ' '))) --end;
            if (end > 0) n = end;
        }
        return buffer[..n];
    }

    private sealed class History(ulong steamId)
    {
        internal readonly ulong SteamId = steamId;
        internal readonly (string Text, int Hash, long Time)[] Entries = new (string, int, long)[Capacity];
        internal int Head, Count;
        internal long Until;
        internal string? BlockedKey;
        private int _lastNotice;
        internal string Last => Entries[(Head + Count - 1) % Capacity].Text;

        internal void Expire(long cutoff)
        {
            while (Count > 0 && Entries[Head].Time <= cutoff) Pop();
        }
        private void Pop()
        {
            Entries[Head] = default;
            Head = (Head + 1) % Capacity;
            --Count;
        }
        internal void Add(string key, int hash, long now)
        {
            if (Count == Capacity) Pop();
            Entries[(Head + Count) % Capacity] = (key, hash, now);
            ++Count;
        }
        internal void ClearMessages()
        {
            while (Count != 0) Pop();
        }
        internal void EndPause()
        {
            Until = 0;
            BlockedKey = null;
            _lastNotice = 0;
        }
        internal FloodDecision Reject(ChatFloodOptions o, long now, bool first)
        {
            if (first || o.ExtendOnAttempt) Until = now + o.CooldownSeconds * 1000L;
            var seconds = (int)((Until - now + 999) / 1000);
            if (!o.Notify || (!first && (!o.Remind || _lastNotice == seconds))) return new(true);
            _lastNotice = seconds;
            return new(true, seconds);
        }
    }
}
