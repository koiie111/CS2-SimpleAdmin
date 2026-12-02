namespace CS2_SimpleAdmin.Hud.Game;

internal sealed record HudAction(
    string Key,
    string Section,
    string Label,
    string Permission,
    string Example
)
{
    public bool Target => Section is "player" or "move" or "effect" or "release" or "detail";
    public bool Curator =>
        Section is "release" or "server" or "effect" or "expert" or "admin"
        || Key is "adminvoice" or "customround";
}

internal static class HudActions
{
    public static readonly HudAction[] All =
    [
        new("silence", "player", "Замутить", "@css/chat", "\"Nord\" 60 \"2.8 · Реклама или спам\""),
        new("warn", "player", "Предупредить", "@css/kick", "\"Nord\" 60 \"3.6 · Грифинг\""),
        new("kick", "player", "Кикнуть", "@css/kick", "\"Nord\" \"3.6 · Грифинг\""),
        new("ban", "player", "Забанить", "@css/ban", "\"Nord\" 60 \"3.6 · Грифинг\""),
        new("unwarn", "release", "Снять предупреждение", "@css/kick", "\"Nord\""),
        new("unban", "release", "Снять бан", "@css/unban", "76561198101000004 \"После проверки\""),
        new(
            "unsilence",
            "release",
            "Снять мут",
            "@css/chat",
            "76561198101000004 \"После проверки\""
        ),
        new("addban", "offline", "Забанить", "@css/ban", "76561198101000004 60 \"3.6 · Грифинг\""),
        new(
            "addsilence",
            "offline",
            "Замутить",
            "@css/chat",
            "76561198101000004 60 \"2.8 · Реклама или спам\""
        ),
        new("team", "move", "Сменить команду", "@css/kick", "\"Nord\" ct"),
        new("slap", "move", "Ударить", "@css/slay", "\"Nord\" 5"),
        new("slay", "move", "Убить в раунде", "@css/slay", "\"Nord\""),
        new("rename", "move", "Изменить ник", "@css/kick", "\"Nord\" \"Новый ник\""),
        new("prename", "move", "Закрепить ник", "@css/ban", "\"Nord\" \"Новый ник\""),
        new("tp", "move", "Перейти к игроку", "@css/kick", "\"Nord\""),
        new("bring", "move", "Перенести к себе", "@css/kick", "\"Nord\""),
        new("history", "detail", "История наказаний", "@css/kick", "\"Nord\" bans 1"),
        new("warns", "detail", "Предупреждения игрока", "@css/kick", "\"Nord\""),
        new("penalties", "detail", "Активные наказания", "", ""),
        new("who", "detail", "Сведения об игроке", "@css/generic", "\"Nord\""),
        new("admin", "entry", "Панель администратора", "@css/generic", ""),
        new("players", "entry", "Игроки", "@css/generic", ""),
        new("disconnected", "entry", "Недавно вышли", "@css/kick", ""),
        new("map", "server", "Сменить карту", "@css/changemap", "de_mirage"),
        new("wsmap", "server", "Карта из Workshop", "@css/changemap", "3070244462"),
        new("rr", "server", "Перезапустить матч", "@css/generic", ""),
        new(
            "vote",
            "server",
            "Начать голосование",
            "@css/generic",
            "\"Продлим карту?\" \"Да\" \"Нет\""
        ),
        new("pluginsmanager", "server", "Управлять плагинами", "@css/root", ""),
        new("reloadbans", "server", "Обновить список банов", "@css/root", ""),
        new("cvar", "expert", "Изменить переменную", "@css/cvar", "mp_freezetime 15"),
        new("rcon", "expert", "Выполнить команду RCON", "@css/rcon", "status"),
        new("asay", "reference", "Написать игровым админам", "@css/chat", "\"Проверка связи\""),
        new("cssay", "reference", "Сообщение без префикса", "@css/chat", "\"Проверка связи\""),
        new("say", "chat", "Объявление в чат", "@css/chat", "\"Проверка связи\""),
        new("psay", "move", "Личное сообщение", "@css/chat", "\"Nord\" \"Проверка связи\""),
        new("csay", "chat", "Объявление по центру", "@css/chat", "\"Проверка связи\""),
        new("hsay", "chat", "Объявление в HUD", "@css/chat", "\"Проверка связи\""),
        new("adminvoice", "chat", "Настроить слышимость", "@css/chat", ""),
        new("hide", "reference", "Переключить скрытый режим", "@css/kick", ""),
        new("hidecomms", "reference", "Уведомления о наказаниях", "@css/kick", ""),
        new(
            "addadmin",
            "admin",
            "Назначить администратора",
            "@css/root",
            "76561198101000004 \"Nord\" @css/generic 0 60"
        ),
        new("deladmin", "admin", "Снять администратора", "@css/root", "76561198101000004"),
        new("addgroup", "admin", "Создать группу", "@css/root", "#css/helpers @css/generic 0"),
        new("delgroup", "admin", "Удалить группу", "@css/root", "#css/helpers"),
        new("reloadadmins", "admin", "Обновить права", "@css/root", ""),
        new("adminhelp", "entry", "Справка по командам", "@css/generic", ""),
        new("noclip", "effect", "Полёт", "@css/cheats", "\"Nord\""),
        new("god", "effect", "Бессмертие", "@css/cheats", "\"Nord\""),
        new("freeze", "effect", "Заморозить", "@css/slay", "\"Nord\" 10"),
        new("unfreeze", "effect", "Разморозить", "@css/slay", "\"Nord\""),
        new("give", "effect", "Выдать оружие", "@css/cheats", "\"Nord\" AK47"),
        new("strip", "effect", "Убрать оружие", "@css/slay", "\"Nord\""),
        new("hp", "effect", "Задать здоровье", "@css/slay", "\"Nord\" 100"),
        new("speed", "effect", "Изменить скорость", "@css/slay", "\"Nord\" 1.2"),
        new("gravity", "effect", "Изменить гравитацию", "@css/slay", "\"Nord\" 0.5"),
        new("money", "effect", "Выдать деньги", "@css/slay", "\"Nord\" 1000"),
        new("resize", "effect", "Изменить размер", "@css/slay", "\"Nord\" 0.8"),
        new("customround", "entry", "Предложить раунд", "@fun/customround", "moon"),
        new("roundvote", "entry", "Проголосовать", "voter", "да"),
    ];
}
