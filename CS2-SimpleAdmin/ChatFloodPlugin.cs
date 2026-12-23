using System.Text.Json;
using CounterStrikeSharp.API.Core;
using CounterStrikeSharp.API.Core.Translations;
using CounterStrikeSharp.API.Modules.Admin;
using CounterStrikeSharp.API.Modules.Commands;
using CS2_SimpleAdmin.Infrastructure;
using Microsoft.Extensions.Logging;

namespace CS2_SimpleAdmin;

public partial class CS2_SimpleAdmin
{
    private readonly ChatFlood _flood = new();
    private string[] _notices = [];
    private int _floodRevision;
    private string _floodStatus = "ожидание профиля";

    private void OnFloodCommand(CCSPlayerController? player, CommandInfo info)
    {
        if (player != null && !AdminManager.PlayerHasPermissions(player, "@css/root"))
        {
            info.ReplyToCommand("Недостаточно прав.");
            return;
        }
        if (info.ArgCount > 1 && info.GetArg(1).Equals("reload", StringComparison.OrdinalIgnoreCase))
            info.ReplyToCommand(QueueFloodProfile(false) ? "Настройки антифлуда загружаются." : "Очередь занята, повторите позже.");
        else
        {
            var o = _flood.Options;
            info.ReplyToCommand($"Антифлуд: {_floodStatus}. Включён: {(o.Enabled ? "да" : "нет")}. " +
                $"Разрешено {o.Allowed} за {o.WindowSeconds} с, пауза {o.CooldownSeconds} с. Историй: {_flood.ActiveHistories}.");
        }
    }

    private bool QueueFloodProfile(bool startup)
    {
        var path = Path.Combine(ModuleDirectory, "antiflood.json");
        var context = Runtime.Context;
        var revision = _floodRevision + 1;
        var accepted = Runtime.Http?.TryEnqueue("chat-flood-profile", async token =>
        {
            ChatFloodOptions? candidate = null;
            string? error = null;
            try
            {
                if (new FileInfo(path).Length > 128 * 1024) throw new InvalidDataException("Профиль больше 128 КиБ.");
                candidate = ChatFloodOptions.Parse(await File.ReadAllTextAsync(path, token).ConfigureAwait(false));
            }
            catch (FileNotFoundException) when (startup) { candidate = new(); }
            catch (InvalidDataException ex) { error = ex.Message; }
            catch (JsonException ex) { error = $"Ошибка JSON, строка {ex.LineNumber + 1}, поле {ex.Path}."; }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                error = "Не удалось прочитать antiflood.json.";
            }
            var notices = candidate is { Enabled: true, Notify: true } ? PrepareNotices(candidate.Message) : [];
            await context.PostAsync(() =>
            {
                if (revision != _floodRevision) return;
                if (candidate == null)
                {
                    _floodStatus = $"настройки отклонены ({error})";
                    Logger.LogWarning("Антифлуд: {Reason}", _floodStatus);
                    return;
                }
                _flood.Apply(candidate, RegisteredChatCommands());
                _notices = notices;
                _floodStatus = "профиль применён";
                Logger.LogInformation("Антифлуд: профиль применён. Включён: {Enabled}", candidate.Enabled);
            }).ConfigureAwait(false);
        }) == true;
        if (accepted)
        {
            _floodRevision = revision;
            _floodStatus = "загрузка";
        }
        else Logger.LogWarning("Антифлуд: очередь загрузки настроек занята.");
        return accepted;
    }

    private static string[] PrepareNotices(string message)
    {
        // A shorter cooldown on reload must not truncate an already active pause.
        var template = message.ReplaceColorTags();
        var notices = new string[301];
        for (int i = 1; i < notices.Length; ++i)
            notices[i] = template.Replace("{0}", i.ToString(System.Globalization.CultureInfo.InvariantCulture));
        return notices;
    }

    // Snapshot once after registration or on explicit reload, never enumerate plugins in a chat callback.
    private static IEnumerable<string> RegisteredChatCommands()
    {
        var manager = Helper.GetPluginManager();
        if (manager == null) yield break;
        foreach (var context in manager.GetLoadedPlugins())
        {
            if (context.State != CounterStrikeSharp.API.Core.Plugin.PluginState.Loaded || context.Plugin is not BasePlugin plugin) continue;
            foreach (var command in plugin.CommandDefinitions)
                if (command.ExecutableBy != CommandUsage.SERVER_ONLY && !string.IsNullOrEmpty(command.Name))
                    yield return command.Name;
        }
    }

    private bool RejectFlood(CCSPlayerController player, CommandInfo info, string command, string first)
    {
        var options = _flood.Options;
        if (!options.Enabled || !ChatGate.IsSayCommand(command) || info.CallingContext == CommandCallingContext.Chat || player.IsHLTV)
            return false;
        long start = LatencyHistogram.Now();
        try
        {
            foreach (var permission in options.ExemptPermissions)
                if (AdminManager.PlayerHasPermissions(player, permission)) return false;
            var text = info.ArgCount > 2 ? info.ArgString : first;
            var result = _flood.Check(player.Slot, player.SteamID, command.Equals("say_team", StringComparison.OrdinalIgnoreCase),
                text, Environment.TickCount64, ChatTriggers.Current);
            if (result.NoticeSeconds > 0) player.PrintToChat(_notices[result.NoticeSeconds]);
            return result.Blocked;
        }
        finally { PluginMetrics.ChatFloodCheck.RecordSince(start); }
    }
}
