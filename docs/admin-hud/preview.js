"use strict";
const $ = (id) => document.getElementById(id);
function el(tag, cls, text) {
  const item = document.createElement(tag);
  if (cls) item.className = cls;
  if (text !== undefined) item.textContent = text;
  return item;
}
const glyph = (name) => {
  const ns = "http://www.w3.org/2000/svg";
  const [box, shape] = icons[name] || icons.grid;
  const svg = document.createElementNS(ns, "svg"),
    path = document.createElementNS(ns, "path");
  svg.setAttribute("class", "glyph");
  svg.setAttribute("viewBox", box);
  svg.setAttribute("aria-hidden", "true");
  path.setAttribute("d", shape);
  path.setAttribute("transform", "scale(1,-1)");
  svg.append(path);
  return svg;
};
function button(text, fn, cls = "btn") {
  const b = el("button", cls, text);
  b.type = "button";
  b.onclick = fn;
  return b;
}
function iconButton(name, label, fn) {
  const b = button("", fn, "iconbtn");
  b.title = label;
  b.setAttribute("aria-label", label);
  b.append(glyph(name));
  return b;
}
const names = [
  "mira",
  "Sova",
  "Nord",
  "mira",
  "Kaktus",
  "Лимон",
  "Alma",
  "dune",
  "Игрок_с_очень_длинным_русским_именем",
  "Тихий",
  "Spark",
  "Nika",
];
// Production sa_groups_flags. Site weight also gates sensitive HUD operations.
const adminFlags = ["reservation", "generic", "kick", "ban", "chat", "vote", "permban", "votebkm"];
const roles = {
  admin: adminFlags,
  moderator: adminFlags,
  local: adminFlags,
  curator: ["root"],
  root: ["root"],
  player: [],
};
let role = "admin",
  scenario = "normal",
  store,
  stack,
  isOpen,
  toastTimer;
const hasSite = () => role !== "local" && role !== "player";
const isRoot = () => roles[role].includes("root");
const senior = () => role === "curator" || role === "root";
const opensPlayerPicker = (key) =>
  ["player", "move", "effect", "release", "detail"].includes(actions[key]?.section);
