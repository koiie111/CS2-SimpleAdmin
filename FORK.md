# Форк CS2-SimpleAdmin (koiie111)

[![Build and Publish](https://github.com/koiie111/CS2-SimpleAdmin/actions/workflows/build.yml/badge.svg)](https://github.com/koiie111/CS2-SimpleAdmin/actions/workflows/build.yml)
[Последняя сборка](https://github.com/koiie111/CS2-SimpleAdmin/releases/latest)

Форк [daffyyyy/CS2-SimpleAdmin](https://github.com/daffyyyy/CS2-SimpleAdmin) для проекта 4ill.ru.

## Отличия от upstream

- [Антифлуд текстового чата](docs/CHAT_ANTIFLOOD.md) ограничивает повторы в общем и командном чате, включая VIP. Настройки применяются отдельно от перезагрузки плагина.

- **Наказания сетевые, решение при входе принимает общая БД.** BAN/GAG/MUTE/SILENCE/WARN действуют на всех серверах с общей
  БД независимо от `server_id` и `MultiServerMode` (параметр устарел и игнорируется); бан по SteamID64 читается из БД при
  каждом подключении, ошибка проверки не считается «чист», непроверенное подключение отключается по сроку, GAG/SILENCE не
  пропускают текст через `!`/`/`, кик всегда доходит до `Disconnect`, онлайн-игроки синхронизируются с БД раз в проход.
  IP-адреса никогда не банят (только SteamID64); текст не публикуют и непроверенные подключения, собственные команды плагина
  классифицируются по ключу (`css_vote`, `css_psay → css_tell` и т. п. блокируются).
  Подробности и границы: [docs/GLOBAL_PENALTIES.md](docs/GLOBAL_PENALTIES.md).
- **Удалена команда `css_respawn`** вместе с пунктом меню «Respawn» в модуле
  `CS2-SimpleAdmin_FunCommands`. На серверах респаун выдаёт отдельный плагин VIP Respawn,
  и одинаковые команды конфликтовали бы. Ключ `RespawnCommands` из старых конфигов
  просто игнорируется.
- **`Timezone` по умолчанию `Europe/Moscow`** (в upstream `UTC`). Старая 1.5.1a брала локальное
  время игрового сервера, а сайт работает с БД по Москве (`SET time_zone = '+03:00'`). Если оставить UTC,
  `ends`/`created`, истечение наказаний и окно обновления кэша банов (`updated_at >= lastUpdate`)
  сдвинутся на 3 часа. Значение должно совпадать с часовым поясом MySQL (`SELECT NOW()`).
- **В `admin_name` для наказаний из консоли/RCON пишется литерал `Console`**
  (`Managers/BanManager.cs`, `MuteManager.cs`, `WarnManager.cs`). В upstream туда попадает перевод
  `sa_console` («Консоль» при русском языке сервера), а сайт отличает консоль по строке `Console`.
  В чате по-прежнему показывается перевод.
- **Миграции 013 и 015 переписаны так, чтобы проходили на реальных данных.** В upstream при strict `sql_mode`
  (по умолчанию в MySQL 5.7+) они падают: 013 на любом не‑IPv4 адресе в `sa_players_ips`
  (`INET_ATON` выдаёт ошибку вместо NULL), 015 на нечисловом `player_steamid` (`STEAM_X:Y:Z`,
  пустая строка, опечатка, внесённая через сайт). После такого падения плагин прекращает применять миграции.
  В форке перед конвертацией: `STEAM_X:Y:Z` переводится в SteamID64, прочее нечисловое становится
  `NULL` (у игрока) или `0` (у админа, как в upstream), не‑IPv4 адреса удаляются. Каждое изменённое
  или удалённое значение сохраняется в таблице `sa_migration_backup`. Обе миграции безопасно перезапускать:
  если два сервера стартуют одновременно, второй прогон ничего не портит. В upstream повторный
  `DELETE` в 013 на MariaDB удалял всю таблицу. Проверено на MySQL 5.7.44,
  8.0.43 и MariaDB 10.11 как на старой БД 1.5.1a, так и на чистой установке.
- **Новая миграция `017_ZForkConvertLegacyPlayerIpsAddress`.** Первая версия 013 (upstream `676a18d`,
  1.7.7-alpha, май 2025) только добавляла колонку `name`; перевод `address` в число дописали в тот же
  файл позже. В базах, где применилась ранняя 013 (в том числе в БД 4ill.ru), `address` так и остался
  `VARCHAR`. Код 1.9 читает его как `uint`: кэш IP падает, а новые адреса пишутся числами вперемешку
  с текстовыми. Миграция конвертирует колонку, только если она ещё текстовая, иначе ничего не делает.
  Имя `017_Z…` сортируется сразу после 017 и не перекрывает будущие upstream-миграции `018`+.
- **`Commands.json` разбирается без падений.** Запись вида `"css_x": null` или алиасы `null` больше не дают
  `NullReferenceException` в `RegisterCommands.Register()`. В upstream это исключение обрывало регистрацию
  всех команд плагина. Такие записи пропускаются с предупреждением в логе.
- **Конфиг с комментариями больше не роняет загрузку.** Когда версия конфига старше текущей, `Helper.UpdateConfig`
  перечитывает `CS2-SimpleAdmin.json`, чтобы поднять `Version`. В upstream он не понимал `//` и висячие запятые,
  хотя CounterStrikeSharp их допускает, и плагин не загружался (`'/' is an invalid start of a value`). Теперь
  комментарии пропускаются; если файл всё же не разбирается, в лог пишется предупреждение и загрузка
  продолжается. При перезаписи с поднятой версией комментарии из файла пропадают, значения сохраняются.
- **Старые настройки MySQL из конфига переносятся сами.** В 1.5.x–1.7.x `DatabaseHost`/`DatabasePort`/`DatabaseUser`/
  `DatabasePassword`/`DatabaseName` лежали в корне `CS2-SimpleAdmin.json`, в 1.9 их читают из `"DatabaseConfig"`, где
  по умолчанию `"DatabaseType": "SQLite"`. Со старым конфигом upstream молча работает на пустом локальном
  `cs2-simpleadmin.sqlite`: без админов и без банов с сайта. Форк переносит ключи в `DatabaseConfig`
  (`MySQL`), сохраняет файл и пишет предупреждение в лог (без пароля).
- **Старый конфиг 1.5.x работает без правок, поведение как раньше.**
  - `KickTime`, `DisableDangerousCommands`, `BanType`, `TimeMode`, `MaxBanDuration`, `ExpireOldIpBans`, `TeamSwitchType`,
    `ReloadAdminsEveryMapChange` из корня применяются как `OtherSettings` (в памяти, файл не меняется), если в
    `OtherSettings` их нет. Без этого 1.9 брала свои значения по умолчанию, и `BanType 1` включал баны по IP.
  - По умолчанию выключены новые функции 1.9, которых не было в 1.5.x: `CheckMultiAccountsByIp` (через зеркала
    один забаненный блокировал вход всем на этом зеркале), `NotifyPenaltiesToAdminOnConnect`;
    `MaxMuteDuration: 0` значит «без ограничений мута» (в 1.5.x проверок мута не было; положительное значение
    включает проверки upstream, включая `@css/permmute` для перманентного мута).
  - IP игрока пишется в `sa_players_ips` **всегда**, независимо от `CheckMultiAccountsByIp`: по этой таблице сайт считает
    переходы с зеркал и антифрод партнёров. Флаг управляет только проверкой банов и поиском мультиаккаунтов по IP.
  - `UpdateConfig` записывает версию в `ConfigVersion`, а не в лишний `Version`, как делал upstream.
    Из-за этой ошибки версия в файле не менялась, и файл перезаписывался при каждом запуске.
- **Игровой поток без ожиданий БД/HTTP** (см. `docs/OPTIMIZATION_REPORT.md`): асинхронный старт (connect → миграции →
  сервер → кэш банов → админы → Ready), ограниченные очереди к БД (512, 4 потока MySQL / 1 SQLite) и HTTP (64),
  применение результатов на игровом потоке порциями (≤ 64 элемента / 0,5 мс за world update), проверка сессии игрока
  перед применением, неизменяемый кэш банов с обратным индексом IP → аккаунты, постраничная `css_history`,
  `css_sa_perf` для замеров. При переполнении очереди бан/мут **не сохраняется и об этом сообщается** админу.
  Миграция `017_ZZForkPerformanceIndexes` добавляет индексы для запросов, которые плагин выполняет раз в минуту;
  миграции нескольких серверов сериализуются через `GET_LOCK`, а ошибка миграции теперь не даёт плагину стать Ready.
- **Автосборка:** каждый пуш в `main` собирает плагин, API и модули
  (`.github/workflows/build.yml`) и публикует релиз с тегом `build-<VERSION>-<run_number>`.
  Номер запуска в теге нужен, чтобы два пуша с одной и той же `VERSION` не падали
  на уже существующем теге.

Схема БД не отличается от upstream. Сайт работает и со старой схемой 1.5.x,
и с новой схемой 1.9.x (миграции 010–017).

## Требования

- CounterStrikeSharp ≥ 1.0.369 (.NET 10)

## Обновление с 1.5.1a (build-230)

1. **Сделайте бэкап БД `cs2admin`.** При первом запуске плагин сам применит миграции 010–017, и часть из них необратима:
   - `013`: `sa_players_ips.address` становится `INT UNSIGNED` (`INET_ATON`), строки с адресом не‑IPv4 удаляются;
   - `015`: `player_steamid`/`admin_steamid` становятся `BIGINT`, нечисловые значения (например `Console`) заменяются на `0`.
2. Сначала выложите версию сайта, которая поддерживает обе схемы, и только после неё ставьте плагин.
3. Удалите со серверов старую папку `plugins/CS2-SimpleAdmin` и разложите архив релиза в `addons/counterstrikesharp`.

## Синхронизация с upstream

```bash
git remote add upstream https://github.com/daffyyyy/CS2-SimpleAdmin.git
git fetch upstream
git merge upstream/main
```
Если при мерже вернулся respawn, проверьте `Modules/CS2-SimpleAdmin_FunCommands`.

## Server chat export

Enable `ServerChatExport` in the plugin config with `Endpoint`, `ServerId` and `ApiKey`. Use the website's server ID and the corresponding 64-character lowercase hex key. The endpoint is HTTPS, with HTTP allowed for loopback tests.

The existing global CounterStrikeSharp `Pre` command listener snapshots accepted `say` and `say_team` input before named listeners such as the chat tag formatter. It puts records into a bounded queue without waiting. A single background worker persists and uploads batches of up to 64 records. HTTP 200 with an explicit JSON acknowledgement acknowledges a batch. A retry reuses the original event IDs. The disk outbox is under `data/server-chat/<server-id>` and capped at 64 MiB. The in-memory queue is capped at 8192 entries. Log warnings count drops when capacity runs out.

A transient filesystem error retries in the background. If the receiver rejects a particular batch with HTTP 413 or 422, its file stays in the outbox and retries after five minutes while newer batches continue. Other delivery failures back off for the endpoint. Keep the data directory when replacing the plugin.
