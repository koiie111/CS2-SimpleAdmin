using System.Text.Json;

namespace CS2_SimpleAdmin.Hud.Site;

// Applied by the actual HTTP workers. Returns true only for new displayable data.
internal sealed class HudSiteHomeData
{
    internal int Available { get; private set; } = -1;
    internal int Unread { get; private set; }
    internal int ChatUnread { get; private set; }
    internal string WeekSummary { get; private set; } = "";
    internal int? WeekProgressPercent { get; private set; }

    private static bool Count(JsonElement data, string key, out int result)
    {
        result = 0;
        return data.ValueKind == JsonValueKind.Object
            && data.TryGetProperty(key, out var value)
            && int.TryParse(value.ToString(), out result)
            && result >= 0;
    }

    internal bool ApplyStats(JsonElement data)
    {
        if (
            data.ValueKind != JsonValueKind.Object
            || !data.TryGetProperty("stats", out var stats)
            || stats.ValueKind != JsonValueKind.Object
        )
            return false;
        var changed = false;
        if (Count(stats, "available", out var available) && available != Available)
        {
            Available = available;
            changed = true;
        }
        string? summary = null;
        int? progress = null;
        if (stats.TryGetProperty("motivation", out var motivation))
            summary = Motivation(motivation, out progress);
        else if (
            Count(stats, "closed_week", out var closed)
            && Count(stats, "active_count", out var active)
        )
            summary = $"Решений: {closed} · В работе: {active}"; // Compatibility while the companion API is upgraded.
        if (summary != null && (summary != WeekSummary || progress != WeekProgressPercent))
        {
            WeekSummary = summary;
            WeekProgressPercent = progress;
            changed = true;
        }
        return changed;
    }

    private static bool? Flag(JsonElement data, string key) =>
        data.ValueKind == JsonValueKind.Object
        && data.TryGetProperty(key, out var value)
        && value.ValueKind is JsonValueKind.True or JsonValueKind.False
            ? value.GetBoolean()
            : null;

    private static string Text(JsonElement data, string key) =>
        data.ValueKind == JsonValueKind.Object && data.TryGetProperty(key, out var value)
            ? value.ToString()
            : "";

    private static string? Motivation(JsonElement data, out int? progressPercent)
    {
        progressPercent = null;
        if (Flag(data, "enabled") == false)
            return "Недельные цели отключены";
        if (Flag(data, "has_goals") == false)
            return "Цели недели не настроены";
        if (
            Flag(data, "enabled") != true
            || Flag(data, "has_goals") != true
            || !Count(data, "week", out var week)
            || !Count(data, "target", out var target)
            || !Count(data, "remaining", out var remaining)
            || !Count(data, "reward_amount", out var amount)
            || Flag(data, "completed_all") == null
        )
            return null;
        if (target > 0)
            progressPercent = (int)(Math.Min(week, target) * 100L / target);
        var reward = amount > 0 ? $"Награда +{amount} ₽" : Text(data, "reward_label");
        if (string.IsNullOrWhiteSpace(reward))
            reward = "Награда по решению основателя";
        var quality = "Допуск по качеству неизвестен";
        if (data.TryGetProperty("quality", out var gate))
        {
            if (Flag(gate, "eligible") == true)
                quality =
                    "Допуск по качеству: да"
                    + (Text(gate, "score") == "" ? "" : " (QS " + Text(gate, "score") + "%)");
            else if (Flag(gate, "eligible") == false)
                quality =
                    Text(gate, "reason") == "not_enough_reviews"
                        ? $"Допуска нет: проверено {Text(gate, "verified")}/{Text(gate, "min_verified")}"
                        : $"Допуска нет: QS {Text(gate, "score")}% / {Text(gate, "threshold")}%";
        }
        var progress =
            Flag(data, "completed_all") == true
                ? $"Все цели выполнены ({week}/{target})"
                : $"За неделю {week}/{target} · ещё {remaining}";
        return progress + " · " + reward + " · " + quality;
    }

    internal bool ApplyNotifications(JsonElement data)
    {
        var changed = false;
        if (Count(data, "unread", out var unread) && Unread != unread)
        {
            Unread = unread;
            changed = true;
        }
        if (Count(data, "chat_unread", out var chat) && ChatUnread != chat)
        {
            ChatUnread = chat;
            changed = true;
        }
        return changed;
    }
}
