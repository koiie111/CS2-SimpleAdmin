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
      if (width === 1280) await shot("home-720");
    }
    await page.setViewportSize({ width: 1280, height: 720 });
    await card("Игроки");
    await page.getByRole("searchbox").fill("mira");
    assert.equal(await page.locator("#content .row").count(), 2);
    await card("mira");
    await card("Выключить микрофон");
    await page.getByRole("combobox", { name: "Причина", exact: true }).selectOption("Спам");
    await click("Проверить");
    assert.match(await text("#content"), /#10/);
    await shot("mute");
    await click("Выключить микрофон на 30 минут");
    assert.match(await text("#content"), /Микрофон выключен/);
    await click(/Назад/);
    await card("История и сведения");
    await card("Активные наказания");
    assert.match(await text("#content"), /Микрофон выключен/);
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
    await card("Репорты");
    await click("Мои решения");
    assert.match(await text("#content"), /mira/);
    await home();
    await card("Команда");
    await card("Командный чат");
    await click("Ответить");
    await page.getByLabel("Сообщение", { exact: true }).fill("@Ника Проверку завершил");
    await click("Отправить");
    assert.match(await text("#content"), /@Ника Проверку завершил/);
    await shot("chat");
    await home();
    await card("Развлечения");
    await card("Кастомные раунды");
    await click("Следующая страница");
    await card("Ножевой раунд");
    assert.match(await text("#content"), /Закуп обеих команд/);
    await click("Предложить раунд");
    await role("player");
    assert.match(await text("#content"), /Ножевой/);
    await card("За");
    assert.match(await text("#content"), /Ваш голос учтён/);
    await shot("vote");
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
    assert.match(await text("#content"), /окончено/);
    await role("admin");
    for (const state of ["left", "revoked"]) {
      await scenario(state);
      await card("Игроки");
      await card("mira");
      await card("Выключить микрофон");
      await confirm();
      assert.match(await text("#content"), /изменился|отозвано/);
    }
    await scenario("module");
    await card("Пример модуля");
    await card("Показать выдачу кредитов");
    await card("mira");
    await card("500");
    assert.match(await text("#content"), /500 кредитов/);
    await scenario("nofun");
    assert.doesNotMatch(await text("#content"), /Развлечения/);
    await scenario("overrides");
    await card("Игроки");
    await card("mira");
    assert.doesNotMatch(await text("#content"), /Выключить микрофон/);
    await home();
    await card("Сервер");
    await card("Служебные команды");
    await card("Изменить переменную");
    await page.locator('[name="cvar"]').fill("sv_cheats");
    await page.locator('[name="value"]').fill("1");
    await click("Проверить");
    assert.match(await text("#content"), /Требуется право/);
    await scenario("partial");
    await card("Репорты");
    await click("Взять следующий");
    await click("Вынести решение");
    await page.locator('[name="penalty"]').selectOption("Бан");
    await page.locator('[name="reason"]').fill("Читы");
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
    await card("Офлайн-действия");
    await card("Забанить");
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
    const coverage = fs.readFileSync(path.join(dir, "COVERAGE.md"), "utf8");
    const catalog = fs.readFileSync(
      path.join(dir, "../../CS2-SimpleAdmin/Commands/CommandCatalog.cs"),
      "utf8",
    );
    const expected = [...catalog.matchAll(/\("(css_\w+)", nameof\(/g)].map((m) => m[1]);
    const actual = await page.evaluate(() => Object.keys(actions).map((k) => "css_" + k));
    for (const cmd of expected) {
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
    assert.deepEqual(actual.sort(), [...expected, ...moduleKeys].sort());
    const defaultModes = fs.readFileSync(path.join(funDir, "CustomRounds/CustomRoundOptions.cs"), "utf8");
    const presetKeys = [...defaultModes.matchAll(/\["(\w+)"\] = new\(\) \{ (?:Rules|Weapon)/g)].map(
      (m) => m[1],
    );
    assert.deepEqual(await page.evaluate(() => Object.keys(presets).sort()), presetKeys.sort());
    assert.deepEqual(errors, []);
    assert.deepEqual(external, []);
    console.log(
      "Passed: 3 viewports, 5 roles, moderation, reports, team chat, rounds, private notices, RCON, stale targets, permissions, external module and 66 command entries.",
    );
  } finally {
    await browser.close();
  }
})().catch((err) => {
  console.error(err);
  process.exitCode = 1;
});