const can = (key) => {
  const action = actions[key];
  if (!action) return false;
  if (key === "roundvote") return true;
  if (role === "player") return false;
  if (
    !senior() &&
    (["release", "server", "effect", "expert", "admin"].includes(action.section) ||
      ["adminvoice", "customround"].includes(key))
  )
    return false;
  if (scenario === "nofun" && (action.section === "effect" || key === "customround")) return false;
  const right = scenario === "overrides" && key === "silence" ? "@css/root" : action.perm;
  return isRoot() || !right || roles[role].includes(right.split("/").pop());
};
const view = () => stack.at(-1);
const body = () => $("content");
function reset() {
  const n = scenario === "full" ? 64 : 12;
  const players = Array.from({ length: n + 3 }, (_, i) => ({
    id: "76561198" + String(101000000 + i),
    name: names[i % names.length],
    team: i % 2 ? "Атака" : "Защита",
    slot: 10 + i,
    online: i < n,
    immune: i === 4,
    avatar: i % 3 === 2 ? null : i % 2 ? "t" : "ct",
    active: {},
    log: [],
    alive: true,
  }));
  players[1].active.warn = "Предупреждение за спам";
  players[1].log.push({
    kind: "Предупреждение",
    actor: "Ника",
    duration: "1 час",
    reason: "Спам",
    date: "Сегодня, 11:30",
  });
  players[0].log.push({
    kind: "Мут",
    actor: "Север",
    duration: "15 минут",
    reason: "Музыка в микрофоне",
    date: "Вчера, 19:42",
  });
  players[0].log.push(
    { kind: "Бан", actor: "Ника", duration: "1 день", reason: "Помеха игре", date: "25 ноября, 13:15" },
    { kind: "Мут", actor: "Лис", duration: "30 минут", reason: "Спам", date: "20 ноября, 17:20" },
  );
  const server =
    scenario === "dm"
      ? { name: "DM №13", address: "109.195.19.84:27130" }
      : { name: "Retake №17", address: "109.195.19.84:27022" };
  store = {
    players,
    server,
    week: 17,
    phase: "live",
    scheduled: null,
    usedRound: false,
    map: "de_mirage",
    messages: [
      { by: "Ника", time: "12:04", text: "Посмотри, пожалуйста, репорт на mira." },
      { by: "Север", time: "12:06", text: "Я проверю голосовой чат." },
    ],
    reports: ["Спам в микрофоне", "Помеха команде", "Подозрение на читы"].map((reason, i) => ({
      id: 210 + i,
      name: players[i].name,
      player: players[i].id,
      reason,
      server,
      map: "de_mirage",
      opened: ["12:02", "12:04", "12:06"][i],
      author: ["Alma", "Kaktus", "Лимон"][i],
      status: scenario === "empty" ? "closed" : "waiting",
      proof: i === 2,
      progress: "",
      outcome: i === 2 ? "Нарушение подтверждено" : "Проверка завершена",
    })),
    notices: [{ title: "Ника упомянула вас в чате", read: false }],
    showNotices: true,
    unreadChat: 1,
    ballot: null,
    switches: {},
    groups: new Map(),
    admins: new Map([[players[4].id, { name: players[4].name }]]),
    serverLog: [],
    pluginStates: { ExampleModule: true, BanSound: true },
    voted: false,
  };
  if (role === "player") store.ballot = { preset: "moon", eligible: n, yes: 2 };
  stack = [{ page: role === "player" ? "ballot" : "home" }];
  isOpen = true;
  clearToast();
  render();
}
function go(page, data = {}) {
  view().scroll = body().scrollTop;
  stack.push({ page, ...data });
  render();
}
function back() {
  if (stack.length > 1) stack.pop();
  else return closeMenu();
  render();
}
function home() {
  stack = [{ page: role === "player" ? "ballot" : "home" }];
  render();
}
function closeMenu() {
  isOpen = false;
  stack = [{ page: role === "player" ? "ballot" : "home" }];
  render();
}
function openMenu() {
  isOpen = true;
  clearToast();
  home();
}
function clearToast() {
  clearTimeout(toastTimer);
  $("toast").hidden = true;
}
function toast(message) {
  clearToast();
  $("toast").replaceChildren(glyph("bell"), document.createTextNode(message));
  $("toast").hidden = false;
  toastTimer = setTimeout(clearToast, 4200);
}
function simulateNotice() {
  if (!hasSite() || scenario === "outage") return;
  const title = "Ника упомянула вас в чате";
  store.notices.unshift({ title, read: false });
  closeMenu();
  if (store.showNotices) toast(title);
}
function head(title, context = "4ill · " + store.server.name) {
  $("heading").textContent = title;
  $("context").textContent = context;
}
function footLeft(node) {
  $("footer").prepend(node);
}
function primary(label, fn, danger = false) {
  $("footer").append(button(label, fn, danger ? "btn danger" : "btn primary"));
}
function empty(msg) {
  body().append(el("div", "empty", msg));
}
function intro(msg) {
  body().append(el("p", "intro", msg));
}
function pair(label, value) {
  const row = el("div", "pair");
  row.append(el("span", "", label), el("b", "", value));
  body().append(row);
}
function complete(title, result, target) {
  go("result", { title, result, target });
}
function card(label, icon, fn, opts = {}) {
  const b = button("", fn, opts.row ? "row" : "tile" + (opts.featured ? " featured" : ""));
  const well = el("span", "well");
  if (opts.player) {
    well.classList.add("avatar", opts.player.avatar ? "portrait-" + opts.player.avatar : "initials");
    if (!opts.player.avatar) well.textContent = Array.from(opts.player.name)[0].toUpperCase();
  } else well.append(glyph(icon));
  const copy = el("span");
  copy.append(el("strong", "", label));
  if (opts.sub) copy.append(el("small", "sub", opts.sub));
  b.append(well, copy);
  if (opts.count !== undefined && opts.count > 0) b.append(el("b", "count", opts.count));
  else if (opts.tail) b.append(el("span", "tail", opts.tail));
  else {
    const arr = glyph("chevron-right");
    arr.classList.add("arrow");
    b.append(arr);
  }
  return b;
}
function grid(items) {
  const g = el("div", "grid");
  g.append(...items);
  body().append(g);
}
function row(label, icon, fn, opts = {}) {
  body().append(card(label, icon, fn, { ...opts, row: true }));
}
function tabs(options, current, select) {
  const group = el("div", "tabs");
  for (const [id, title] of options) {
    const b = button(title, () => select(id), "tab" + (current === id ? " active" : ""));
    b.setAttribute("aria-pressed", current === id);
    group.append(b);
  }
  body().append(group);
}
function pageItems(items, v, paint, perPage = 6) {
  const pages = Math.max(1, Math.ceil(items.length / perPage));
  v.index = Math.max(0, Math.min(v.index || 0, pages - 1));
  items.slice(v.index * perPage, (v.index + 1) * perPage).forEach(paint);
  if (pages < 2) return;
  const bar = el("div", "pager");
  const prev = iconButton("chevron-left", "Предыдущая страница", () => {
    v.index--;
    v.scroll = 0;
    render();
  });
  const next = iconButton("chevron-right", "Следующая страница", () => {
    v.index++;
    v.scroll = 0;
    render();
  });
  prev.disabled = v.index === 0;
  next.disabled = v.index === pages - 1;
  bar.append(prev, el("span", "", v.index + 1 + " / " + pages), next);
  body().append(bar);
}
const sections = {
  player: "Ограничения",
  release: "Снять ограничение",
  move: "Игровые действия",
  effect: "Эффекты",
  detail: "Сведения",
  offline: "Офлайн-действия",
  server: "Настройки матча",
  chat: "Игровая связь",
  expert: "Служебные команды",
  admin: "Управление доступом",
};
function category(label, ic, page, props = {}) {
  return card(label, ic, () => go(page, props));
}
function mainScreen() {
  head("Админ-панель");
  const count = store.reports.filter((r) => r.status === "waiting").length;
  const cards = [category("Игроки", "people-fill", "players")];
  if (hasSite())
    cards.push(
      card("Репорты", "inbox", () => go("reports"), {
        count: scenario === "outage" ? 0 : count,
        featured: true,
      }),
    );
  cards.push(category("Сервер", "hdd-stack", "server"));
  if (can("customround") || keys("effect").length) cards.push(category("Развлечения", "controller", "fun"));
  if (hasSite()) cards.push(category("Команда", "chat-square-text", "team"));
  cards.push(
    senior()
      ? category("Администраторы", "person-badge", "admins")
      : category("Справка по командам", "journal-text", "help"),
  );
  if (scenario === "module" && senior()) cards.push(category("Пример модуля", "box", "module"));
  cards.push(category("Правила", "journal-text", "rules"));
  grid(cards);
  if (hasSite() && scenario !== "outage") weeklyProgress();
  const status = el("span", "brandline");
  status.append(
    el("span", "online"),
    document.createTextNode(
      store.map.replace("de_", "").toUpperCase() +
        "  ·  " +
        store.players.filter((p) => p.online).length +
        " онлайн",
    ),
  );
  footLeft(status);
  primary("Вернуться в игру", closeMenu);
}
function render() {
  const v = view();
  const voting = v.page === "ballot" || v.page === "serverVote";
  const showVote =
    voting &&
    store.phase === "break" &&
    scenario !== "expired" &&
    !store.voted &&
    isOpen &&
    !!(store.ballot || store.serverVote);
  const showPanel = isOpen && (!voting || showVote);
  $("panel").hidden = !showPanel;
  $("panel").classList.toggle("ballot", voting);
  $("panel").setAttribute("role", voting ? "region" : "dialog");
  $("shade").hidden = !showPanel || voting;
  $("phase").hidden = !(store.ballot || store.scheduled || store.serverVote || store.phase === "break");
  $("phase").textContent = store.phase === "live" ? "Завершить раунд" : "Начать раунд";

  $("reopen").hidden =
    isOpen ||
    (role === "player" && (store.phase === "live" || store.voted || (!store.ballot && !store.serverVote)));
  $("reopen").textContent = role === "player" ? "!roundvote · Голосование" : "!admin · Открыть панель";
  $("demo-notice").disabled = !hasSite() || scenario === "outage";
  if (!showPanel) return;
  body().replaceChildren();
  $("footer").replaceChildren();
  $("head-actions").replaceChildren();
  if (!voting && hasSite() && v.page !== "notices") {
    const b = iconButton("bell", "Личные уведомления", () => go("notices"));
    if (scenario !== "outage" && store.notices.some((n) => !n.read)) b.append(el("i", "dot"));
    $("head-actions").append(b);
  }
  $("head-actions").append(iconButton("x-lg", "Закрыть", closeMenu));
  if (!voting && stack.length > 1) footLeft(button("‹  Назад", back, "btn ghost"));
  const sitePages = [
    "reports",
    "report",
    "decision",
    "team",
    "messages",
    "reply",
    "notices",
    "personal",
    "web",
  ];
  if (sitePages.includes(v.page) && (!hasSite() || scenario === "outage")) {
    head("Сайт недоступен");
    empty("Связь с 4ill потеряна. Игровые команды доступны.");
    primary("В админ-панель", home);
  } else if (v.page === "home") mainScreen();
  else if (v.page === "result") {
    head(v.title);
    intro(v.result);
    if (v.target) pair("Цель", v.target);
    primary("В админ-панель", role === "player" ? closeMenu : home);
  } else if (sitePages.includes(v.page)) renderWork(v);
  else renderGame(v);
  body().scrollTop = v.scroll || 0;
}
document.addEventListener("DOMContentLoaded", () => {
  document.querySelector(".crest").append(glyph("shield-shaded"));
  $("phase").onclick = switchPhase;
  $("role").onchange = (e) => {
    const previousBallot = store.ballot,
      scheduled = store.scheduled,
      phase = store.phase,
      used = store.usedRound,
      poll = store.serverVote;
    role = e.target.value;
    reset();
    if (role === "player" && (previousBallot || scheduled || poll || used)) {
      store.ballot = previousBallot;
      store.phase = phase;
      store.scheduled = scheduled;
      store.usedRound = used;
      store.serverVote = poll;
      if (poll && !previousBallot) stack = [{ page: "serverVote" }];
      render();
    }
  };
  $("scenario").onchange = (e) => {
    scenario = e.target.value;
    reset();
  };
  const command = $("chat-command");
  command.oninput = () => command.setCustomValidity("");
  $("command-demo").onsubmit = (event) => {
    event.preventDefault();
    const key = command.value
      .trim()
      .toLowerCase()
      .match(/^(?:!|css_)([a-z]+)$/)?.[1];
    if (!opensPlayerPicker(key) || !can(key)) {
      command.setCustomValidity("Введите доступную команду для игрока без аргументов, например !silence.");
      command.reportValidity();
      return;
    }
    command.value = "";
    command.blur();
    clearToast();
    isOpen = true;
    stack = [{ page: "players", command: key }];
    render();
  };
  $("reopen").onclick = openMenu;
  $("demo-notice").onclick = simulateNotice;
  new ResizeObserver((entries) =>
    document.body.style.setProperty("--bench-height", entries[0].target.offsetHeight + "px"),
  ).observe(document.querySelector(".bench"));
  document.addEventListener("keydown", (e) => {
    if (
      store.phase === "break" &&
      isOpen &&
      view().page === "ballot" &&
      ["1", "2"].includes(e.key) &&
      !["INPUT", "TEXTAREA", "SELECT"].includes(e.target.tagName)
    ) {
      castRoundVote(e.key === "1");
      return;
    }
    if (e.key === "Escape" && isOpen) closeMenu();
  });
  reset();
});
