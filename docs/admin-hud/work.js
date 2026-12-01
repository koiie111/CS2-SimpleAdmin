"use strict";
const siteLinks = [
  ["База знаний", "/help", 2],
  ["Мои предупреждения", "/warns/my", 2],
  ["Командный чат и вложения", "/admin_chat", 2],
  ["Обжалования", "/ban/list", 4],
  ["Проверки решений", "/admin/reviews", 4],
  ["Поддержка", "/help/admin_requests", 4],
  ["Заявки на админа", "/request_admin/view", 4],
  ["Аналитика команды", "/admin/management", 5],
];
const siteLevel = () =>
  role === "root" ? 6 : role === "curator" ? 4 : role === "moderator" ? 3 : hasSite() ? 2 : 0;
function websiteLink(label, path) {
  const line = el("div", "row"),
    a = el("a", "", label + " ↗");
  a.href = "https://4ill.ru" + path;
  a.target = "_blank";
  a.rel = "noopener noreferrer";
  line.append(a);
  body().append(line);
}
function reportQueue(v) {
  head("Репорты", store.server.name + " · " + store.server.address);
  const section = v.section || "waiting",
    sections = [
      ["waiting", "В очереди"],
      ["mine", "Мои проверки"],
      ["closed", "Мои решения"],
    ];
  tabs(sections, section, (s) => {
    v.section = s;
    v.index = 0;
    render();
  });
  const reports = store.reports.filter((r) => r.status === section);
  if (!reports.length) empty(section === "waiting" ? "Очередь пуста" : "Здесь пока нет проверок");
  pageItems(reports, v, (r) =>
    row(r.name, "flag", () => go("report", { id: r.id }), {
      sub: r.reason + " · " + r.server.name + " · " + r.server.address,
      tail: "#" + r.id,
    }),
  );
  if (section === "waiting" && reports.length) primary("Взять следующий", () => takeReport(reports[0]));
}
function takeReport(r) {
  if (r.status !== "waiting" || scenario === "conflict") {
    r.status = "other";
    complete("Репорт уже взяли", "Очередь обновлена.");
    return;
  }
  r.status = "mine";
  go("report", { id: r.id });
}
function reportDetail(v) {
  const r = store.reports.find((x) => x.id === v.id);
  head("Репорт #" + r.id, r.server.name + " · " + r.server.address);
  pair("Карта", r.map);
  pair("Автор · время", r.author + " · " + r.opened);
  pair("Игрок", r.name);
  pair("Причина", r.reason);
  if (r.status === "waiting") {
    primary("Взять в работу", () => takeReport(r));
    return;
  }
  if (r.status === "closed") {
    pair("Решение", r.outcome);
    if (r.penaltyFailed) pair("Наказание", "Требует ручной выдачи");
    if (r.comment) pair("Комментарий", r.comment);
    if (r.evidence) pair("Доказательство", r.evidence);
    return;
  }
  if (r.status !== "mine") return empty("Проверку ведёт другой администратор.");
  if (r.proof) intro("Для завершения нужна ссылка на доказательство.");
  const values = (v.values ||= { progress: r.progress });
  const f = formElement();
  f.append(
    inputField("Заметка о проверке", "progress", values, null, { multi: true, optional: true, max: 1000 }),
  );
  f.append(
    button("Сохранить заметку", () => {
      r.progress = values.progress;
      toast("Заметка сохранена");
    }),
  );
  websiteLink("Карточка и доказательства на сайте", "/report/" + r.id);
  primary("Вынести решение", () => {
    r.progress = values.progress;
    go("decision", { id: r.id });
  });
}
function decision(v) {
  const r = store.reports.find((x) => x.id === v.id);
  head("Завершить проверку", "Репорт #" + r.id + " · " + r.name);
  if (r.status !== "mine") return empty("Проверка уже завершена.");
  const values = (v.values ||= {});
  if (v.review) {
    pair("Решение", values.outcome);
    if (values.comment) pair("Комментарий", values.comment);
    if (values.evidence) pair("Доказательство", values.evidence);
    pair("Наказание", values.penalty);
    if (values.penalty !== "Без наказания") {
      pair("Срок", values.duration);
      pair("Причина", values.reason);
    }
    primary("Закрыть репорт", () => {
      if (r.status !== "mine") return;
      r.status = "closed";
      store.week++;
      Object.assign(r, values);
      if (values.penalty !== "Без наказания") {
        if (scenario === "partial") {
          r.penaltyFailed = true;
          complete(
            "Репорт закрыт",
            "Наказание выдать не удалось. Его можно выдать в карточке игрока.",
            "#" + r.id + " · " + r.name,
          );
          return;
        }
        const p = targetFor(r.player);
        if (p) {
          const k = values.penalty === "Бан" ? "ban" : "silence";
          p.active[k] = values.penalty + " · " + values.duration;
          p.log.unshift({
            kind: k === "ban" ? "Бан" : "Мут",
            actor: "Вы",
            duration: values.duration,
            reason: values.reason,
            date: "Сейчас",
          });
        }
      }
      complete(
        "Репорт закрыт",
        r.outcome + (values.penalty === "Без наказания" ? "" : " · " + values.penalty + " выдан"),
        "#" + r.id + " · " + r.name,
      );
    });
    return;
  }
  const f = formElement();
  f.append(
    inputField("Результат", "outcome", values, [
      "Нарушение подтверждено",
      "Нарушений нет",
      "Недостаточно данных",
    ]),
    inputField("Комментарий", "comment", values, null, { multi: true, optional: true, max: 1500 }),
    inputField(
      r.proof ? "Ссылка на доказательство" : "Ссылка на доказательство (по желанию)",
      "evidence",
      values,
      null,
      { optional: !r.proof, pattern: "https?://.+" },
    ),
  );
  const penalty = inputField("Игровое наказание", "penalty", values, [
    "Без наказания",
    ...(can("silence") ? ["Мут"] : []),
    ...(can("ban") ? ["Бан"] : []),
  ]);
  const duration = inputField("Срок наказания", "duration", values, [
    "1 час",
    "1 день",
    "7 дней",
    "30 дней",
    "Навсегда",
  ]);
  const reason = inputField("Причина наказания", "reason", values, null, { max: 160 });
  const sync = () => {
    duration.hidden = reason.hidden = values.penalty === "Без наказания";
    duration.lastChild.disabled = reason.lastChild.disabled = reason.hidden;
  };
  penalty.lastChild.addEventListener("input", sync);
  sync();
  f.append(penalty, duration, reason);
  submitButton(f, "Проверить решение", () =>
    go("decision", { id: r.id, values: { ...values }, review: true }),
  );
}
function team() {
  head("Команда", "4ill · Администрация");
  grid([
    card("Командный чат", "chat-square-text", () => go("messages"), {
      count: store.unreadChat,
      featured: true,
    }),
    category("Мои предупреждения", "shield", "personal"),
    category("Моя работа", "journal-text", "work"),
    category("Уведомления", "bell", "notices"),
    category("На сайте", "box", "web"),
  ]);
}
function chat(v) {
  head("Командный чат", "4ill · Администрация");
  store.unreadChat = 0;
  store.messages.forEach((m, index) => {
    const box = el("article", "msg" + (m.mine ? " mine" : ""));
    box.append(
      button("Ответить", () => go("reply", { reply: index }), "btn ghost"),
      el("strong", "", m.by + " "),
      el("small", "", m.time),
    );
    if (m.quote) box.append(el("small", "sub", "↳ " + m.quote));
    box.append(el("p", "", m.text));
    body().append(box);
  });
  websiteLink("Вложения и полный чат", "/admin_chat");
  primary("Написать", () => go("reply"));
}
function reply(v) {
  head("Сообщение команде", "4ill · Только администрация");
  const original = store.messages[v.reply];
  if (original) intro(original.by + " · " + original.text);
  const values = (v.values ||= { message: original ? "@" + original.by + " " : "" });
  const f = formElement();
  f.append(inputField("Сообщение", "message", values, null, { multi: true, max: 2000 }));
  submitButton(f, "Отправить", () => {
    if (!values.message.trim() || v.sent) return;
    v.sent = true;
    store.messages.push({
      by: "Вы",
      mine: true,
      time: "сейчас",
      quote: original?.text,
      text: values.message.trim(),
    });
    stack.pop();
    render();
    body().scrollTop = body().scrollHeight;
  });
}
function notices() {
  head("Уведомления", "4ill · Личные");
  const settings = el("div", "tools");
  settings.append(
    button(
      "В игре: " + (store.showNotices ? "включены" : "выключены"),
      () => {
        store.showNotices = !store.showNotices;
        render();
      },
      "tab",
    ),
  );
  body().append(settings);
  store.notices.forEach((n) =>
    row(
      n.title,
      "envelope",
      () => {
        n.read = true;
        go("messages");
      },
      { tail: n.read ? "Прочитано" : "Новое" },
    ),
  );
  if (store.notices.some((n) => !n.read))
    primary("Прочитать все", () => {
      store.notices.forEach((n) => (n.read = true));
      render();
    });
}
function renderWork(v) {
  switch (v.page) {
    case "reports":
      return reportQueue(v);
    case "report":
      return reportDetail(v);
    case "decision":
      return decision(v);
    case "team":
      return team();
    case "messages":
      return chat(v);
    case "reply":
      return reply(v);
    case "notices":
      return notices();
    case "personal":
      head("Мои предупреждения", "4ill · Работа администратора");
      pair("Замечание к проверке", "Уточните причину в решении");
      websiteLink("Открыть на сайте", "/warns/my");
      return;
    case "work":
      head("Моя работа", "4ill · Сегодня");
      for (const [s, t] of [
        ["waiting", "Доступны"],
        ["mine", "В работе"],
        ["closed", "Завершены"],
      ])
        pair(t, store.reports.filter((r) => r.status === s).length);
      row("Мои решения", "journal-text", () => go("reports", { section: "closed" }));
      return;
    case "web":
      head("На сайте 4ill");
      for (const [label, path, level] of siteLinks)
        if (siteLevel() >= level && (path !== "/admin/reviews" || siteLevel() <= 5)) websiteLink(label, path);
      return;
  }
}

function weeklyProgress() {
  const tiers = [
    [20, 100],
    [40, 250],
    [70, 500],
    [100, 1000],
  ];
  const next = tiers.find(([goal]) => goal > store.week);
  const box = el("section", "weekly");
  box.append(
    el("strong", "", "Репорты за неделю"),
    el("b", "", next ? store.week + " / " + next[0] : String(store.week)),
  );
  const progress = el("progress");
  progress.max = next?.[0] || 100;
  progress.value = store.week;
  progress.setAttribute("aria-label", "Репорты за неделю");
  box.append(progress);
  box.append(
    el(
      "small",
      "",
      scenario === "ineligible"
        ? "Бонус недоступен по оценке качества"
        : next
          ? "Следующая награда · " + next[1] + " ₽"
          : "Все цели недели выполнены",
    ),
  );
  body().append(box);
}
