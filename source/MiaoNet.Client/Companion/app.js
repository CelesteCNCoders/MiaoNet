"use strict";

const $ = id => document.getElementById(id);
const ui = {
  zhs: {
    fluentDark: "Fluent 深色", fluentLight: "Fluent 浅色",
    materialDark: "Material Design 深色", materialLight: "Material Design 浅色",
    flarumDark: "Flarum 深色", flarumLight: "Flarum 浅色",
    chat: "聊天", players: "玩家列表", to: "发送到", send: "发送", draft: "输入消息…", search: "搜索玩家、ID 或地图",
    all: "所有消息", filter: "筛选消息", theme: "主题", divider: "调整聊天与玩家列表宽度", latest: "↓ 回到最新",
    private: "私聊", from: "来自", sent: "发给", emote: "表情", current: "当前", installed: "已安装", debug: "调试地图",
    connecting: "正在连接本机游戏…", offline: "游戏未连接服务器", connect: "在游戏内连接 MiaoNet 后，这里会自动更新。",
    closed: "网页服务未连接", open: "请从游戏的直播模式设置重新打开网页。", empty: "暂无消息", none: "未找到玩家",
    flags: ["暂停", "输入中", "直播模式", "交互", "金草莓", "合影模式", "旁观"],
    session: "连接已变更，请重新选择目标。", denied: "对方拒绝了私聊。", left: "玩家已离线。", invalid: "消息或目标无效。", unavailable: "发送未确认，请检查游戏连接。"
  },
  en: {
    fluentDark: "Fluent Dark", fluentLight: "Fluent Light",
    materialDark: "Material Design Dark", materialLight: "Material Design Light",
    flarumDark: "Flarum Dark", flarumLight: "Flarum Light",
    chat: "Chat", players: "Players", to: "Send to", send: "Send", draft: "Type a message…", search: "Search players, IDs or maps",
    all: "All messages", filter: "Filter messages", theme: "Theme", divider: "Resize chat and player list", latest: "↓ Latest",
    private: "Whispers", from: "From", sent: "To", emote: "Emotes", current: "Current", installed: "Installed", debug: "Debug map",
    connecting: "Connecting to game…", offline: "Game offline", connect: "Connect to MiaoNet in the game to start chatting.",
    closed: "Web service offline", open: "Reopen this page from Live Mode settings in the game.", empty: "No messages yet", none: "No players found",
    flags: ["Paused", "Typing", "Live Mode", "Interactions", "Golden berry", "Group photo", "Watching"],
    session: "Connection changed. Select a target again.", denied: "Whisper denied.", left: "Player left.", invalid: "Invalid message or target.", unavailable: "Send not confirmed. Check the game connection."
  }
};
const { body, documentElement: root } = document;
const panes = $("panes"), divider = $("divider"), target = $("target"), draft = $("draft"), filter = $("filter");
const log = $("log"), roster = $("roster"), search = $("search"), feedback = $("feedback");
let lang, socket, session, selfId, showAvatar, pending, requestId = 0;
let channels = [], groups = [], messages = [], players = new Map();
const images = new Map();
let statusIcons = [], debugMapIcon;

function element(tag, className, text) {
  const node = document.createElement(tag);
  if (className) node.className = className;
  if (text != null) node.textContent = text;
  return node;
}

function localize(language) {
  lang = ui[language];
  root.lang = language === "zhs" ? "zh-CN" : "en";
  for (const node of document.querySelectorAll("[data-label]")) node.textContent = lang[node.dataset.label];
  for (const id of ["draft", "search", "theme", "filter", "divider", "send"]) $(id).setAttribute("aria-label", lang[id]);
  draft.placeholder = lang.draft;
  search.placeholder = lang.search;
  $("latest").textContent = lang.latest;
}

function pane(value) {
  panes.dataset.pane = value;
  for (const button of document.querySelectorAll("nav button")) button.setAttribute("aria-pressed", button.dataset.pane === value);
  if (value === "chat") {
    updateInput();
    scrollToEnd();
  }
}
for (const button of document.querySelectorAll("nav button")) button.onclick = () => pane(button.dataset.pane);
pane("chat");

