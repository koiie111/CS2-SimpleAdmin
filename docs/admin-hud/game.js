"use strict";
const fieldNames = {
  duration: "Срок",
  reason: "Причина",
  note: "Комментарий",
  team: "Команда",
  damage: "Урон",
  name: "Имя",
  map: "Карта",
  workshop: "Название или ID Workshop",
  question: "Вопрос",
  answers: "Варианты ответа, по одному на строке",
  plugin: "Плагин",
  pluginAction: "Действие",
  cvar: "Имя переменной",
  value: "Значение",
  command: "Команда RCON",
  message: "Текст сообщения",
  voice: "Режим",
  steam: "SteamID64",
  flags: "Флаги или группы",
  immunity: "Иммунитет",
  days: "Срок прав в минутах (0 — навсегда)",
  group: "Название группы",
  seconds: "Секунды",
  weapon: "Оружие",
  hp: "Здоровье",
  speed: "Скорость",
  gravity: "Гравитация",
  size: "Размер",
  money: "Сумма",
  scope: "Область действия",
  customFlags: "Флаги или группы",
};
const durations = [
  "1 минуту",
  "5 минут",
  "15 минут",
  "30 минут",
  "1 час",
  "1 день",
  "7 дней",
  "14 дней",
  "30 дней",
  "Навсегда",
];
const choices = {
  duration: durations,
  team: ["Защита", "Атака", "Наблюдатели"],
  map: ["de_mirage", "de_dust2", "de_inferno", "de_nuke"],
  plugin: ["ExampleModule", "BanSound"],
  pluginAction: ["Загрузить", "Выгрузить"],
  voice: ["Переключить прослушивание", "Отключить голос игроков", "Вернуть голос игроков"],
  weapon: ["AK-47", "M4A1-S", "AWP", "Deagle"],
  scope: ["Текущий сервер", "Все серверы"],
};
const defaults = {
  damage: "5",
  immunity: "0",
  flags: "@css/generic",
  days: "0",
  seconds: "10",
  hp: "100",
  speed: "1",
  gravity: "1",
  size: "1",
  money: "1000",
  duration: "30 минут",
  answers: "За\nПротив",
};
const numeric = new Set(["damage", "seconds", "hp", "speed", "size", "money", "immunity", "days", "gravity"]);
const groupKeys = new Set([
  "slap",
  "slay",
  "freeze",
  "unfreeze",
  "strip",
  "hp",
  "gravity",
  "speed",
  "resize",
  "money",
  "give",
  "god",
  "noclip",
  "bring",
]);
const onlineRequired = new Set(["player", "move", "effect"]);
const targetFor = (id) => store.players.find((p) => p.id === id);
function targetName(t) {
  return t?.group
    ? t.name + " · " + t.ids.length + " игроков"
    : t
      ? t.name + " · " + (t.slot ? "#" + t.slot : t.id)
      : "";
}
function inputField(label, key, values, options = null, settings = {}) {
  const wrap = el("label", "field", label),
    control = el(options ? "select" : settings.multi ? "textarea" : "input");
  if (options)
    for (const option of options) {
      const o = el("option", "", option);
      o.value = option;
      control.append(o);
    }
  else if (!settings.multi) control.type = settings.numeric ? "number" : "text";
  if (settings.numeric) {
    control.min = "0";
    control.step = "any";
  }
  if (settings.pattern) control.pattern = settings.pattern;
  if (settings.max) control.maxLength = settings.max;
  control.name = key;
  control.required = !settings.optional;
  control.value = values[key] ?? options?.[0] ?? "";
  values[key] = control.value;
  control.oninput = () => {
    values[key] = control.value;
  };
  wrap.append(control);
  return wrap;
}
function formElement() {
  const form = el("form");
  form.onsubmit = (e) => e.preventDefault();
  body().append(form);
  return form;
}
function submitButton(form, label, fn, danger = false) {
  primary(
    label,
    () => {
      if (form.reportValidity()) fn();
    },
    danger,
  );
  form.onsubmit = (e) => {
    e.preventDefault();
    if (form.reportValidity()) fn();
  };
}
function keys(section) {
  return Object.keys(actions).filter((k) => actions[k].section === section && can(k));
}
function actionIcon(key) {
  return (
    {
      silence: "mic-mute",
      ban: "shield",
      warn: "exclamation-triangle",
      kick: "arrow-return-left",
      history: "clock",

      psay: "envelope",
    }[key] || "sliders"
  );
}
function chooseAction(key, target) {
  const a = actions[key];
  if (!can(key) || a.section === "reference") return;
  if (a.section === "detail") return go("info", { key, target });
  const fields = {};
  for (const f of a.fields) if (f in defaults) fields[f] = defaults[f];
  if (["deladmin", "delgroup"].includes(key)) {
    const list = key === "deladmin" ? store.admins : store.groups;
    if (list.size) fields[a.fields[0]] = list.keys().next().value;
  }
  go("edit", { key, target, values: fields });
}
function actionList(section, target) {
  for (const key of keys(section)) {
    if (target?.group && !groupKeys.has(key)) continue;
    row(actions[key].label, actionIcon(key), () => chooseAction(key, target));
  }
}
function playerList(v) {
  head(
    v.pick ? "Выберите цель" : "Игроки",
    v.pick === "effect" ? "Развлечения" : v.pick ? "Пример модуля" : "Админ-панель",
  );
  const mode = v.mode || "online";
  const modes = [
    ["online", "Онлайн"],
    ["recent", "Недавно вышли"],
    ["steam", "По SteamID"],
  ];
  if (v.pick === "module" || v.pick === "credits") modes.splice(1, 2);
  else if (v.pick === "effect") modes.splice(1, 2, ["group", "Группы"]);
  else if (keys("move").some((k) => groupKeys.has(k))) modes.push(["group", "Группы"]);
  tabs(modes, mode, (id) => {
    v.mode = id;
    v.index = 0;
    v.query = "";
    render();
  });
  if (mode === "steam") {
    const values = (v.values ||= {});
    const f = formElement();
    f.append(inputField("SteamID64 игрока", "steam", values, null, { pattern: "[0-9]{17}" }));
    submitButton(f, "Открыть карточку", () =>
      go("profile", {
        target: targetFor(values.steam) || {
          id: values.steam,
          name: "Игрок вне сервера",
          online: false,
          log: [],
          active: {},
        },
      }),
    );
    return;
  }
  if (mode === "group") {
    for (const name of ["Защита", "Атака", "Все онлайн"]) {
      const ids = store.players
        .filter((p) => p.online && !p.immune && (name === "Все онлайн" || p.team === name))
        .map((p) => p.id);
      row(
        name,
        "people-fill",
        () => go("actions", { section: v.pick || "move", target: { group: true, name, ids } }),
        { tail: ids.length + " игроков" },
      );
    }
    return;
  }
  const input = el("input");
  input.type = "search";
  input.placeholder = "Найти по нику, номеру или SteamID";
  input.setAttribute("aria-label", "Найти игрока");
  input.value = v.query || "";
  body().append(input);
  const list = el("div");
  list.style.marginTop = "10px";
  body().append(list);
  function paintList() {
    while (list.nextSibling) list.nextSibling.remove();
    const filtered = store.players.filter(
      (p) =>
        p.online === (mode === "online") &&
        [p.name, "#" + p.slot, p.id]
          .join(" ")
          .toLowerCase()
          .includes((v.query || "").toLowerCase()),
    );
    if (!filtered.length) empty("Игроков не найдено");
    pageItems(filtered, v, (p) =>
      row(
        p.name,
        "person",
        () =>
          go(
            v.pick === "module" ? "info" : v.pick === "credits" ? "credits" : v.pick ? "actions" : "profile",
            { target: p, section: v.pick, key: "who" },
          ),
        { player: p, sub: p.team + (p.immune ? " · иммунитет" : ""), tail: "#" + p.slot },
      ),
    );
  }
  input.oninput = () => {
    v.query = input.value;
    v.index = 0;
    paintList();
  };
  paintList();
}
const pluralRu = new Intl.PluralRules("ru");
function countSanctions(count, forms) {
  if (!count) return "";
  const form = pluralRu.select(count);
  return count + " " + forms[form === "one" ? 0 : form === "few" ? 1 : 2];
}
function profile(v) {
  const t = v.target;
  head(t.name, t.online ? t.team + " · #" + t.slot : "Вне сервера");
  pair("SteamID64", t.id);
  const sanctions = t.log.filter((r) => r.kind === "Мут" || r.kind === "Бан");
  if (sanctions.length) {
    const mutes = sanctions.filter((r) => r.kind === "Мут").length;
    const counts = [
      countSanctions(mutes, ["мут", "мута", "мутов"]),
      countSanctions(sanctions.length - mutes, ["бан", "бана", "банов"]),
    ].filter(Boolean);
    const history = el("div", "record");
    history.append(
      el("strong", "", counts.join(" · ")),
      el("span", "", "Последняя блокировка · " + describeRecord(sanctions[0])),
    );
    body().append(history);
  }
  const groups = [
    [t.online ? "player" : "offline", t.online ? "Модерация" : "Офлайн"],
    ["release", "Снять ограничение"],
    ["move", "Действия"],
    ["effect", "Развлечения"],
    ["detail", "Информация"],
  ];
  for (const [section, label] of groups) {
    if (!t.online && ["move", "effect"].includes(section)) continue;
    if (section !== "detail" && t.immune && !isRoot()) continue;
    const available = keys(section).filter((k) => t.online || !["who", "warns", "penalties"].includes(k));
    if (!available.length) continue;
    body().append(el("h2", "section-label", label));
    const links = el("div", "direct-actions");
    for (const key of available) links.append(button(actions[key].label, () => chooseAction(key, t), "btn"));
    body().append(links);
  }
}
function editAction(v) {
  const a = actions[v.key];
  head(a.label, v.target ? targetName(v.target) : "Сервер · " + store.map);
  const f = formElement();
  let fields = [...a.fields];
  if (v.key === "addadmin") fields.push("scope");
  for (const key of fields) {
    let options = choices[key];
    if (key === "pluginAction")
      options = store.pluginStates[v.values.plugin || "ExampleModule"] ? ["Выгрузить"] : ["Загрузить"];
    if (key === "duration" && v.key.includes("ban") && !isRoot() && !roles[role].includes("permban"))
      options = durations.slice(0, 7);

    if (key === "flags")
      options = [
        "@css/generic",
        "@css/generic,@css/chat",
        "@css/generic,@css/kick,@css/ban",
        "Свои флаги или группы",
      ];
    if (key === "reason") {
      const type = v.key.includes("ban")
        ? "Ban"
        : v.key === "warn"
          ? "Warn"
          : v.key === "kick"
            ? "Kick"
            : "Mute";
      options = reasons[type];
    }
    const field = inputField(fieldNames[key], key, v.values, options, {
      optional: key === "note",
      multi: ["message", "answers", "command"].includes(key),
      numeric: numeric.has(key),
      pattern: key === "steam" ? "[0-9]{17}" : null,
      max: 2000,
    });
    f.append(field);
    if (key === "plugin")
      field.lastChild.addEventListener("input", () => {
        delete v.values.pluginAction;
        render();
      });

    if (key === "flags")
      options = [
        "@css/generic",
        "@css/generic,@css/chat",
        "@css/generic,@css/kick,@css/ban",
        "Свои флаги или группы",
      ];
    if (key === "flags") {
      const own = inputField("Флаги или группы через запятую", "customFlags", v.values, null, { max: 200 });
      const refresh = () => {
        own.hidden = v.values.flags !== "Свои флаги или группы";
        own.lastChild.disabled = own.hidden;
      };
      field.lastChild.addEventListener("input", refresh);
      f.append(own);
      refresh();
    }
    if (key === "reason") {
      const own = inputField("Своя причина", "customReason", v.values, null, { max: 160 });
      const refresh = () => {
        own.hidden = v.values.reason !== "Другая причина";
        own.lastChild.disabled = own.hidden;
      };
      field.lastChild.addEventListener("input", refresh);
      f.append(own);
      refresh();
    }
  }
  if (!fields.length) intro(a.label + (v.target ? " · " + targetName(v.target) : " · " + store.map));
  submitButton(f, "Проверить", () => {
    if (v.key === "rcon" && !v.values.command.trim()) return empty("Введите команду.");
    if (
      v.key === "cvar" &&
      v.values.cvar.trim().toLowerCase() === "sv_cheats" &&
      !isRoot() &&
      !roles[role].includes("cheats")
    )
      return empty("Требуется право на изменение sv_cheats.");
    if (
      v.key === "vote" &&
      new Set(
        v.values.answers
          .split(/\n/)
          .map((x) => x.trim())
          .filter(Boolean),
      ).size < 2
    )
      return empty("Укажите хотя бы два разных ответа.");
    go("confirm", { ...v, page: "confirm" });
  });
}
function shownValues(v) {
  return Object.entries(v.values)
    .filter(([k, val]) => val && !["customReason", "customFlags"].includes(k))
    .map(([key, val]) => [
      fieldNames[key] || key,
      key === "reason" && val === "Другая причина"
        ? v.values.customReason
        : key === "flags" && val === "Свои флаги или группы"
          ? v.values.customFlags
          : val,
    ]);
}
function confirmAction(v) {
  const a = actions[v.key];
  head("Подтверждение", a.label);
  if (v.target) pair("Цель", targetName(v.target));
  else pair("Сервер", store.map);
  shownValues(v).forEach(([k, val]) => pair(k, val));
  if (v.values.duration) pair("Область", "Все серверы 4ill");
  let label = a.label;
  if (v.values.duration) label += v.values.duration === "Навсегда" ? " навсегда" : " на " + v.values.duration;
  primary(
    label,
    () => applyAction(v),
    ["ban", "addban", "rr", "deladmin", "delgroup", "slay", "kick", "rcon", "cvar"].includes(v.key),
  );
}
function applyAction(v) {
  if (v.done) return;
  v.done = true;
  const { key, values, target: t } = v,
    a = actions[key];
  const finish = (title, msg, who) => {
    stack = stack.filter((s) => s !== v && !(s.page === "edit" && s.key === key));
    complete(title, msg, who);
  };
  if (!can(key) || a.section === "reference" || scenario === "revoked")
    return finish("Доступ изменился", "Действие отменено. Право отозвано.");
  const targets = t?.group ? t.ids.map(targetFor) : t ? [t] : [];
  if (
    targets.some(
      (p) =>
        !p ||
        (p.immune && !isRoot()) ||
        (onlineRequired.has(a.section) && (!p.online || scenario === "left")),
    )
  )
    return finish("Цель недоступна", "Состав игроков изменился. Выберите цель заново.");
  if (a.section === "release" && !t?.active[key.slice(2)])
    return finish("Ограничение отсутствует", "Снимать нечего.", targetName(t));
  if (key === "map" || key === "wsmap") store.map = values.map || values.workshop;
  if (key === "pluginsmanager") store.pluginStates[values.plugin] = values.pluginAction === "Загрузить";
  if (key === "addadmin") store.admins.set(values.steam, { ...values });
  if (key === "deladmin" && !store.admins.delete(values.steam))
    return finish("Администратор не найден", "Права не изменены.");
  if (key === "addgroup") store.groups.set(values.group, values.flags);
  if (key === "delgroup" && !store.groups.delete(values.group))
    return finish("Группа не найдена", "Права не изменены.");
  if (key === "vote" && (store.ballot || store.scheduled || store.serverVote))
    return finish("Есть голосование", "Дождитесь следующего раунда.");
  if (key === "vote")
    store.serverVote = {
      question: values.question,
      answers: values.answers.split(/\n/).filter(Boolean),
      answer: null,
    };
  if (key === "adminvoice") store.switches[key] = !store.switches[key];
  const result = a.result + (values.duration ? " · " + values.duration : "");
  if (key === "cvar") {
    store.cvars ??= {};
    store.cvars[values.cvar] = values.value;
  }
  for (const p of targets) {
    if (["rename", "prename"].includes(key)) p.name = values.name;
    if (key === "team") p.team = values.team;
    if (["kick", "ban"].includes(key)) p.online = false;
    if (key === "slay") p.alive = false;
    const type = key.replace(/^add/, "");
    if (["ban", "silence", "warn"].includes(type)) p.active[type] = result;
    if (key.startsWith("un")) delete p.active[key.slice(2)];
    if (a.section === "effect") {
      p.effects ??= {};
      p.effects[key] = Object.values(values)[0] ?? !p.effects[key];
      if (key === "unfreeze") delete p.effects.freeze;
    }
    if (["player", "offline", "release"].includes(a.section)) {
      p.log.unshift({
        kind: { ban: "Бан", silence: "Мут", warn: "Предупреждение", kick: "Кик" }[type] || a.label,
        actor: "Вы",
        duration: values.duration || "—",
        reason:
          values.reason === "Другая причина" ? values.customReason : values.reason || values.note || "—",
        date: "Сейчас",
      });
    }
    if (!targetFor(p.id)) {
      store.players.push(p);
    }
  }
  store.serverLog.push({ key, values: { ...values } });
  finish("Готово", result, targetName(t));
}
function describeRecord(r) {
  return [r.kind + " · " + r.duration, r.actor, r.date, r.reason].join(" · ");
}
const roundDescriptions = {
  moon: "Пониженная гравитация. Прыжки выше и длиннее обычных.",
  heavy: "Повышенная гравитация. Прыжки ниже, приземление быстрее.",
  highjump: "Усиленный прыжок без урона от падения.",
  ice: "Пониженное трение. После разгона сложнее остановиться.",
  bunnyhop: "Автоматические повторные прыжки и усиленный разгон в воздухе.",
  headshots: "Урон проходит только при попадании в голову.",
  precision: "У оружия отключён разброс пуль.",
  knives: "Обе команды играют только с ножами.",
  deagle: "Каждый игрок начинает с Desert Eagle.",
  scouts: "Каждый игрок получает снайперскую винтовку SSG 08.",
  awp: "Каждый игрок получает AWP.",
  shotguns: "Обе команды начинают с дробовиком Nova.",
  revolvers: "Обе команды получают револьвер R8.",
  flying_scoutsman: "SSG 08 для обеих команд и пониженная гравитация.",
  deagle_hs: "Desert Eagle для всех. Урон проходит только в голову.",
};
function roundScreen(v) {
  head(presets[v.preset], "Кастомный раунд");
  intro(roundDescriptions[v.preset]);
  const weapon = [
    "knives",
    "deagle",
    "scouts",
    "awp",
    "shotguns",
    "revolvers",
    "flying_scoutsman",
    "deagle_hs",
  ].includes(v.preset);
  if (weapon) body().append(el("p", "sub", "Закуп обеих команд заменится на один раунд."));
  if (store.scheduled || store.ballot || store.usedRound || store.serverVote)
    return empty("На эту карту уже назначен раунд или идёт голосование.");
  const n = store.players.filter((p) => p.online && p.team !== "Наблюдатели").length;
  if (n >= 2) {
    pair("Для голосования", Math.floor(n / 2) + 1 + " из " + n + " голосов");
    body().append(
      button("Предложить голосование", () => {
        if (!can("customround") || store.ballot || store.scheduled) return;
        store.ballot = { preset: v.preset, eligible: n, yes: 0 };
        store.voted = false;
        complete("Предложение принято", "Голосование откроется после завершения раунда.");
      }),
    );
  }
  primary("Назначить без голосования", () => go("roundDirect", { preset: v.preset }));
}
function directRound(v) {
  head("Назначить раунд", presets[v.preset]);
  intro("Режим включится с начала следующего раунда. Игроки не голосуют.");
  primary("Назначить на следующий раунд", () => {
    if (
      !senior() ||
      !can("customround") ||
      store.ballot ||
      store.scheduled ||
      store.usedRound ||
      store.serverVote
    )
      return;
    store.scheduled = v.preset;
    complete("Раунд назначен", presets[v.preset] + " · со следующего раунда");
  });
}
function switchPhase() {
  if (store.phase === "live") {
    store.phase = "break";
    if (role === "player" && (store.ballot || store.serverVote)) {
      stack = [{ page: store.ballot ? "ballot" : "serverVote" }];
      isOpen = true;
    }
    render();
    return;
  }
  store.phase = "live";
  const b = store.ballot,
    mode = store.scheduled || (b && b.yes >= Math.floor(b.eligible / 2) + 1 ? b.preset : null);
  store.ballot = null;
  store.serverVote = null;
  store.scheduled = null;
  store.voted = false;
  if (mode) store.usedRound = true;
  if (role === "player" || ["ballot", "serverVote"].includes(view().page)) closeMenu();
  else render();
  if (mode) toast("Начался раунд · " + presets[mode]);
}
function castRoundVote(yes) {
  const b = store.ballot;
  if (!b || scenario === "expired" || store.phase !== "break" || store.voted) return;
  store.voted = true;
  if (yes) b.yes++;
  closeMenu();
  toast("Ваш голос учтён");
}
function ballot() {
  const b = store.ballot;
  if (!b) return;
  head(presets[b.preset], "Голосование · между раундами");
  body().append(el("p", "ballot-desc", roundDescriptions[b.preset]));
  const votes = el("div", "choices");
  votes.append(
    button("1 · За", () => castRoundVote(true), "btn primary"),
    button("2 · Против", () => castRoundVote(false)),
  );
  body().append(votes);
}
function renderGame(v) {
  if (
    ([
      "configured",
      "preset",
      "fun",
      "rounds",
      "round",
      "roundDirect",
      "module",
      "credits",
      "moduleTest",
      "moduleInfo",
    ].includes(v.page) &&
      !senior()) ||
    (["edit", "confirm", "info"].includes(v.page) && !can(v.key))
  ) {
    head("Нет доступа");
    return;
  }

  switch (v.page) {
    case "players":
      return playerList(v);
    case "profile":
      return profile(v);
    case "actions":
      head(sections[v.section], v.target ? targetName(v.target) : "Админ-панель");
      actionList(v.section, v.target);
      return;
    case "info": {
      head(actions[v.key].label, targetName(v.target));
      const p = v.target;
      if (v.key === "who") {
        pair("SteamID64", p.id);
        pair("Группа", p.immune ? "Старший администратор" : "Игрок");
        return;
      }
      const lines =
        v.key === "history"
          ? p.log
          : v.key === "warns"
            ? [p.active.warn].filter(Boolean)
            : Object.values(p.active);
      if (!lines.length) empty("Записей пока нет");
      else
        pageItems(lines, v, (s) =>
          body().append(el("p", "msg", typeof s === "string" ? s : describeRecord(s))),
        );
      return;
    }
    case "edit":
      return editAction(v);
    case "confirm":
      return confirmAction(v);
    case "server": {
      head("Сервер");
      const cards = [
        ...(keys("server").length
          ? [category("Настройки матча", "hdd-stack", "actions", { section: "server" })]
          : []),
        category("Игровая связь", "chat-square-text", "actions", { section: "chat" }),
        ...(senior() ? [category("Команды сервера", "sliders", "configured")] : []),
      ];
      if (keys("expert").length)
        cards.push(category("Служебные команды", "shield", "actions", { section: "expert" }));
      if (store.serverVote && store.phase === "break" && !store.voted)
        cards.push(category("Открытое голосование", "flag", "serverVote"));
      grid(cards);
      return;
    }
    case "serverVote": {
      const poll = store.serverVote;
      head(poll.question, "Голосование");
      if (poll.answer) return intro("Ваш голос · " + poll.answer);
      poll.answers.forEach((answer) =>
        row(answer, "flag", () => {
          poll.answer = answer;
          store.voted = true;
          closeMenu();
          toast("Ваш голос учтён");
        }),
      );
      return;
    }
    case "configured":
      head("Команды сервера");
      row("Разминка", "flag", () => go("preset"));
      return;
    case "preset":
      head("Начать разминку");
      pair("Сервер", store.map);
      primary("Начать разминку", () => {
        store.switches.warmup = true;
        complete("Готово", "Разминка началась");
      });
      return;
    case "admins":
      head("Администраторы");
      if (keys("admin").length) actionList("admin");
      row("Справка по командам", "journal-text", () => go("help"));
      return;
    case "help":
      head("Справка по командам", "Чат (!) · Консоль (css_)");
      pageItems(
        Object.entries(actions).filter(
          ([key, a]) =>
            can(key) &&
            (scenario !== "nofun" ||
              (!["effect"].includes(a.section) && !["roundvote", "customround"].includes(key))),
        ),
        v,
        ([key, a]) => {
          const entry = el("article", "command-help");
          const args = a.exampleArgs ? " " + a.exampleArgs : "";
          entry.append(
            el("strong", "", a.section === "offline" ? a.label + " по SteamID" : a.label),
            el("code", "", "!" + key + args),
            el("code", "", "css_" + key + args),
          );
          body().append(entry);
        },
        4,
      );
      return;
    case "fun":
      head("Развлечения");
      grid([
        category("Эффекты игроков", "lightning", "players", { pick: "effect" }),
        ...(can("customround") ? [category("Кастомные раунды", "controller", "rounds")] : []),
      ]);
      return;
    case "rounds":
      head("Кастомные раунды");
      pageItems(Object.entries(presets), v, ([id, name]) =>
        row(name, "controller", () => go("round", { preset: id })),
      );
      return;
    case "roundDirect":
      return directRound(v);
    case "round":
      return roundScreen(v);
    case "ballot":
      return ballot();
    case "module":
      head("Пример модуля");
      row("Информация о сервере", "hdd-stack", () => go("moduleInfo"));
      row("Выбрать игрока", "people-fill", () => go("players", { pick: "module" }));
      row("Показать выдачу кредитов", "box", () => go("players", { pick: "credits" }));
      if (isRoot()) row("Тестовая команда", "sliders", () => go("moduleTest"));
      return;
    case "credits":
      head("Кредиты", targetName(v.target));
      [100, 500, 1000, 5000, 10000].forEach((n) =>
        row(String(n), "box", () =>
          complete("Объявление модуля", "Объявлена выдача " + n + " кредитов", targetName(v.target)),
        ),
      );
      return;
    case "moduleTest":
      head("Тестовая команда", "Пример модуля");
      pair("Категория", "example");
      pair("Право", "@css/root");
      primary("Проверить", () => complete("Готово", "Тестовая команда выполнена"));
      return;
    case "moduleInfo":
      head("Информация о сервере", "Пример модуля");
      pair("Карта", store.map);
      pair("Сервер", store.server.name);
      pair("Скрытый режим", store.switches.hide ? "Включён" : "Выключен");
      pair("Действий за сессию", store.serverLog.length);
      return;
  }
}
