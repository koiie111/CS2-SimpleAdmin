# Покрытие интерфейса

Экраны [игрового плагина](../../CS2-SimpleAdmin/Hud), [нативный рендерер](../../Modules/CS2-SimpleAdmin_Panorama), [ресурсы и совместимость](PANORAMA.md), [проверенные сценарии и открытые пункты приёмки](NATIVE_QA.md).

База включает PR №4, №5 и №6. Право в таблице штатное. При наличии override применяется право зарегистрированной команды. Алиасы открывают одно действие. Изменения подтверждаются перед записью. Демонстрационные результаты живут только до перезагрузки HTML.

|Команда / алиасы|Экран и действие|Право|Цель и параметры обработчика|Подтверждение / результат|Источник|
|---|---|---|---|---|---|
|css_silence|Карточка игрока · Замутить|@css/chat|&lt;#userid or name&gt; [time in minutes/0 perm] [reason]|подтвердить · Мут выдан|[basecomms.cs / OnSilenceCommand](../../CS2-SimpleAdmin/Commands/basecomms.cs#L623)|
|css_warn|Карточка игрока · Предупредить|@css/kick|&lt;#userid or name&gt; [time in minutes/0 perm] [reason]|подтвердить · Предупреждение выдано|[basebans.cs / OnWarnCommand](../../CS2-SimpleAdmin/Commands/basebans.cs#L374)|
|css_kick|Карточка игрока · Кикнуть|@css/kick|&lt;#userid or name&gt; [reason]|подтвердить · Игрок отключён|[basecommands.cs / OnKickCommand](../../CS2-SimpleAdmin/Commands/basecommands.cs#L1238)|
|css_ban|Карточка игрока · Забанить|@css/ban|&lt;#userid or name&gt; [time in minutes/0 perm] [reason]|подтвердить · Бан выдан|[basebans.cs / OnBanCommand](../../CS2-SimpleAdmin/Commands/basebans.cs#L23)|
|css_unwarn|Снять ограничение · Снять предупреждение|@css/kick|&lt;steamid or name&gt;|подтвердить · Предупреждение снято|[basebans.cs / OnUnwarnCommand](../../CS2-SimpleAdmin/Commands/basebans.cs#L575)|
|css_unban|Снять ограничение · Снять бан|@css/unban|&lt;steamid or name&gt; [reason]|подтвердить · Бан снят|[basebans.cs / OnUnbanCommand](../../CS2-SimpleAdmin/Commands/basebans.cs#L346)|
|css_unsilence|Снять ограничение · Снять мут|@css/chat|&lt;steamid or name&gt; [reason]|подтвердить · Голос и чат доступны|[basecomms.cs / OnUnsilenceCommand](../../CS2-SimpleAdmin/Commands/basecomms.cs#L859)|
|css_addban|По SteamID / недавно вышли · Забанить|@css/ban|&lt;steamid&gt; [time in minutes/0 perm] [reason]|подтвердить · Бан выдан|[basebans.cs / OnAddBanCommand](../../CS2-SimpleAdmin/Commands/basebans.cs#L197)|
|css_addsilence|По SteamID / недавно вышли · Замутить|@css/chat|&lt;steamid&gt; [time in minutes/0 perm] [reason]|подтвердить · Мут выдан|[basecomms.cs / OnAddSilenceCommand](../../CS2-SimpleAdmin/Commands/basecomms.cs#L737)|
|css_team|Действия с игроком · Сменить команду|@css/kick|&lt;#userid or name&gt; [&lt;ct/tt/spec&gt;] [-k]|подтвердить · Команда изменена|[playercommands.cs / OnTeamCommand](../../CS2-SimpleAdmin/Commands/playercommands.cs#L151)|
|css_slap|Действия с игроком · Ударить|@css/slay|&lt;#userid or name&gt; [damage]|подтвердить · Удар нанесён|[playercommands.cs / OnSlapCommand](../../CS2-SimpleAdmin/Commands/playercommands.cs#L80)|
|css_slay|Действия с игроком · Убить в раунде|@css/slay|&lt;#userid or name&gt;|подтвердить · Игрок выбыл из раунда|[playercommands.cs / OnSlayCommand](../../CS2-SimpleAdmin/Commands/playercommands.cs#L22)|
|css_rename|Действия с игроком · Изменить ник|@css/kick|&lt;#userid or name&gt; &lt;new name&gt;|подтвердить · Ник изменён|[playercommands.cs / OnRenameCommand](../../CS2-SimpleAdmin/Commands/playercommands.cs#L261)|
|css_prename|Действия с игроком · Закрепить ник|@css/ban|&lt;#userid or name&gt; &lt;new name&gt;|подтвердить · Ник закреплён|[playercommands.cs / OnPrenameCommand](../../CS2-SimpleAdmin/Commands/playercommands.cs#L310)|
|css_tp, css_tpto, css_goto|Действия с игроком · Перейти к игроку|@css/kick|&lt;#userid or name&gt; [#userid or name]|подтвердить · Вы перемещены к игроку|[playercommands.cs / OnGotoCommand](../../CS2-SimpleAdmin/Commands/playercommands.cs#L369)|
|css_bring, css_tphere|Действия с игроком · Перенести к себе|@css/kick|&lt;#destination or name&gt; [#userid or name...]|подтвердить · Игрок перемещён к вам|[playercommands.cs / OnBringCommand](../../CS2-SimpleAdmin/Commands/playercommands.cs#L465)|
|css_history, css_penaltyhistory|Карточка / сведения · История наказаний|@css/kick|&lt;#userid or name or steamid64&gt; [bans&#124;gags&#124;mutes&#124;silences&#124;warns] [page]|выбрать · Список записей|[basecommands.cs / OnHistoryCommand](../../CS2-SimpleAdmin/Commands/basecommands.cs#L1009)|
|css_warns|Карточка / сведения · Предупреждения игрока|@css/kick|&lt;#userid or name&gt;|выбрать · Действующие предупреждения|[basecommands.cs / OnWarnsCommand](../../CS2-SimpleAdmin/Commands/basecommands.cs#L915)|
|css_penalties, css_mypenalties, css_comms|Карточка / сведения · Активные наказания|свои; чужие @css/kick|[#userid or name]|выбрать · Действующие ограничения|[basecommands.cs / OnPenaltiesCommand](../../CS2-SimpleAdmin/Commands/basecommands.cs#L36)|
|css_who|Карточка / сведения · Сведения об игроке|@css/generic|&lt;#userid or name&gt;|выбрать · SteamID и права|[basecommands.cs / OnWhoCommand](../../CS2-SimpleAdmin/Commands/basecommands.cs#L720)|
|css_admin|Входы и навигация · Панель администратора|@css/generic|текущий сервер / зритель|выбрать · Главное меню|[basecommands.cs / OnAdminCommand](../../CS2-SimpleAdmin/Commands/basecommands.cs#L230)|
|css_players|Входы и навигация · Игроки|@css/generic|текущий сервер / зритель|выбрать · Список онлайн|[basecommands.cs / OnPlayersCommand](../../CS2-SimpleAdmin/Commands/basecommands.cs#L1154)|
|css_disconnected, css_last|Входы и навигация · Недавно вышли|@css/kick|текущий сервер / зритель|выбрать · Список вышедших|[basecommands.cs / OnDisconnectedCommand](../../CS2-SimpleAdmin/Commands/basecommands.cs#L788)|
|css_map, css_changemap|Сервер · Сменить карту|@css/changemap|&lt;mapname&gt;|подтвердить · Карта изменена|[basecommands.cs / OnMapCommand](../../CS2-SimpleAdmin/Commands/basecommands.cs#L1330)|
|css_wsmap, css_changewsmap, css_workshop|Сервер · Карта из Workshop|@css/changemap|&lt;name or id&gt;|подтвердить · Карта Workshop выбрана|[basecommands.cs / OnWorkshopMapCommand](../../CS2-SimpleAdmin/Commands/basecommands.cs#L1398)|
|css_rr, css_rg, css_restart, css_restartgame|Сервер · Перезапустить матч|@css/generic|текущий сервер / зритель|подтвердить · Матч перезапущен|[basecommands.cs / OnRestartCommand](../../CS2-SimpleAdmin/Commands/basecommands.cs#L1493)|
|css_vote|Сервер · Начать голосование|@css/generic|&lt;question&gt; [... options ...]|подтвердить · Голосование открыто|[basevotes.cs / OnVoteCommand](../../CS2-SimpleAdmin/Commands/basevotes.cs#L20)|
|css_pluginsmanager, css_pluginmanager|Сервер · Управлять плагинами|@css/root|текущий сервер / зритель|подтвердить · Состояние плагина обновлено|[basecommands.cs / OnPluginManagerCommand](../../CS2-SimpleAdmin/Commands/basecommands.cs#L1505)|
|css_reloadbans|Сервер · Обновить список банов|@css/root|текущий сервер / зритель|подтвердить · Список банов обновлён|[basecommands.cs / OnRelBans](../../CS2-SimpleAdmin/Commands/basecommands.cs#L552)|
|css_cvar|Сервер / служебные команды · Изменить переменную|@css/cvar|&lt;cvar&gt; &lt;value&gt;|подтвердить · Переменная изменена|[basecommands.cs / OnCvarCommand](../../CS2-SimpleAdmin/Commands/basecommands.cs#L1446)|
|css_rcon|Сервер / служебные команды · Выполнить команду RCON|@css/rcon|&lt;command&gt;|подтвердить · Команда выполнена|[basecommands.cs / OnRconCommand](../../CS2-SimpleAdmin/Commands/basecommands.cs#L1477)|
|css_asay|Справка · Написать игровым админам|@css/chat|&lt;message&gt;|Пример синтаксиса|[basechat.cs / OnAdminToAdminSayCommand](../../CS2-SimpleAdmin/Commands/basechat.cs#L23)|
|css_cssay|Справка · Сообщение без префикса|@css/chat|&lt;message&gt;|Пример синтаксиса|[basechat.cs / OnAdminCustomSayCommand](../../CS2-SimpleAdmin/Commands/basechat.cs#L50)|
|css_say|Сервер / связь · Объявление в чат|@css/chat|&lt;message&gt;|подтвердить · Объявление отправлено|[basechat.cs / OnAdminSayCommand](../../CS2-SimpleAdmin/Commands/basechat.cs#L75)|
|css_psay|Действия с игроком · Личное сообщение|@css/chat|&lt;#userid or name&gt; &lt;message&gt;|подтвердить · Сообщение отправлено игроку|[basechat.cs / OnAdminPrivateSayCommand](../../CS2-SimpleAdmin/Commands/basechat.cs#L104)|
|css_csay|Сервер / связь · Объявление по центру|@css/chat|&lt;message&gt;|подтвердить · Объявление отправлено по центру|[basechat.cs / OnAdminCenterSayCommand](../../CS2-SimpleAdmin/Commands/basechat.cs#L138)|
|css_hsay|Сервер / связь · Объявление в HUD|@css/chat|&lt;message&gt;|подтвердить · Объявление появилось в HUD|[basechat.cs / OnAdminHudSayCommand](../../CS2-SimpleAdmin/Commands/basechat.cs#L157)|
|css_adminvoice, css_listenall|Сервер / связь · Настроить слышимость|@css/chat|текущий сервер / зритель|подтвердить · Слышимость изменена|[basecommands.cs / OnAdminVoiceCommand](../../CS2-SimpleAdmin/Commands/basecommands.cs#L185)|
|css_hide, css_stealth|Справка · Переключить скрытый режим|@css/kick|текущий сервер / зритель|Пример синтаксиса|[basecommands.cs / OnHideCommand](../../CS2-SimpleAdmin/Commands/basecommands.cs#L607)|
|css_hidecomms|Справка · Уведомления о наказаниях|@css/kick|текущий сервер / зритель|Пример синтаксиса|[basecommands.cs / OnHideCommsCommand](../../CS2-SimpleAdmin/Commands/basecommands.cs#L696)|
|css_addadmin|Администраторы · Назначить администратора|@css/root|&lt;steamid&gt; &lt;name&gt; &lt;flags/groups&gt; &lt;immunity&gt; &lt;duration&gt;|подтвердить · Права выданы|[basecommands.cs / OnAddAdminCommand](../../CS2-SimpleAdmin/Commands/basecommands.cs#L282)|
|css_deladmin|Администраторы · Снять администратора|@css/root|&lt;steamid&gt;|подтвердить · Права сняты|[basecommands.cs / OnDelAdminCommand](../../CS2-SimpleAdmin/Commands/basecommands.cs#L352)|
|css_addgroup|Администраторы · Создать группу|@css/root|&lt;group_name&gt; &lt;flags&gt; &lt;immunity&gt;|подтвердить · Группа создана|[basecommands.cs / OnAddGroup](../../CS2-SimpleAdmin/Commands/basecommands.cs#L411)|
|css_delgroup|Администраторы · Удалить группу|@css/root|&lt;group_name&gt;|подтвердить · Группа удалена|[basecommands.cs / OnDelGroupCommand](../../CS2-SimpleAdmin/Commands/basecommands.cs#L470)|
|css_reloadadmins|Администраторы · Обновить права|@css/root|текущий сервер / зритель|подтвердить · Права обновлены|[basecommands.cs / OnRelAdminCommand](../../CS2-SimpleAdmin/Commands/basecommands.cs#L519)|
|css_adminhelp|Входы и навигация · Справка по командам|@css/generic|текущий сервер / зритель|выбрать · Доступные команды|[basecommands.cs / OnAdminHelpCommand](../../CS2-SimpleAdmin/Commands/basecommands.cs#L245)|
|css_noclip|Развлечения / игрок · Полёт|@css/cheats|&lt;#userid or name&gt;|подтвердить · Полёт переключён|[Commands.cs / OnNoclipCommand](../../Modules/CS2-SimpleAdmin_FunCommands/CS2-SimpleAdmin_FunCommands/Commands.cs#L17)|
|css_god|Развлечения / игрок · Бессмертие|@css/cheats|&lt;#userid or name&gt;|подтвердить · Бессмертие переключено|[Commands.cs / OnGodCommand](../../Modules/CS2-SimpleAdmin_FunCommands/CS2-SimpleAdmin_FunCommands/Commands.cs#L32)|
|css_freeze|Развлечения / игрок · Заморозить|@css/slay|&lt;#userid or name&gt; [duration]|подтвердить · Игрок заморожен|[Commands.cs / OnFreezeCommand](../../Modules/CS2-SimpleAdmin_FunCommands/CS2-SimpleAdmin_FunCommands/Commands.cs#L47)|
|css_unfreeze|Развлечения / игрок · Разморозить|@css/slay|&lt;#userid or name&gt;|подтвердить · Игрок разморожен|[Commands.cs / OnUnfreezeCommand](../../Modules/CS2-SimpleAdmin_FunCommands/CS2-SimpleAdmin_FunCommands/Commands.cs#L63)|
|css_give|Развлечения / игрок · Выдать оружие|@css/cheats|&lt;#userid or name&gt; &lt;weapon&gt;|подтвердить · Оружие выдано|[Commands.cs / OnGiveWeaponCommand](../../Modules/CS2-SimpleAdmin_FunCommands/CS2-SimpleAdmin_FunCommands/Commands.cs#L78)|
|css_strip|Развлечения / игрок · Убрать оружие|@css/slay|&lt;#userid or name&gt;|подтвердить · Оружие убрано|[Commands.cs / OnStripWeaponsCommand](../../Modules/CS2-SimpleAdmin_FunCommands/CS2-SimpleAdmin_FunCommands/Commands.cs#L99)|
|css_hp|Развлечения / игрок · Задать здоровье|@css/slay|&lt;#userid or name&gt; &lt;hp&gt;|подтвердить · Здоровье изменено|[Commands.cs / OnSetHpCommand](../../Modules/CS2-SimpleAdmin_FunCommands/CS2-SimpleAdmin_FunCommands/Commands.cs#L116)|
|css_speed|Развлечения / игрок · Изменить скорость|@css/slay|&lt;#userid or name&gt; &lt;speed&gt;|подтвердить · Скорость изменена|[Commands.cs / OnSetSpeedCommand](../../Modules/CS2-SimpleAdmin_FunCommands/CS2-SimpleAdmin_FunCommands/Commands.cs#L136)|
|css_gravity|Развлечения / игрок · Изменить гравитацию|@css/slay|&lt;#userid or name&gt; &lt;gravity&gt;|подтвердить · Гравитация изменена|[Commands.cs / OnSetGravityCommand](../../Modules/CS2-SimpleAdmin_FunCommands/CS2-SimpleAdmin_FunCommands/Commands.cs#L157)|
|css_money|Развлечения / игрок · Выдать деньги|@css/slay|&lt;#userid or name&gt; &lt;money&gt;|подтвердить · Сумма изменена|[Commands.cs / OnSetMoneyCommand](../../Modules/CS2-SimpleAdmin_FunCommands/CS2-SimpleAdmin_FunCommands/Commands.cs#L178)|
|css_resize, css_size|Развлечения / игрок · Изменить размер|@css/slay|&lt;#userid or name&gt; &lt;size&gt;|подтвердить · Размер изменён|[Commands.cs / OnSetResizeCommand](../../Modules/CS2-SimpleAdmin_FunCommands/CS2-SimpleAdmin_FunCommands/Commands.cs#L198)|
|css_customround|Входы и навигация · Предложить раунд|@fun/customround|текущий сервер / зритель|подтвердить · Предложение открыто|[CustomRounds.cs / OnCustomRound](../../Modules/CS2-SimpleAdmin_FunCommands/CS2-SimpleAdmin_FunCommands/CustomRounds/CustomRounds.cs#L59)|
|css_roundvote|Входы и навигация · Проголосовать|voter|текущий сервер / зритель|выбрать · Голос принят|[CustomRounds.cs / OnCustomRoundVote](../../Modules/CS2-SimpleAdmin_FunCommands/CS2-SimpleAdmin_FunCommands/CustomRounds/CustomRounds.cs#L103)|

## Конфигурация и модули

|Вход|Данные и право|Путь и результат|
|---|---|---|
|MenuConfigs / BasicMenu|Durations, BanReasons, KickReasons, WarnReasons, MuteReasons, флаги, иммунитет, лимиты|Карточка → ограничение → срок и причина → подтверждение с целью. Шкала 4ill в минутах — 60, 1440, 10080, 43200, 0. Для отдельных оснований выбор ограничен пунктом правил. Штатный лимит бана без права постоянного бана — 7 дней.|
|Commands.json / CommandCatalog.DefaultAliases|Алиасы одного ключа; override проверяется для команды|Один путь на каноническое действие. В сценарии «Переопределённые права» обычный администратор теряет silence. Ограничения должности применяются дополнительно к флагам.|
|CustomServerCommands|DisplayName, Flag, Command, ExecuteOnClient|Сервер → Команды сервера → Разминка → подтвердить. Это демонстрационная серверная запись с правом generic.|
|FunCommands / CustomRoundOptions|15 стандартных пресетов, словарь именованных настроек, право @fun/customround|Предложение с последствиями для оружия. Бюллетень доступен игроку команды. Порог — больше половины, один голос на игрока. Сценарий «Без FunCommands» скрывает раздел.|
|ExampleModule / RegisterMenuCategory, RegisterMenu|Категория example, фабрики simple_action, player_selection, nested_menu, test_command; последняя использует override css_test|Сценарий «Внешний модуль» добавляет категорию. Показ данных, выбор игрока, вложенный выбор суммы и тестовая команда. Кредиты — объявление из примера.|
|ExampleModule / ConsoleCommand|css_kickme, css_serveraddress, css_getmyinfo, css_testaddban|Диагностические команды примера доступны из консоли при установленном модуле. В меню отображаются зарегистрированные фабрики.|
|StealthModule, RedisInform, AntiDLL и BanSound|События ядра и конфигурация соответствующего модуля|Отдельных зарегистрированных экранов администратора в проверенной базе нет. Скрытый режим открывается через css_hide.|
|Диагностика ядра / css_sa_perf [reset]|OnPerfCommand, счётчики производительности и очередь GameDispatcher|Штатный вызов из консоли сервера; сохраняется для A/B. Отдельная кнопка в игровом меню не требуется.|
|Входы игрока|css_penalties для своих наказаний, css_roundvote и текстовые варианты «да / нет»|Команды игры сохраняются. В макете роль игрока показывает публичный бюллетень. После предложения можно сменить роль и увидеть выбранный пресет.|

## Операции 4ill

Пути приведены относительно репозитория сайта. В обзоре права и данные моделируются локально. При переносе сайт будет определять доступ, обязательные поля, действующие исходы и адреса страниц для конкретного пользователя.

|Экран / действие|Источник сайта|Доступ, цель и параметры|Подтверждение и результат|
|---|---|---|---|
|Репорты / очередь|AdminDashboard::getData, getQueueOptions|Уровень от 2, CS2, текущий сервер, допускаемые к работе репорты|Открыть список, счётчик ожидающих|
|Взять следующий / взять в работу|AdminDashboard::take, Reports::accept|Право на проверку, доступная очередь или выбранный ID|Одна кнопка назначает проверку. При гонке побеждает первый|
|Мои проверки / карточка|reports/view.php, AdminReportProgress|Текущий администратор и ID репорта|Открыть, увидеть игрока, причину и требования|
|Сохранить заметку|admin_dashboard/handlers/progress.php|Своя активная проверка и текст заметки|Сохранить без закрытия|
|Вынести решение|reports/view.php, Reports::close, ReportDecisionReview|Своя проверка, исход, комментарий, доказательство по правилам сайта, опциональное наказание|Предпросмотр, затем закрыть. Отдельный результат при частичной ошибке наказания|
|Мои решения|AdminDashboard::getData, Reports|Свои завершённые проверки|Открыть итог и доказательство|
|Читать чат|admin_chat/index.php, admin_chat/handlers/sse.php|Администратор сайта, канал CS2|Лента и число непрочитанных|
|Написать / ответить / упомянуть|admin_chat/handlers/send_message.php|Получатель — команда CS2; текст, ID сообщения для ответа|Отправить один ответ с цитатой; вложения доступны на сайте|
|Список уведомлений / отметить прочитанными|AdminDashboardNotifications, admin_dashboard/handlers/notifications_read.php|Свой SteamID, CS2, конкретный ID или все|Переход к событию либо «Прочитать все»|
|Тост во время игры / выключатель|Личные события AdminDashboardNotifications; способ доставки относится к интеграции|Получатель уведомления, настройка показа|В демо кнопка над игрой закрывает меню и имитирует событие. Выключатель подавляет тост|
|Мои предупреждения|warns/index.php, раздел /warns/my|Свои предупреждения о работе администратора|Просмотр и адрес сайта|
|Доказательства, помощь, вложения, апелляции, заявки, старшие проверки и аналитика|admin_dashboard/index.php и проверки целевых модулей|Ссылки по уровню; у проверки решений есть также верхняя граница роли|Переход на соответствующую страницу 4ill.ru. Для видео — карточка конкретного репорта|

## Быстрые команды и правила

Ввод команды игрока без аргументов (например, `!silence` или `css_ban`) в поле демонстрации открывает выбор цели. Права и иммунитет учитываются до выбора и при исполнении. В нативном обработчике `OnSilenceCommand` сейчас задан `minArgs: 1`. При переносе потребуется отдельно обработать пустую команду авторизованного игрока до проверки обязательных аргументов. Полный синтаксис, алиасы и серверную консоль обслуживает существующий обработчик.

Источник — [правила CS2](https://4ill.ru/rules). Автономный HTML показывает редакцию от 01.12.2026. Список подробных причин и вкладка «Правила» используют один набор текстов. Пункт 2.1 описывает шкалу сроков; причины мута взяты из 2.2–2.17, бана из 3.1–3.18, кика и предупреждения из 3.5, 3.6 и 3.10. В карточке игрока, офлайн-операции и решении по репорту срок выбирает администратор с учётом правила, истории повторов и прав.

После утверждения HTML версионированный API отдаёт разделы CS2, стабильные ID правил, типы действий, разрешённые сроки и версию редакции. Плагин получает обновления в фоне, хранит одну копию на сервер и использует последнюю успешную версию при недоступности сайта. При подтверждении после изменения правила следует заново показать обновлённые условия. Открытие и листание читают локальную копию.

## Навигация

Назад сохраняет страницу и фильтр списка. Закрытие возвращает в игру и отменяет незавершённый ввод. Переключатели над игровым кадром управляют только демонстрацией. Открытие браузерной вкладки, отметка прочтения и голос игрока выполняются по одному нажатию. Запись наказания, изменение сервера и закрытие репорта имеют отдельный шаг подтверждения.
## Права 4ill и сценарии этого макета

В центральной БД SimpleAdmin на 1 декабря уровни сайта 2 и 3 используют группу #css/admin (generic, kick, ban, chat, vote, permban и проектные флаги). Уровни 4 и 6 используют #css/root. Макет применяет эффективное право команды вместе с нижней границей должности. Игровая реализация проверяет актуальные группы, индивидуальные флаги и override конкретного сервера. Настройки матча, снятие наказаний, общая слышимость, игровые эффекты и раунды требуют уровня куратора. Любые открытые формы перепроверяют разрешение при записи.

В карточке игрока команды доступны сразу. Мут охватывает голос и чат, для офлайн-цели используется addsilence. Ненулевые счётчики учитывают все выданные муты и баны. Последняя блокировка и история показывают автора, время, срок и причину. Портреты в HTML — локальные примеры, при отсутствии картинки отображается инициал. Штатный тег Steam-аватара исключён из списка разрешённых элементов custom_hud_layout; для игрового клиента предусмотреть инициалы или поставляемые с аддоном изображения.

Недельный виджет использует модель сайта: закрытые репорты за неделю, следующая цель, награда и допуск по оценке качества. В демонстрации начальное число закрытых репортов вымышленное. В игре отображаются название и адрес сервера репорта. Сайт не хранит карту на момент подачи и возвращает текущую карту с соответствующей подписью.

Назначение раунда без голосования — операция для куратора и выше. После подтверждения выбор фиксируется сразу и применяется на границе следующего раунда. Обычное предложение собирает голоса в паузе между раундами. В браузере «Завершить раунд» и «Начать раунд» моделируют события CS2. Оба пути подключены в FunCommands через HudRoundMenu и события границ раунда.
