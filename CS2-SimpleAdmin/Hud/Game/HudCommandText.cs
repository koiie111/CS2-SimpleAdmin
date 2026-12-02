namespace CS2_SimpleAdmin.Hud.Game;

internal static class HudCommandText
{
    public static string? Build(string alias, params string[] args)
    {
        if (alias.Length == 0 || alias.Any(c => !char.IsAsciiLetterOrDigit(c) && c != '_'))
            return null;
        if (args.Any(a => a.Any(c => char.IsControl(c) || c is '"' or ';' or '\\')))
            return null;
        return alias + " " + string.Join(" ", args.Select(a => "\"" + a + "\""));
    }
}
