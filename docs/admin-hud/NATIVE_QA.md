# Native QA — SimpleAdmin HUD

2026-12-01. Частичная локальная приёмка. Визуальный HUD и приватность между клиентами остаются непроверенными.

## Сборка ресурсов

`tools/build_hud.py` проверяет XML и компилирует каждый XML/CSS в новом staging-каталоге. Затем сохраняет SHA-256 исходника/результата, собирает single-file VPK v2 и обратно разбирает его с проверкой точного набора путей, содержимого и CRC. Дополнительная whitelist/CSS validation задаётся необязательным `--validator <path>`; персональные skills не являются зависимостью сборки. Во время этого QA внешний Panorama validator также запускался и прошёл. Существующий staging не перезаписывается. Установки, Workshop и публикации нет. Gameinfo отдельный; базовые VPK читаются через hard links, исполняемые модули копируются.

```powershell
python -X utf8 tools/build_hud.py `
  --compiler E:/tmp/simpleadmin-hud-native-qa-20261201/run/game/bin/win64/resourcecompiler.exe `
  --stage E:/tmp/simpleadmin-hud-native-qa-20261201/build-NEW
```

Финальная сборка `build-header-01`: **13713 байт**, SHA-256 `4dbb419a93c46e74f082546b938a1e22c8bdb3b2424f44e76928297a69275ac0`, лежит в `resources/simpleadmin_hud/pak01.vpk`. XML/CSS/resource compilation и VPK roundtrip прошли; [финальный manifest](native-evidence/build-manifest.json) содержит relative package path и LF-normalized source hashes. Финальная cold/transport серия ниже использует именно этот VPK и совместно пересобранные main/API/provider/Fun + QA.

Предыдущая сборка `build-10`: **13397 байт**, SHA-256 `277ac5209d840e18c20595040e2e7b7e461a008b7dfbce5d79477f2fcb15846a`, [архивный manifest](native-evidence/build10-manifest.json). Первичный idle A/B выполнен ещё раньше с `build-09`; там не создавались HUD entities и не выполнялся draw. Первые bot transport tests и первоначальная локализация cold spike использовали `build-10`. Эти исторические этапы не заменяют финальную header-серию.

В локальном `Game csgo/sa_hud_qa` single-file пакет смонтирован как `pak01.vpk`. Имя `pak01_dir.vpk` при этом способе монтирования дало engine load error; после изменения имени dedicated стартовал. Это не проверка retail-доставки.

## Изолированный нативный стенд

Папка `E:/tmp/simpleadmin-hud-native-qa-20261201`: отдельные run/game, gameinfo, префикс UserSettings `simpleadmin_hud_qa_20261201_`, SQLite, cfg и plugin directories. Тяжёлые базовые VPK используются через hard links только как входные ресурсы; изменяемые файлы независимы. Из старых QA-копий не переносились settings.sqlite, конфиги доступа, ключи или персональные настройки. Обычная установка игры и чужие QA-процессы не изменялись.

Dedicated запускался с `-dedicated -nosteam -insecure -ip 127.0.0.1 -port 27989 +sv_lan 1`. Пользовательский Steam login не использовался; несмотря на `-nosteam`, движок делает анонимный gameserver login/SDR initialization. Сайт, update check, metrics и chat export выключены. MySQL и production API не использовались. A/B работают с разными локальными SQLite-файлами.

Для baseline найдены штатные legacy-зависимости в прежней изолированной `E:/tmp/funcommands-qa/isolated-game`: MenuManagerCore, PlayerSettings, PlayerSettingsApi, AnyBaseLib. Переносились binaries/deps, не их данные. MenuManagerApi из `3rd_party` обязателен как shared assembly даже для panorama. Native logs подтвердили загрузку main, Fun Commands, MenuManagerCore и PlayerSettings. Candidate также загрузил SimpleAdmin Panorama. Обязательные legacy requirements для panorama исправлены в реализации отдельно после первого диагностического запуска.

Независимый QA-плагин `tools/native-qa/HudQa.cs` подтвердил:

```text
SA_NATIVE_QA STATE players=0 hud_entities=0
SA_NATIVE_QA SPAWN OK panorama/layout/custom_game/sa_admin.vxml_c entity=303
SA_NATIVE_QA SPAWN OK panorama/layout/custom_game/sa_notice.vxml_c entity=304
SA_NATIVE_QA STATE players=0 hud_entities=2
SA_NATIVE_QA REMOVE OK
SA_NATIVE_QA STATE players=0 hud_entities=0
```