function resize(percent) {
  const split = Math.max(25, Math.min(75, percent));
  root.style.setProperty("--split", `${split}%`);
  divider.setAttribute("aria-valuenow", Math.round(split));
}
resize(Number(localStorage.getItem("split")) || 54);
function saveSplit() { localStorage.setItem("split", divider.getAttribute("aria-valuenow")); }
divider.onpointerdown = event => {
  if (event.button !== 0) return;
  divider.setPointerCapture(event.pointerId);
  body.classList.add("dragging");
};
divider.onpointermove = event => {
  if (!divider.hasPointerCapture(event.pointerId)) return;
  const box = panes.getBoundingClientRect();
  resize((event.clientX - box.left) * 100 / box.width);
};
divider.onlostpointercapture = () => { body.classList.remove("dragging"); saveSplit(); };
divider.onkeydown = event => {
  if (!["ArrowLeft", "ArrowRight"].includes(event.key)) return;
  event.preventDefault();
  resize(Number(divider.getAttribute("aria-valuenow")) + (event.key === "ArrowRight" ? 2 : -2));
  saveSplit();
};

const theme = $("theme");
theme.value = localStorage.getItem("theme");
if (!theme.value) theme.value = "fluent";
root.dataset.theme = theme.value;
theme.onchange = () => {
  const follow = atEnd();
  root.dataset.theme = theme.value;
  localStorage.setItem("theme", root.dataset.theme);
  updateInput();
  if (follow) scrollToEnd();
};

function avatar(id, name) {
  const node = element("span", "avatar", Array.from(name)[0]);
  node.setAttribute("aria-hidden", "true");
  node.dataset.id = id;
  node.style.setProperty("--hue", (id * 137) % 360);
  const key = players.get(id)?.avatar;
  if (key) setImage(node, `/avatar/${key}`);
  return node;
}

async function loadImage(path, entry) {
  try {
    const response = await fetch(path, { headers: { Authorization: `Bearer ${token}` } });
    if (!response.ok) return;
    const blob = await response.blob();
    if (images.get(path) !== entry) return;
    entry.url = URL.createObjectURL(blob);
    for (const node of document.querySelectorAll(`[data-image="${path}"]`)) setImage(node, path);
  } catch {
    // Keep the initial or omit the icon if the local image is unavailable.
  }
}

function setImage(node, path) {
  node.dataset.image = path;
  let entry = images.get(path);
  if (!entry) {
    entry = {};
    images.set(path, entry);
    loadImage(path, entry);
  }
  if (entry.url) {
    const img = new Image();
    img.src = entry.url;
    img.alt = "";
    node.replaceChildren(img);
  }
}

function gameIcon(key, label) {
  const node = element("span", "game-icon");
  node.setAttribute("role", "img");
  node.setAttribute("aria-label", label);
  node.title = label;
  setImage(node, `/icon/${key}`);
  return node;
}

function updateGroups(next, reset = false) {
  groups = next;
  const old = players;
  players = new Map();
  $("current").textContent = "";
  for (const group of groups) {
    for (const player of group.players) players.set(player.id, player);
    if (group.players.some(p => p.id === selfId)) $("current").textContent = `#${group.name}`;
  }
  const active = new Set();
  if (debugMapIcon) active.add(`/icon/${debugMapIcon}`);
  for (const { key } of statusIcons) if (key) active.add(`/icon/${key}`);
  for (const player of players.values()) {
    if (player.avatar) {
      const path = `/avatar/${player.avatar}`;
      active.add(path);
      if (old.get(player.id)?.avatar !== player.avatar) {
        for (const node of log.querySelectorAll(`.avatar[data-id="${player.id}"]`)) setImage(node, path);
      }
    }
    if (player.mapIcon) active.add(`/icon/${player.mapIcon}`);
  }
  for (const [path, entry] of images) {
    if (!active.has(path)) {
      if (entry.url) URL.revokeObjectURL(entry.url);
      images.delete(path);
    }
  }
  if (reset || players.size !== old.size || Array.from(players.keys()).some(id => !old.has(id))) updateTargets(reset);
  renderPlayers();
}

function updateTargets(reset) {
  const selected = target.value;
  target.replaceChildren();
  for (const channel of channels) {
    if (channel.canSend) target.add(new Option(channel.name, `c${channel.id}`));
  }
  const whispers = element("optgroup");
  whispers.label = lang.private;
  for (const player of players.values()) {
    if (player.id !== selfId) whispers.append(new Option(`${lang.private} · ${player.name} (${player.id})`, `p${player.id}`));
  }
  if (whispers.childElementCount) target.append(whispers);
  // A departed whisper target must never silently turn into a public message.
  if (!reset) {
    target.value = selected;
    if (selected && !target.value) showError("left");
  } else if (target.value.startsWith("p")) {
    target.selectedIndex = -1;
  }
  updateInput();
}

function whisper(id) {
  if (pending || id === selfId) return;
  target.value = `p${id}`;
  showError();
  renderPlayers();
  pane("chat");
  draft.focus();
}

