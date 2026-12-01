namespace CS2_SimpleAdmin.Hud.Game;

internal static class HudRconText
{
    // OnRconCommand executes CommandInfo.ArgString directly. Preserve the argument tail,
    // rather than quoting that entire tail as one parameter or rebuilding its tokens.
    public static string? Build(string alias, string command)
    {
        if (alias.Length == 0 || alias.Any(c => !char.IsAsciiLetterOrDigit(c) && c != '_'))
            return null;
        if (
            string.IsNullOrWhiteSpace(command)
            || command.Any(c =>
                char.IsControl(c)
                || c == ';'
                || char.GetUnicodeCategory(c)
                    is System.Globalization.UnicodeCategory.LineSeparator
                        or System.Globalization.UnicodeCategory.ParagraphSeparator
            )
        )
            return null;
        var name = command.TrimStart().Split(' ', 2)[0];
        if (
            name.Length == 0
            || name.Any(c => !char.IsAsciiLetterOrDigit(c) && c is not ('_' or '+' or '-'))
        )
            return null;
        var quoted = false;
        for (var i = 0; i < command.Length; i++)
        {
            if (command[i] != '"')
                continue;
            // Avoid discrepancies between engine escape rules and the HUD validator.
            if (i > 0 && command[i - 1] == '\\')
                return null;
            quoted = !quoted;
        }
        if (quoted)
            return null;
        return alias + " " + command;
    }
}