Это проверка server entity API и путей ресурсов. Без графического клиента она не доказывает клиентский CustomHud validator, видимость, клики, текст/иконки или приватность между игроками.

## A/B idle: измерено

A: точный baseline `a178d09` (#7) из отдельного worktree `E:/codex-worktrees/simpleadmin-hud-native-baseline`, Release main/API + исходный net8 Fun; `MenuType=selectable`, без Panorama provider.

B: Release HUD-реализация main/API/provider/Fun на этапе первичного idle теста; `MenuType=panorama`. SHA-256 всех четырёх candidate DLL и baseline DLL: [dll-hashes.json](native-evidence/dll-hashes.json). Это исторический тест до map prewarm/header changes, не измерение idle CPU окончательной сборки.

Одна runtime-копия, de_dust2, loopback-порт, штатные зависимости и независимый измерительный плагин. **0 игроков, 0 открытых HUD, 0 HUD entities** во время измерения. После старта — 10 секунд прогрева, затем по 3 окна CPU примерно по 8 секунд. OnTick собирает массивы в памяти, JSON пишет после окна. Около 544 callbacks за окно вместе с 0.5-секундным pre-roll; границы CPU и tick samples немного различаются. A измерен перед B, порядок не рандомизирован. Во время обоих прогонов другие приложения и чужие QA-процессы оставались открытыми.

| Метрика | A | B |
| --- | --- | --- |
| CPU seconds / ~8s, три окна | 0.250 / 0.328 / 0.344 | 0.328 / 0.328 / 0.484 |
| Медиана CPU seconds | 0.328 | 0.328 |
| Server.FrameTime p95 / p99 | 15.625 / 15.625 ms во всех окнах | 15.625 / 15.625 ms во всех окнах |
| Stopwatch OnTick interval p95, диапазон окон | 29.823–29.897 ms | 29.752–29.884 ms |
| Stopwatch OnTick interval p99, диапазон окон | 30.227–30.589 ms | 30.422–30.569 ms |

Чувствительность: `Server.FrameTime` вернул ровно шаг симуляции 1/64 s. Эти p95/p99 **не являются измерением CPU-стоимости frame**. OnTick Stopwatch измеряет межвызовный интервал, включая Windows scheduling/ожидания и пачки catch-up ticks, а не только время работы плагина. CPU samples квантуются приблизительно по 15.625 ms; разброс внутри A — 0.094 CPU s, внутри B — 0.156 CPU s на окно. При медиане около 0.328 CPU s это существенный шум. Одинаковая медиана не позволяет заключить «регрессии нет», а высокий третий B sample сам по себе не доказывает регрессию. Небольшие эффекты при таком окружении неразличимы. Вывод ограничен отсутствием явного постоянного idle busy-loop в этих коротких окнах. Open-HUD load, allocations, frame CPU p95/p99 и input/render latency не измерены.

Окна и хеши raw JSON: [idle-summary.json](native-evidence/idle-summary.json). Raw arrays: `E:/tmp/simpleadmin-hud-native-qa-20261201/A-1.json` … `B-3.json`. Dedicated logs: `ab-A-out.log`, `ab-B-measured-out.log`; native entity check: `ab-B-out.log`.

Воспроизведение после staging runtime/dependencies и сборки обеих версий:

```powershell
dotnet build tools/native-qa/HudQa.csproj -c Release -warnaserror
# Copy only this test plugin to isolated CSS/plugins/HudQa.
./tools/native_qa_idle.ps1 -Mode A
./tools/native_qa_idle.ps1 -Mode B
# Separate native entity check, outside the measured windows:
./tools/native_qa_idle.ps1 -Mode B -Samples 0 -NativeEntityCheck
```

Runner останавливает только запущенный им process после orderly quit, проверяя путь executable. Test helper по умолчанию использует эту QA-папку; при другом пути задаётся `SIMPLEADMIN_NATIVE_QA_ROOT`. Helper — fixture, не часть выпускаемого HUD.

## Дополнительный native transport QA с bot fixtures

Ниже — исторический прогон до переноса подготовки карты. Его cold spike исправлен и повторно измерен в следующем разделе.

Отдельный `tools/native-draw-qa/HudDrawQa.cs` собран против текущего shared API. На транспортном уровне provider разрешает BOT; игровые команды и разрешения администратора этим не выдавались. Fixture напрямую вызывает обычные `IAdminHudSurface.Show`, `Notice`, `CloseAll`, `Describe`; callbacks строк — пустые synthetic actions. Это server-side acceptance, без эмуляции настоящих клиентских кликов.

8 синтетических ботов, bot_stop=1, без людей. До открытия HUD проверены 0 entities и empty scenario: draw calls=0, writes=0, viewers=0. Затем последовательно отображались 24 набора строк: чередование home/grid и обычного списка, compact mode, разные заголовки/детали, Notice каждые 4 набора. «24 страницы» здесь означает 24 вызова Show со сменой содержимого, не доказательство корректности нажатия Next/Back в клиенте.

| Сценарий | Show accepted / rejected | Draw p95 / p99 | Allocated внутри Draw | Native writes до Close |
| --- | --- | --- | --- | --- |
| Cold first Show, zero rows, 1 bot | 1 / 0 | **332686.7 / 332686.7 µs** | 56296 B | 23 |
| 1 bot × 24 набора | 24 / 0 | 156.2 / 222.2 µs | 85288 B | 704 |
| 8 bots × 24 набора | 192 / 0 | 65.2 / 100.8 µs | 556672 B | 5632 |

Первый cold Show занял **332.7 ms**, включая Spawn/layout initialization и первый JIT/native use. Это существенный startup spike, а не прогретая стоимость redraw; его нельзя скрывать за прогретым p95. Причина внутри этого большого участка пока не разделена. Последующие сценарии прогреты; сравнивать 1-bot и 8-bot цифры как ускорение нельзя. Перцентили относятся к одному server-side Draw и включают настоящие native writes; это не клиентский render/input latency. Allocation — managed bytes текущего game thread внутри Draw, без внешнего создания массивов fixture и без native allocations.

Через native `IsInputCaptureEnabled` получено beforeClose=1/8, afterClose=0 для обоих сценариев, после CloseAll viewers=0. После финального закрытия счётчик writes=5656 повторно остался 5656; периодический idle redraw в этом интервале не наблюдался. Результаты и обезличенный excerpt: [native-draw-summary.json](native-evidence/native-draw-summary.json), [native-draw.log](native-evidence/native-draw.log). В чистом финальном прогоне ошибок callback не зарегистрировано. Ранее fixture столкнулся с transient IOException при замене command file; fixture исправлен на retry чтения и сценарии повторены.

Дополнительно повторён A/B **idle с 8 ботами**, без открытых HUD: A — тот же #7 с legacy deps, B — текущая HUD сборка. Сначала по 10 секунд прогрева, ещё 5 секунд после добавления ботов, затем 3 окна примерно по 8 секунд. У обоих 544 OnTick samples/окно и 8 bots. CPU seconds A: 0.750 / 0.859 / 0.828; B: 0.047 / 0.891 / 0.578. Такой разброс B (0.844 CPU s) ещё раз ограничивает чувствительность: ни улучшение, ни отсутствие регрессии из этих CPU окон не следует. `FrameTime` p95/p99 опять 15.625 ms; независимый OnTick interval p99 A=31.006–31.224 ms, B=30.719–31.201 ms. Методологические ограничения предыдущего idle A/B сохраняются. См. [bot-idle-summary.json](native-evidence/bot-idle-summary.json), отдельные measured DLL hashes в native-evidence/ab-*bots8-*.json. Первый B CPU sample не исключался как неудобный результат.

```powershell
dotnet build tools/native-draw-qa/HudDrawQa.csproj -c Release -warnaserror
./tools/native_qa_idle.ps1 -Mode A -Bots 8
./tools/native_qa_idle.ps1 -Mode B -Bots 8 -DrawFixture
# Повтор transport scenarios отдельно от CPU windows:
./tools/native_qa_idle.ps1 -Mode B -Bots 8 -Samples 0 -DrawFixture
```

## Исправление cold Draw и финальный header VPK

`AdminSurface` теперь одной map-scoped callback через 0.25 s готовит **свои** два hidden layout, материализует readonly schema vector wrappers и вызывает `RuntimeHelpers.PrepareMethod` для native wrappers/provider methods. `Ready` устанавливается после подготовки; первый Draw больше не создаёт entity. Подготовка также поддерживает hot reload и восстановление потерянных своих entities. Чужие HUD не изменяются. В подготовке нет SetDialogVariable/SetHasClass/input capture ни для глобального состояния, ни для игроков, нет OnTick/polling. В idle существуют два hidden entities, но пользовательских writes нет.

После переноса setup проверены три свежих процесса на build-10: setup 338.755 / 352.648 / 346.181 ms, first Draw 1.742 / 1.698 / 1.701 ms. Затем смонтирован финальный `build-header-01`, пересобраны синхронно все четыре release DLL и QA с новым `HudRow.Notifications`, выполнены ещё **три свежих процесса**. Это cold process, не холодный диск/перезагрузка Windows.

| Финальный процесс | Map setup | Readonly bindings | Explicit managed preparation | Первый Draw | Первый Show целиком |
| --- | --- | --- | --- | --- | --- |
| 1 | 344.985 ms | 0.759 ms | 10.036 ms | 1.847 ms | 3.307 ms |
| 2 | 341.301 ms | 0.739 ms | 10.081 ms | 1.365 ms | 2.919 ms |
| 3 | 354.304 ms | 0.790 ms | 10.611 ms | 1.457 ms | 2.950 ms |

Explicit managed preparation измеряет reflection + PrepareMethod, не чистое время JIT всего процесса. Основной одноразовый участок остаётся в map setup: стоимость около 0.34 s не исчезла, она убрана с пути первого пользовательского Draw. Остаточные first Draw 1.36–1.85 ms и first Show 2.92–3.31 ms включают первые use paths; без более глубокого profiler нельзя целиком приписать их JIT. Первый Draw здесь — zero-row transport screen после setup, а не измерение реального клиентского меню.

Во всех шести процессах: setup calls=1, initial draw calls=0, idle writes=0/viewers=0; Show accepted, callback exceptions=0; native input capture после CloseAll=0. В финальном fixture присутствуют строки с Notifications=true, поэтому header-состояние проходит реальный native Draw. В последнем финальном процессе 8 bots × 24 набора: accepted192/rejected0, Draw p95/p99 **62.5/104.3 µs**, allocated419840 B, writes5400 до Close, capture8→0; после закрытия writes5424 и следующий metrics snapshot без прироста. Смена содержимого/notification header проверена на сервере; клики и render по-прежнему не проверены.

Обезличенные engine diagnostics `Failed to find type descriptor for HUDPanelHasClass_t/HUDPanelDialogVariableString_t` присутствуют около первых native writes и в старых raw logs. Вызовы CSS возвращаются без исключений и native capture state проверяется, однако отсутствие графического клиента не позволяет подтвердить итоговую клиентскую сериализацию/отрисовку. Эти предупреждения не скрываются под server-side PASS.

Точные cold измерения/хеши журналов: [cold-preparation-summary.json](native-evidence/cold-preparation-summary.json). Последний финальный excerpt: [cold-header-native-draw.log](native-evidence/cold-header-native-draw.log). Хеши всех измеренных DLL по процессам: `native-evidence/cold-header-{1,2,3}-dll-hashes.json` и соответствующий provider hash. Последний provider SHA-256 `f86cdb0f2678bcc6f3f0ed9f85e547c64271b5c37fae17b517a207b142d32a5e`. Main DLL идентифицирует именно эту серверную серию; последующие изменения игровых/сайтовых форм могут дать другой main hash без изменения проверенного provider.

## Графика, два клиента и приватность: не проверено

Графический CS2 трижды запускался из этой QA-копии: `-multirun -nosteam -insecure -windowed -w 1280 -h 720`, loopback connect. Последний вариант добавлял process-local `SteamAppId=730` и `SteamGameId=730`; предыдущие environment values затем восстановлены. Рабочий Steam login и чужой сеанс не использовались.

Во всех попытках процесс оставался без окна (`MainWindowHandle=0`), с около 0.03 CPU s и пустыми stdout/stderr. На машине уже был открыт другой графический QA-клиент; он оставлен нетронутым. Точная причина блокировки этим наблюдением не установлена. Работоспособность retail client playtest с `-nosteam` **не подтверждена**. Первый изолированный клиент не инициализировался, поэтому второй клиент, реальные screenshots, player-to-player privacy, disconnect/round lifecycle, chat-input interception, modal input capture и реальный API→HUD path не приняты. Скриншоты HTML-прототипа не выдаются за игровые.

После разрешения использовать уже доступную Steam-сессию выполнены ещё два обычных запуска без `-nosteam`, включая вариант с process-local SteamAppId/GameId=730. В последнем случае наш dedicated также работал и подтвердил `64 player server started`. Результат остался тем же: собственное окно не появилось, CPU 0.03125 s, stdout/stderr пустые. Windows Wait Chain Traversal подтвердил blocked основной поток, но цепочка содержала только наш thread; mutex/его владелец не раскрыты. Именно single-instance lock этим не доказан, точная причина остаётся неизвестной. Чужие окна/сеансы не получали команд и не завершались.

Computer Use не открывался: целевого окна не возникло, helpers capture отсутствуют. Production, Workshop и публикации не затрагивались.

Все процессы именно этого стенда завершены после финального bot QA. У него нет слушателей на 27989/27990. Чужие игровые процессы оставлены без изменений.