function playerRow(player) {
  const row = element("button", "row");
  row.dataset.id = player.id;
  const identity = element("span", "identity");
  const name = element("span", "name", player.displayName);
  name.style.setProperty("--user-color", player.color);
  if (showAvatar) identity.append(avatar(player.id, player.name));
  identity.append(name);
  const states = lang.flags.filter((_, i) => player.flags & (1 << i));
  const flags = element("span", "flags");
  for (const { flag, key } of statusIcons) {
    if (key && (player.flags & flag)) flags.append(gameIcon(key, lang.flags[Math.log2(flag)]));
  }
  if (flags.childElementCount) identity.append(flags);
  row.title = [player.displayName, ...states].join(" · ");
  if (player.id === selfId) {
    row.classList.add("self");
    row.tabIndex = -1;
  } else {
    row.title = `${lang.private} · ${row.title}`;
    row.onclick = () => whisper(player.id);
  }
  row.setAttribute("aria-current", target.value === `p${player.id}`);
  const location = element("span", "location");
  if (player.map) {
    const room = player.debugMap ? lang.debug : player.room;
    if (player.debugMap && debugMapIcon) location.append(gameIcon(debugMapIcon, lang.debug));
    else if (room) location.append(element("span", "room", room));
    if (room) location.append(":");
    const mapName = element("span", "colored map-name", player.map);
    mapName.style.setProperty("--user-color", player.mapColor);
    const side = element("span", "colored side", player.side);
    side.style.setProperty("--user-color", player.sideColor);
    location.append(mapName, side);
    if (player.mapIcon) location.append(gameIcon(player.mapIcon, player.map));
    const map = `${player.map} ${player.side} · ${room}`;
    location.title = player.installed ? `${lang.installed} · ${map}\n${player.sid}` : map;
  }
  row.append(identity, location, element("span", "ping", player.ping < 0 ? "" : `${player.ping}ms`));
  return row;
}

function renderPlayers() {
  const query = search.value.trim().toLowerCase();
  const content = document.createDocumentFragment();
  let count = 0;
  for (const group of groups) {
    const matches = group.players.filter(p => !query || [p.id, p.displayName, p.map, p.sid, p.room].some(x => x != null && String(x).toLowerCase().includes(query)));
    if (!matches.length) continue;
    count += matches.length;
    const header = element("div", "group");
    header.style.setProperty("--hue", (group.id * 137 + 205) % 360);
    header.append(element("b", "", `# ${group.name}`), element("span", "badge", matches.length));
    if (group.players.some(p => p.id === selfId)) header.append(element("small", "", lang.current));
    content.append(header);
    for (const player of matches) content.append(playerRow(player));
  }
  const focused = document.activeElement.closest(".row")?.dataset.id;
  roster.replaceChildren(content);
  if (focused) roster.querySelector(`[data-id="${focused}"]`)?.focus({ preventScroll: true });
  $("playerCount").textContent = query ? `${count} / ${players.size}` : count;
  $("noPlayers").hidden = count !== 0;
  $("noPlayers").querySelector("span").textContent = lang.none;
}
search.oninput = renderPlayers;

function lineFor(message) {
  const { kind, name, playerId, text, time, channelId, mentionsSelf, segments } = message;
  const line = element("div", `line ${kind}${mentionsSelf ? " mention" : ""}`);
  const date = new Date(time);
  const stamp = element("time", "", date.toTimeString().slice(0, 8));
  stamp.dateTime = time;
  stamp.title = date.toLocaleString();
  const content = element("div", "content");
  const channel = channels.find(c => c.id === channelId);
  if (channel) {
    if (channel.prefix) {
      const prefix = element("span", "inline-only colored", `${channel.prefix} `);
      prefix.style.setProperty("--user-color", channel.color);
      content.append(prefix);
    }
    content.append(element("span", channel.prefix ? "tag channel" : "tag", channel.name));
  } else if (kind === "private" || kind === "sent") {
    const incoming = kind === "private";
    content.append(element("span", "inline-only", `${incoming ? lang.from : lang.sent} `));
    content.append(element("span", "tag", `${incoming ? "↓" : "↑"} ${lang.private}`));
  } else if (kind === "emote") {
    content.append(element("span", "inline-only", `[${lang.emote}] `), element("span", "tag", lang.emote));
  }
  if (name && kind !== "server") {
    if (showAvatar) content.append(avatar(playerId, players.get(playerId)?.name || name));
    const author = element("b", "colored", name);
    author.style.setProperty("--user-color", message.color);
    content.append(author, element("span", "inline-only", ": "));
  }
  const messageText = element("span", "message-text");
  if (segments) {
    for (const part of segments) {
      const span = element("span", part.style & 4 ? "outline" : "", part.text);
      if (part.color !== "#FFFFFF") {
        span.classList.add("colored");
        span.style.setProperty("--user-color", part.color);
      }
      span.style.textDecoration = ["", "underline", "line-through", "underline line-through"][part.style & 3];
      messageText.append(span);
    }
  } else messageText.textContent = text;
  content.append(messageText);
  if (kind === "emote") content.title = text;
  line.append(stamp, content);
  return line;
}

