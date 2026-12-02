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
    internal string WeekProgressLabel { get; private set; } = "";
    internal string WeekCaption { get; private set; } = "";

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
        var progressLabel = "";
        var caption = "";
        if (stats.TryGetProperty("motivation", out var motivation))
            summary = Motivation(motivation, out progress, out progressLabel, out caption);
        else if (
            Count(stats, "closed_week", out var closed)
            && Count(stats, "active_count", out var active)
        )
            summary = $"Решений: {closed} · В работе: {active}"; // Compatibility while the companion API is upgraded.
        if (summary != null && (summary != WeekSummary || progress != WeekProgressPercent))
        {
            WeekSummary = summary;
            WeekProgressPercent = progress;
            WeekProgressLabel = progressLabel;
            WeekCaption = caption;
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

    private static string? Motivation(
        JsonElement data,
        out int? progressPercent,
        out string progressLabel,
        out string caption
    )
    {
        progressPercent = null;
        progressLabel = "";
        caption = "";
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
        {
            progressPercent = (int)(Math.Min(week, target) * 100L / target);
            progressLabel = $"{week} / {target}";
        }
        var reward = amount > 0 ? $"Награда +{amount} ₽" : Text(data, "reward_label");
        if (string.IsNullOrWhiteSpace(reward))
            reward = "Награда по решению основателя";
        var quality = "Допуск по качеству неизвестен";
        bool? eligible = null;
        if (data.TryGetProperty("quality", out var gate))
        {
            eligible = Flag(gate, "eligible");
            if (eligible == true)
                quality =
                    "Допуск по качеству: да"
                    + (Text(gate, "score") == "" ? "" : " (QS " + Text(gate, "score") + "%)");
            else if (eligible == false)
                quality =
                    Text(gate, "reason") == "not_enough_reviews"
                        ? $"Допуска нет: проверено {Text(gate, "verified")}/{Text(gate, "min_verified")}"
                        : $"Допуска нет: QS {Text(gate, "score")}% / {Text(gate, "threshold")}%";
        }
        var complete = Flag(data, "completed_all") == true;
        var progress = complete
            ? $"Все цели выполнены ({week}/{target})"
            : $"За неделю {week}/{target} · ещё {remaining}";
        caption = complete ? "Все цели выполнены · " + reward
            : amount > 0 ? $"Следующая награда · {amount} ₽"
            : reward;
        if (eligible != true)
            caption += " · " + quality;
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
