using CS2_SimpleAdmin.Models;

namespace CS2_SimpleAdmin.Hud.Game;

internal static class HudSanctionText
{
    public static string HistoryType(string type) =>
        string.IsNullOrEmpty(type) ? "Мут · тип не указан" : type;

    public static string Summary(PlayerPenaltyStats stats)
    {
        var parts = new List<string>();
        Add(stats.TotalMutes + stats.TotalGags + stats.TotalSilences + stats.TotalUnspecifiedMutes, "мут", "мута", "мутов");
        Add(stats.TotalBans, "бан", "бана", "банов");
        Add(stats.TotalWarns, "предупреждение", "предупреждения", "предупреждений");
        return string.Join(" · ", parts);
        void Add(long count, string one, string few, string many)
        {
            if (count <= 0)
                return;
            var form =
                count % 100 is >= 11 and <= 14 ? many
                : count % 10 == 1 ? one
                : count % 10 is >= 2 and <= 4 ? few
                : many;
            parts.Add(count + " " + form);
        }
    }
}