function matches(message) {
  switch (filter.value) {
    case "all": return true;
    case "private": return message.kind === "private" || message.kind === "sent";
    case "emote": return message.kind === "emote";
    default: return filter.value === `c${message.channelId}`;
  }
}
function atEnd() { return log.scrollHeight - log.scrollTop - log.clientHeight < 30; }
function scrollToEnd() { log.scrollTop = log.scrollHeight; $("latest").hidden = true; }
$("latest").onclick = scrollToEnd;
log.onscroll = () => { $("latest").hidden = atEnd(); };
function updateCount() {
  $("messageCount").textContent = log.childElementCount;
  $("empty").hidden = log.childElementCount > 0;
}
function renderMessages() {
  log.replaceChildren(...messages.filter(matches).map(lineFor));
  updateCount();
  scrollToEnd();
}
filter.onchange = renderMessages;
function append(message) {
  const follow = atEnd();
  messages.push(message);
  if (messages.length > 150 && matches(messages.shift())) log.firstChild.remove();
  if (matches(message)) log.append(lineFor(message));
  updateCount();
  if (follow) scrollToEnd();
}

function showError(code) {
  feedback.textContent = feedback.title = code ? lang[code] : "";
}
function updateInput() {
  target.disabled = !session || !!pending;
  draft.disabled = target.disabled || !target.value;
  $("send").disabled = draft.disabled || !draft.value.trim();
  $("length").textContent = `${draft.value.length} / 64`;
  draft.style.height = "auto";
  draft.style.height = `${draft.scrollHeight + 2}px`;
}
target.onchange = () => { showError(); updateInput(); renderPlayers(); draft.focus(); };
draft.oninput = updateInput;
draft.onkeydown = event => {
  if (event.key === "Enter" && !event.shiftKey && !event.isComposing) {
    event.preventDefault();
    $("composer").requestSubmit();
  }
};
$("composer").onsubmit = event => {
  event.preventDefault();
  if ($("send").disabled || socket.readyState !== WebSocket.OPEN) return;
  const field = target.value.startsWith("p") ? "playerId" : "channelId";
  pending = ++requestId;
  socket.send(JSON.stringify({ type: "send", session, id: pending, [field]: Number(target.value.slice(1)), text: draft.value }));
  showError();
  updateInput();
};

function snapshot(data, status) {
  localize(data.language);
  session = data.session;
  selfId = data.selfId;
  statusIcons = data.statusIcons ?? [];
  debugMapIcon = data.debugMapIcon;
  showAvatar = data.showAvatar;
  channels = data.channels;
  messages = data.messages;
  pending = null;
  draft.value = search.value = "";
  $("connection").textContent = session ? lang.empty : lang[status];
  $("hint").textContent = session ? "" : status === "offline" ? lang.connect : lang.open;
  filter.replaceChildren(new Option(lang.all, "all"), ...channels.map(c => new Option(c.name, `c${c.id}`)), new Option(lang.private, "private"), new Option(lang.emote, "emote"));
  search.disabled = filter.disabled = !session;
  showError();
  updateGroups(data.groups, true);
  renderMessages();
}
function handle(data) {
  switch (data.type) {
    case "snapshot": snapshot(data, "offline"); break;
    case "players": updateGroups(data.groups); break;
    case "message": append(data.message); break;
    case "result":
      if (data.id !== pending) break;
      pending = null;
      if (!data.error) draft.value = "";
      showError(data.error);
      updateInput();
      draft.focus();
      break;
  }
}

const token = location.hash.slice(1) || sessionStorage.getItem("access");
if (location.hash) {
  history.replaceState(null, "", location.pathname);
  sessionStorage.setItem("access", token);
}
function disconnected(status) {
  snapshot({ language: root.lang === "zh-CN" ? "zhs" : "en", channels: [], messages: [], groups: [] }, status);
}
let retries = 0;
function connect() {
  socket = new WebSocket(`ws://${location.host}/ws`, ["miaonet.v1", `token.${token}`]);
  socket.onopen = () => { retries = 0; };
  socket.onmessage = event => handle(JSON.parse(event.data));
  socket.onclose = () => {
    disconnected("closed");
    if (retries++ < 4) setTimeout(connect, 1000 * retries);
  };
}
const ready = /^[0-9a-f]{64}$/i.test(token);
disconnected(ready ? "connecting" : "closed");
if (ready) connect();
