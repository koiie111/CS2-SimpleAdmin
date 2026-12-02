// Run from any directory with playwright-core on NODE_PATH and CHROME_PATH set.
const assert = require("node:assert/strict");
const fs = require("node:fs");
const path = require("node:path");
const { pathToFileURL } = require("node:url");
const { chromium } = require("playwright-core");
const dir = __dirname;
(async () => {
  const browser = await chromium.launch({ executablePath: process.env.CHROME_PATH, headless: true });
  try {
    const page = await browser.newPage({ viewport: { width: 1280, height: 720 } });
    const errors = [],
      external = [];
    page.on("pageerror", (e) => errors.push(e.message));
    page.on("request", (r) => {
      if (/^https?:/.test(r.url())) external.push(r.url());
    });
    await page.goto(pathToFileURL(process.env.HUD_HTML || path.join(dir, "index.html")).href);
    await page.evaluate(() => document.fonts.ready);
    const click = (name) =>
      page
        .getByRole("button", { name, exact: typeof name === "string" })
        .first()
        .click({ timeout: 3000 });
    const card = (name) =>
      page
        .locator("#content button")
        .filter({ has: page.getByText(name, { exact: true }) })
        .first()
        .click({ timeout: 3000 });
    const text = async (selector) => page.locator(selector).innerText();
    const shot = async (name) => {
      if (process.env.HUD_SCREENSHOTS)
        await page.screenshot({ path: path.join(dir, "screens", name + ".jpg"), quality: 84 });
    };
    const home = async () => {
      await page.keyboard.press("Escape");
      await page.locator("#reopen").click();
    };
    const scenario = async (name) => {
      await page.selectOption("#scenario", name);
    };
    const role = async (name) => {
      await page.selectOption("#role", name);
    };
    const confirm = async () => {
      await click("Проверить");
      await page.locator("#footer .primary,#footer .danger").click();
    };
    for (const [width, height] of [
      [1280, 720],
      [1920, 1080],
      [1024, 768],
    ]) {
      await page.setViewportSize({ width, height });
      const box = await page.locator("#panel").boundingBox();
      assert.ok(box.width <= 718 && box.x >= 0 && box.y + box.height <= height);
      assert.equal(await page.locator("#content .tile").count(), 6);
      const offsets = await page.locator(".iconbtn,.well,.crest").evaluateAll((items) =>
        items.flatMap((item) => {
          const svg = item.querySelector("svg");
          if (!svg) return [];
          const b = item.getBoundingClientRect(),
            g = svg.getBoundingClientRect();
          return [
            Math.abs(b.x + b.width / 2 - g.x - g.width / 2),
            Math.abs(b.y + b.height / 2 - g.y - g.height / 2),
          ];
        }),
      );
      assert.ok(offsets.length > 0 && Math.max(...offsets) <= 1);
      if (width === 1280) await shot("home-720");
    }
    await page.setViewportSize({ width: 1280, height: 720 });
    const quick = async (command) => {
      await page.locator("#chat-command").fill(command);
      await page.locator("#chat-command").press("Enter");
    };
    const periods = ["1 час", "1 день", "1 неделя", "1 месяц", "Навсегда"];
    const availablePeriods = () => page.locator('select[name="duration"] option').allTextContents();
    await card("Правила");
    assert.equal(await page.locator("#content button.row").count(), 6);
    await card("За что можно получить мут");
    assert.match(await text("#content"), /2\.1/);
    await click("Следующая страница");
    assert.match(await text("#content"), /2\.8/);
    await shot("rules");
    await page.keyboard.press("Escape");
    await quick("!silence");
    assert.equal(await text("#heading"), "Выберите игрока");
    await page.getByRole("searchbox").fill("mira");
    await page.locator("#content button.row").last().click();
    assert.match(await text("#context"), /#13/);
    assert.deepEqual(await availablePeriods(), periods);
    const reason = page.locator('select[name="reason"]');
    await reason.selectOption("2.3 · Попрошайничество");
    assert.deepEqual(await availablePeriods(), periods.slice(2));
    assert.match(await text("#content"), /Минимальный срок мута/);
    await click("Проверить");
    assert.match(await text("#content"), /#13/);
    await click(/Назад/);
    await click(/Назад/);
    assert.equal(await page.getByRole("searchbox").inputValue(), "mira");
    await quick("css_ban");
    await card("Nord");
    await reason.selectOption("3.4 · Отказ от проверки");
    assert.deepEqual(await availablePeriods(), ["Навсегда"]);
    await reason.selectOption("3.12 · Лаггер");
    assert.deepEqual(await availablePeriods(), ["1 час"]);
    await reason.selectOption("3.3 · Запрещённые бинды");
    assert.deepEqual(await availablePeriods(), periods);
    await quick("!kick");
    await card("Nord");
    assert.equal(await reason.locator("option").count(), 3);
    assert.deepEqual(await availablePeriods(), []);
    await quick("!warn");
    await card("Nord");
    assert.deepEqual(await availablePeriods(), periods);
    await quick("!unsilence");
    assert.equal(await page.locator("#chat-command:invalid").count(), 1);
    await page.locator("#chat-command").fill("");
    await home();
    await card("Игроки");
    await page.getByRole("searchbox").fill("mira");
    assert.equal(await page.locator("#content .row").count(), 2);
    await card("mira");
    assert.match(await text("#content"), /Музыка в микрофоне/);
    assert.equal(await text(".record strong"), "2 мута · 1 бан");
    await shot("player");
    await click("Замутить");
    await page.getByRole("combobox", { name: "Причина", exact: true }).selectOption("2.8 · Реклама или спам");
    await click("Проверить");
    assert.match(await text("#content"), /#10/);
    await shot("mute");
    await click("Замутить на 1 час");
    assert.match(await text("#content"), /Мут выдан/);
    await click(/Назад/);
    assert.match(await text("#content"), /Реклама или спам/);
    assert.equal(await text(".record strong"), "3 мута · 1 бан");
    await click("Активные наказания");
    assert.match(await text("#content"), /Мут выдан/);
    await home();
    await card("Игроки");
    await card("Sova");
    assert.equal(await page.locator(".record").count(), 0);
    assert.doesNotMatch(await text("#content"), /Блокировок не было/);
    await click("Замутить");
    await confirm();
    await click(/Назад/);
    assert.equal(await text(".record strong"), "1 мут");
    await home();
    await card("Справка по командам");
    const silenceHelp = page
      .locator(".command-help")
      .filter({ has: page.getByText("Замутить", { exact: true }) })
      .first();
    const examples = await silenceHelp.locator("code").allTextContents();
    assert.deepEqual(await silenceHelp.locator("dt").allTextContents(), ["В чате", "В консоли"]);
    assert.deepEqual(examples, ["!silence", 'css_silence "Nord" 60 "2.8 · Реклама или спам"']);
    await shot("help");
    await quick(examples[0]);
    assert.equal(await text("#heading"), "Выберите игрока");
    await card("Nord");
    assert.equal(await text("#heading"), "Замутить");
    assert.deepEqual(await availablePeriods(), periods);
    await home();
    await card("Репорты");
    await click("Взять следующий");
    await page.getByLabel("Заметка о проверке").fill("Проверяю запись");
    await click("Сохранить заметку");
    await shot("report");
    await click("Вынести решение");
    await click("Проверить решение");
    await click("Закрыть репорт");
    await home();
    assert.match(await text("#content"), /18 \/ 20/);
    await card("Репорты");
    await click("Мои решения");
    assert.match(await text("#content"), /mira/);
    await home();
    await card("Команда");
    assert.doesNotMatch(await text("#content"), /Моя работа/);
    await card("Админский чат");
    assert.equal(await text("#heading"), "Админский чат");
    await click("Ответить");
    await page.getByLabel("Сообщение", { exact: true }).fill("@Ника Проверку завершил");
    await click("Отправить");
    assert.match(await text("#content"), /@Ника Проверку завершил/);
    await shot("chat");
    await home();
    await role("curator");
    await card("Развлечения");
    await card("Кастомные раунды");
    await click("Следующая страница");
    await card("Ножевой раунд");
    assert.match(await text("#content"), /Закуп обеих команд/);
    assert.match(await text("#content"), /ножами/);
    await click("Предложить голосование");
    await role("player");
    assert.ok(await page.locator("#panel").isHidden());
    await click("Завершить раунд");
    assert.match(await text("#heading"), /Ножевой/);
    assert.ok(await page.locator("#shade").isHidden());
    assert.ok((await page.locator("#panel").boundingBox()).width <= 310);
    await shot("vote");
    await click("1 · За");
    assert.match(await text("#toast"), /Ваш голос учтён/);
    await click("Начать раунд");
    assert.ok(await page.locator("#panel").isHidden());
    await role("curator");
    await click("Показать уведомление");
    assert.ok(await page.locator("#panel").isHidden());
    assert.ok(await page.locator("#toast").isVisible());
    await shot("notice");
    await page.locator("#reopen").click();
    await click("Личные уведомления");
    await click("Прочитать все");
    assert.match(await text("#content"), /Прочитано/);
    await role("root");
    await card("Сервер");
    await card("Служебные команды");
    await card("Выполнить команду RCON");
    await page.getByLabel("Команда RCON", { exact: true }).fill("status");
    await click("Проверить");
    assert.match(await text("#content"), /status/);
    await click("Выполнить команду RCON");
    await role("local");
    assert.doesNotMatch(await text("#content"), /Репорты|Команда/);
    await role("admin");
    await scenario("full");
    await card("Игроки");
    await click("Следующая страница");
    await card("Игрок_с_очень_длинным_русским_именем");
    await click(/Назад/);
    assert.match(await text("#content"), /2 \/ 11/);
    await page.setViewportSize({ width: 1024, height: 768 });
    assert.ok((await page.locator(".avatar.initials").count()) > 0);
    assert.ok((await page.locator(".avatar.portrait-ct,.avatar.portrait-t").count()) > 0);
    await shot("players-4x3");
    await scenario("outage");
    await card("Репорты");
    assert.match(await text("#heading"), /недоступен/);
    await scenario("conflict");
    await card("Репорты");
    await click("Взять следующий");
    assert.match(await text("#heading"), /уже взяли/);
    await scenario("expired");
    await role("player");
    await click("Завершить раунд");
    assert.ok(await page.locator("#panel").isHidden());
    await role("admin");
    for (const state of ["left", "revoked"]) {
      await scenario(state);
      await card("Игроки");
      await card("mira");
      await click("Замутить");
      await confirm();
      assert.match(await text("#content"), /изменился|отозвано/);
    }
    await role("curator");
    await scenario("module");
    await card("Пример модуля");
    await card("Показать выдачу кредитов");
    await card("mira");
    await card("500");
    assert.match(await text("#content"), /500 кредитов/);
    await scenario("nofun");
    assert.doesNotMatch(await text("#content"), /Развлечения/);
    await role("admin");
    await scenario("overrides");
    await card("Игроки");
    await card("mira");
    assert.equal(await page.getByRole("button", { name: "Замутить", exact: true }).count(), 0);
    await scenario("partial");
    await card("Репорты");
    await click("Взять следующий");
    await click("Вынести решение");
    await page.locator('[name="penalty"]').selectOption("Бан");
    await page.locator('[name="reason"]').selectOption("3.3 · Использование или хранение читов и скриптов");
    assert.deepEqual(await availablePeriods(), ["Навсегда"]);
    await click("Проверить решение");
    await click("Закрыть репорт");
    assert.match(await text("#content"), /Наказание выдать не удалось/);
    await scenario("normal");
    await role("root");
    await card("Репорты");
    await card("Nord");
    await click("Взять в работу");
    await click("Вынести решение");
    await click("Проверить решение");
    assert.equal(await page.locator('[name="evidence"]:invalid').count(), 1);
    await page.locator('[name="evidence"]').fill("https://example.org/replay");
    await click("Проверить решение");
    assert.match(await text("#content"), /example.org/);
    await home();
    await card("Игроки");
    await click("По SteamID");
    await page.locator('[name="steam"]').fill("76561198000008888");
    await click("Открыть карточку");
    await click("Забанить");
    await confirm();
    assert.match(await text("#content"), /Бан выдан/);
    await home();
    await card("Игроки");
    await click("Группы");
    await card("Защита");
    await card("Ударить");
    await click("Проверить");
    assert.match(await text("#content"), /игроков/);
    await home();
    await card("Администраторы");
    await card("Создать группу");
    await page.locator('[name="group"]').fill("helpers");
    await confirm();
    await home();
    await card("Администраторы");
    await card("Удалить группу");
    assert.equal(await page.locator('[name="group"]').inputValue(), "helpers");
    await confirm();
    assert.match(await text("#content"), /Группа удалена/);
    for (const level of ["admin", "moderator", "local"]) {
      await role(level);
      assert.doesNotMatch(await text("#content"), /Развлечения/);
      await card("Сервер");
      assert.doesNotMatch(await text("#content"), /Настройки матча|Команды сервера|Служебные команды/);
      await card("Игровая связь");
      assert.doesNotMatch(await text("#content"), /слышимость/i);
      await home();
      await card("Игроки");
      await card("mira");
      assert.match(await text("#content"), /Север.*15 минут|15 минут.*Север/);
      assert.match(await text("#content"), /Кикнуть/);
      assert.doesNotMatch(
        await text("#content"),
        /Снять ограничение|Снять мут|Снять бан|Все ограничения|по IP/i,
      );
    }
    await role("moderator");
    await scenario("dm");
    await card("Репорты");
    await card("mira");
    assert.match(await text("#context"), /DM №13.*109\.195\.19\.84:27130/);
    await role("curator");
    await scenario("normal");
    await card("Игроки");
    await card("mira");
    assert.match(await text("#content"), /Снять мут/);
    await home();
    await card("Развлечения");
    await card("Кастомные раунды");
    await card("Лунная гравитация");
    await shot("round");
    await click("Назначить без голосования");
    await click("Назначить на следующий раунд");
    assert.match(await text("#heading"), /Раунд назначен/);
    await role("player");
    await click("Завершить раунд");
    assert.ok(await page.locator("#panel").isHidden());
    await click("Начать раунд");
    assert.match(await text("#toast"), /Лунная гравитация/);
    await role("admin");
    await scenario("ineligible");
    assert.match(await text("#content"), /Бонус недоступен/);
    await role("curator");
    await scenario("normal");
    await card("Сервер");
    await card("Настройки матча");
    await card("Начать голосование");
    await page.locator('[name="question"]').fill("Сыграем ещё?");
    await confirm();
    await role("player");
    assert.ok(await page.locator("#panel").isHidden());
    await click("Завершить раунд");
    assert.match(await text("#heading"), /Сыграем ещё/);
    await click("Начать раунд");
    assert.ok(await page.locator("#panel").isHidden());
    await role("curator");
    await scenario("normal");
    await card("Сервер");
    await card("Игровая связь");
    assert.doesNotMatch(
      await text("#content"),
      /Написать игровым админам|Сообщение без префикса|Уведомления о наказаниях|Переключить скрытый режим/,
    );
    assert.match(await text("#content"), /Настроить слышимость/);
    await home();
    await card("Администраторы");
    await card("Справка по командам");
    const commands = [];
    for (;;) {
      for (const row of await page.locator(".command-help").all()) {
        const [chat, consoleCommand] = await row.locator("code").allTextContents();
        assert.match(chat, /^!\w+(?: |$)/);
        assert.deepEqual(await row.locator("dt").allTextContents(), ["В чате", "В консоли"]);
        const key = chat.slice(1).split(" ")[0];
        const expected = await page.evaluate(
          (k) => ({
            args: actions[k].exampleArgs,
            picker: opensPlayerPicker(k),
          }),
          key,
        );
        const suffix = expected.args ? " " + expected.args : "";
        assert.equal(consoleCommand, "css_" + key + suffix);
        assert.equal(chat, "!" + key + (expected.picker ? "" : suffix));
        commands.push(consoleCommand);
      }
      const next = page.getByRole("button", { name: "Следующая страница" });
      if (!(await next.isEnabled())) break;
      await next.click();
    }
    for (const key of ["silence", "ban", "kick", "warn", "unsilence", "freeze", "history"]) {
      assert.ok(
        commands.some((command) => command.startsWith("css_" + key + " ")),
        key,
      );
    }
    assert.ok(commands.includes('css_addban 76561198101000004 60 "3.6 · Грифинг"'));
    assert.ok(commands.includes("css_admin"));
    assert.deepEqual(
      commands.map((cmd) => cmd.split(" ")[0].slice(4)).sort(),
      await page.evaluate(() => Object.keys(actions).filter(can).sort()),
    );
    const coverage = fs.readFileSync(path.join(dir, "COVERAGE.md"), "utf8");
    const catalog = fs.readFileSync(
      path.join(dir, "../../CS2-SimpleAdmin/Commands/CommandCatalog.cs"),
      "utf8",
    );
    const expected = [...catalog.matchAll(/\("(css_\w+)", nameof\(/g)].map((m) => m[1]);
    const actual = await page.evaluate(() => Object.keys(actions).map((k) => "css_" + k));
    // These engine commands intentionally have no HUD or help entry on 4ill.
    const omitted = [
      "css_banip",
      "css_mute",
      "css_gag",
      "css_addmute",
      "css_addgag",
      "css_unmute",
      "css_ungag",
    ];
    for (const cmd of omitted) assert.ok(!actual.includes(cmd));
    const included = expected.filter((k) => !omitted.includes(k));
    for (const cmd of included) {
      assert.ok(actual.includes(cmd), cmd);
      assert.ok(coverage.includes("|" + cmd), cmd);
    }
    assert.equal(expected.length, 53);
    const funDir = path.resolve(dir, "../../Modules/CS2-SimpleAdmin_FunCommands/CS2-SimpleAdmin_FunCommands");
    const config = fs.readFileSync(path.join(funDir, "Config.cs"), "utf8");
    const rounds = fs.readFileSync(path.join(funDir, "CustomRounds/CustomRounds.cs"), "utf8");
    const moduleKeys = [
      ...config.matchAll(/Commands \{ get; set; \} = \["(css_\w+)"\]/g),
      ...rounds.matchAll(/ConsoleCommand\("(css_\w+)"/g),
    ].map((m) => m[1]);
    assert.deepEqual(actual.sort(), [...included, ...moduleKeys].sort());
    const defaultModes = fs.readFileSync(path.join(funDir, "CustomRounds/CustomRoundOptions.cs"), "utf8");
    const presetKeys = [...defaultModes.matchAll(/\["(\w+)"\] = new\(\) \{ (?:Rules|Weapon)/g)].map(
      (m) => m[1],
    );
    assert.deepEqual(await page.evaluate(() => Object.keys(presets).sort()), presetKeys.sort());
    assert.deepEqual(errors, []);
    assert.deepEqual(external, []);
    console.log(
      "Passed: 3 viewports, 6 roles, moderation, reports, team chat, rounds, private notices, RCON, stale targets, permissions, external module and 4ill command policy.",
    );
  } finally {
    await browser.close();
  }
})().catch((err) => {
  console.error(err);
  process.exitCode = 1;
});
