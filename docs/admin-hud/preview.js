"use strict";
const $ = (id) => document.getElementById(id);
function el(tag, cls, text) {
  const item = document.createElement(tag);
  if (cls) item.className = cls;
  if (text !== undefined) item.textContent = text;
  return item;
}
const glyph = (name) => {
  const i = el("i", "bi bi-" + name);
  i.setAttribute("aria-hidden", "true");
  return i;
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
const roles = {
  admin: ["generic", "kick", "chat", "ban", "slay", "changemap", "customround"],
  curator: ["generic", "kick", "chat", "ban", "slay", "changemap", "customround", "unban", "cheats"],
  root: ["root"],
  local: ["generic", "kick", "chat", "ban", "slay"],
  player: [],
};
let role = "admin",
  scenario = "normal",
  store,
  stack,
  isOpen,
  toastTimer;
const hasSite = () => role !== "local" && role !== "player";
const isRoot = () => role === "root";
const can = (key) => {
  const overrides =
    scenario === "overrides" ? { mute: "@css/root", rcon: "@css/generic", cvar: "@css/generic" } : {};
  const right = overrides[key] || actions[key]?.perm;
  return isRoot() || !right || roles[role].includes(right.split("/").pop()) || right === "voter";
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
    active: {},
    log: [],
    alive: true,
  }));
  players[1].active.warn = "Предупреждение за спам";
  players[1].log.push(players[1].active.warn);
  store = {
    players,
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
function head(title, context = "4ill · Retake №17") {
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
  well.append(glyph(icon));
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
  if (scenario !== "nofun") cards.push(category("Развлечения", "controller", "fun"));
  if (hasSite()) cards.push(category("Команда", "chat-square-text", "team"));
  cards.push(category("Администраторы", "person-badge", "admins"));
  if (scenario === "module") cards.push(category("Пример модуля", "box", "module"));
  grid(cards);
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
  $("panel").hidden = $("shade").hidden = !isOpen;
  $("reopen").hidden = isOpen;
  $("reopen").textContent = role === "player" ? "!roundvote · Голосование" : "!admin · Открыть панель";
  $("demo-notice").disabled = !hasSite() || scenario === "outage";
  if (!isOpen) return;
  body().replaceChildren();
  $("footer").replaceChildren();
  $("head-actions").replaceChildren();
  if (hasSite() && v.page !== "notices") {
    const b = iconButton("bell", "Личные уведомления", () => go("notices"));
    if (scenario !== "outage" && store.notices.some((n) => !n.read)) b.append(el("i", "dot"));
    $("head-actions").append(b);
  }
  $("head-actions").append(iconButton("x-lg", "Закрыть", closeMenu));
  if (stack.length > 1) footLeft(button("‹  Назад", back, "btn ghost"));
  const sitePages = [
    "reports",
    "report",
    "decision",
    "team",
    "messages",
    "reply",
    "notices",
    "personal",
    "work",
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
  $("role").onchange = (e) => {
    const previousBallot = store.ballot;
    role = e.target.value;
    reset();
    if (role === "player" && previousBallot) {
      store.ballot = { ...previousBallot };
      render();
    }
  };
  $("scenario").onchange = (e) => {
    scenario = e.target.value;
    reset();
  };
  $("reopen").onclick = openMenu;
  $("demo-notice").onclick = simulateNotice;
  new ResizeObserver((entries) =>
    document.body.style.setProperty("--bench-height", entries[0].target.offsetHeight + "px"),
  ).observe(document.querySelector(".bench"));
  document.addEventListener("keydown", (e) => {
    if (e.key === "Escape" && isOpen) closeMenu();
  });
  reset();
});
