const $ = id => document.getElementById(id);
const closed = new Set();     // 收合的資料夾
let tree = { folders: [], macros: [] };
let selected = null;
let dragged = false;

function log(text) {
  $("log").textContent += text + "\n";
  if (!$("log").checkVisibility() && text.includes("失敗")) toast(text);    // 看不到日誌時，失敗訊息還是要看得到
  $("log").scrollTop = $("log").scrollHeight;
}
// 執行一個動作，出錯就提示，最後更新畫面
async function act(work) {
  try { await work(); } catch (error) { await notice(error.message); }
  await refresh();
}
const allMacros = () => tree.macros.concat(...tree.folders.map(f => f.macros));

function element(tag, className, text) {
  const node = document.createElement(tag);
  node.className = className;
  node.textContent = text ?? "";
  return node;
}
function iconButton(text, title, action) {
  const button = element("button", "icon", text);
  button.title = title;
  button.onpointerdown = event => event.stopPropagation();
  button.onclick = event => { event.stopPropagation(); action(); };
  return button;
}
// 啟用圓圈。state 是 "running" 或 "recording" 時改成燈號顏色
function checkbox(checked, title, action, state) {
  const cell = element("span", "on");
  if (state) title = (state === "running" ? "執行中" : "錄製中");
  cell.title = title;
  const box = document.createElement("input");
  box.type = "checkbox";
  box.className = state || "";
  box.setAttribute("aria-label", title);
  box.checked = checked;
  box.onpointerdown = event => event.stopPropagation();
  cell.onclick = box.onclick = event => event.stopPropagation();
  box.onchange = () => action(box.checked);
  cell.append(box);
  return cell;
}

// 左側線條顏色。存在 config.json 的 lineColors：{ "folder:名稱" 或 "macro:名稱": 0～8 }，8 是灰色
const COLOR_NAMES = ["陶土", "杏黃", "芥末", "苔綠", "青瓷", "霧藍", "靛紫", "豆沙", "灰"];
let colors = {};
listeners.colors = saved => { colors = saved; render(); };

function setColor(key, color) {
  if (color === undefined) delete colors[key]; else colors[key] = color;
  call("setConfig", { lineColors: colors }).catch(error => notice(error.message));
  render();
}
// 改名或搬移後，顏色跟著走
function moveColor(from, to) {
  if (from === to || !(from in colors)) return;
  const color = colors[from];
  delete colors[from];
  setColor(to, color);
}

function openPalette(key, current, x, y) {
  const box = $("palette");
  box.replaceChildren(...COLOR_NAMES.map((name, i) => {
    const swatch = element("button", i === current ? "chosen" : "");
    swatch.title = name;
    swatch.setAttribute("aria-label", name);
    swatch.style.background = `var(--c${i})`;
    swatch.onclick = () => { box.hidePopover(); setColor(key, i); };
    return swatch;
  }));
  box.showPopover();
  box.style.left = x + 10 + "px";
  box.style.top = Math.max(8, Math.min(y - 12, innerHeight - box.offsetHeight - 8)) + "px";
}

// 列的左邊線條，點一下換顏色
function stripe(row, key, fallback) {
  const color = colors[key] ?? fallback;
  const button = element("button", "stripe");
  button.title = "點一下換顏色";
  button.setAttribute("aria-label", button.title);
  button.onpointerdown = event => event.stopPropagation();
  button.onclick = event => { event.stopPropagation(); openPalette(key, color, event.clientX, event.clientY); };
  row.style.setProperty("--stripe", `var(--c${color})`);
  row.prepend(button);
}

// 在原地改名：把 node 換成輸入框。Enter 或點別的地方確定，Esc 取消
function editName(node, text, rename) {
  const input = element("input", "rename");
  input.value = text;
  input.spellcheck = false;
  input.onpointerdown = input.onclick = e => e.stopPropagation();
  let cancelled = false;
  input.onkeydown = e => {
    if (e.isComposing) return;
    if (e.key === "Escape") cancelled = true;
    if (e.key === "Escape" || e.key === "Enter") { e.preventDefault(); input.blur(); }
  };
  input.onblur = () => {
    const next = input.value.trim();
    input.replaceWith(node);
    if (!cancelled && next && next !== text) act(() => rename(next));
  };
  node.replaceWith(input);
  input.focus();
  input.select();
}

// 左側：點兩下文字才改名。自己記時間，因為第一下選取後清單會重畫
let lastClick = { key: "", time: 0 };
function nameCell(key, text, rename, single) {
  const span = element("span", "name", text);
  span.title = text;
  span.onclick = event => {
    event.stopPropagation();
    if (dragged) return;
    const twice = lastClick.key === key && event.timeStamp - lastClick.time < 500;
    lastClick = { key, time: event.timeStamp };
    if (twice) editName(span, text, rename); else single?.();
  };
  return span;
}

async function renameMacro(oldId, next) {
  const id = await call("rename", oldId, next);
  moveColor("macro:" + oldId, "macro:" + id);
  if (selected === oldId) selected = id;
}

// 右側標題：點一下就能改名
function showTitle(macro) {
  const title = $("title");
  if (title.querySelector("input")) return;      // 正在輸入
  if (!macro) { title.textContent = "請選擇巨集"; return; }
  const span = element("span", "", macro.name);
  span.title = "點一下改名";
  span.onclick = () => editName(span, macro.name, next => renameMacro(macro.id, next));
  title.replaceChildren(span);
}

function folderRow(folder) {
  const row = element("div", "row folder");
  row.dataset.folder = folder.name;
  const name = nameCell("folder:" + folder.name, folder.name, async next => {
    await call("renameFolder", folder.name, next);
    moveColor("folder:" + folder.name, "folder:" + next);
  });
  const del = element("span", "del");
  del.append(iconButton("×", "刪除資料夾", async () => {
    if (await askDelete(`刪除資料夾「${folder.name}」？裡面的巨集會移到最外層。`))
      act(async () => { await call("deleteFolder", folder.name); setColor("folder:" + folder.name); });
  }));
  row.append(
    element("span", "fold", closed.has(folder.name) ? "▸" : "▾"),
    name,
    element("span", "key"),
    checkbox(folder.macros.length > 0 && folder.macros.every(m => m.enabled), "啟用資料夾裡的檔案，快捷鍵才會生效",
      value => act(() => call("enableFolder", folder.name, value)),
      folder.macros.some(m => m.running) ? "running" : folder.macros.some(m => m.recording) ? "recording" : ""),
    del);
  row.onclick = () => {
    closed.has(folder.name) ? closed.delete(folder.name) : closed.add(folder.name);
    render();
  };
  return row;
}

// 左側的快捷鍵：點一下直接按新的按鍵
function keyCell(macro) {
  const input = Editor.keyInput(macro.hotkey, async value => {
    try { await call("hotkey", macro.id, value); } catch (error) { await notice(error.message); }
    await refresh();
  }, true);
  input.classList.add("key");
  input.placeholder = "⌨ 快捷鍵";
  input.title = macro.hotkey ? `快捷鍵：${macro.hotkey}` : "快捷鍵";
  input.setAttribute("aria-label", input.title);
  input.onpointerdown = input.onclick = event => event.stopPropagation();
  return input;
}

function macroRow(macro, folder) {
  const row = element("div", "row macro" + (macro.id === selected ? " selected" : ""));
  row.dataset.folder = folder;
  const del = element("span", "del");
  del.append(iconButton("×", "刪除", async () => {
    if (await askDelete(`刪除巨集「${macro.name}」？`))
      act(async () => { await call("delete", macro.id); setColor("macro:" + macro.id); });
  }));
  row.append(
    element("span", "fold"),      // 和資料夾的 ▾ 佔一樣寬，✎ 才會對齊
    nameCell("macro:" + macro.id, macro.name, next => renameMacro(macro.id, next), () => { selected = macro.id; refresh(); }),
    keyCell(macro),
    checkbox(macro.enabled, "啟用檔案，快捷鍵才會生效", value => {
      if (value) selected = macro.id;     // 打勾時跳到這個巨集，取消時不跳
      act(() => call("enable", macro.id, value));
    },
      macro.running ? "running" : macro.recording ? "recording" : ""),
    del);
  row.onpointerdown = event => startDrag(event, macro);
  row.onclick = () => { if (!dragged) { selected = macro.id; refresh(); } };
  return row;
}

// 拖拉巨集到資料夾，或拖到最外層
function startDrag(event, macro) {
  if (event.button !== 0) return;
  const startY = event.clientY;
  let over = null;
  dragged = false;
  const target = e => document.elementFromPoint(e.clientX, e.clientY)?.closest("[data-folder]");
  const move = e => {
    dragged ||= Math.abs(e.clientY - startY) > 6;
    over?.classList.remove("over");
    over = dragged ? target(e) : null;
    over?.classList.add("over");
  };
  const up = e => {
    removeEventListener("pointermove", move);
    removeEventListener("pointerup", up);
    over?.classList.remove("over");
    const drop = dragged && target(e);
    if (drop) act(async () => {
      const id = await call("move", macro.id, drop.dataset.folder);
      moveColor("macro:" + macro.id, "macro:" + id);
      if (selected === macro.id) selected = id;
    });
  };
  addEventListener("pointermove", move);
  addEventListener("pointerup", up);
}

// 新增：直接在清單裡打名稱，Enter 才建立，Esc 取消
let draft = null;
function startDraft(isFolder) {
  const row = element("div", "row draft");
  const input = document.createElement("input");
  input.placeholder = isFolder ? "資料夾名稱" : "巨集名稱";
  input.setAttribute("aria-label", input.placeholder);
  input.spellcheck = false;
  row.append(element("span", "fold", isFolder ? "▾" : ""), input);
  let busy = false;
  const close = () => { draft = null; row.remove(); };
  input.onkeydown = async event => {
    if (event.isComposing) return;     // 輸入法選字中的 Enter、Esc 不算
    if (event.key === "Escape") { event.preventDefault(); close(); render(); return; }
    if (event.key !== "Enter") return;
    event.preventDefault();
    const name = input.value.trim();
    if (!name || busy) return;
    busy = true;
    try {
      if (isFolder) await call("createFolder", name);
      else selected = await call("create", "", name);
      close();
      await refresh();
    } catch (error) {
      await notice(error.message);     // 例如名稱重複：留著讓人修改
      input.focus();
      input.select();
    }
    busy = false;
  };
  draft = { row, input, isFolder };
  render();
  input.focus();
  row.scrollIntoView({ block: "nearest" });
}

// 清單最下面的「＋」：按了選要新增巨集或資料夾
let adding = false;
function addRow() {
  const row = element("div", "addrow");
  const button = (text, action) => {
    const node = element("button", "", text);
    node.onclick = action;
    return node;
  };
  const choose = next => { adding = false; render(); next?.(); };
  if (adding) row.append(button("新增巨集", () => choose(() => startDraft(false))),
    button("新增資料夾", () => choose(() => startDraft(true))), button("取消", () => choose()));
  else row.append(button("＋", () => { adding = true; render(); }));
  return row;
}

function render() {
  if (document.activeElement?.matches("#list .keybox, #list .draft input, #list .rename")) return;     // 正在輸入，先不重畫
  const rows = [];
  tree.folders.forEach((folder, index) => {
    const group = [folderRow(folder)];
    if (!closed.has(folder.name)) group.push(...folder.macros.map(m => macroRow(m, folder.name)));
    // 同一個資料夾用同一個顏色，還沒選過的依順序輪流
    for (const row of group) stripe(row, "folder:" + folder.name, index % 8);
    rows.push(...group);
  });
  const loose = tree.macros.map(m => {
    const row = macroRow(m, "");
    stripe(row, "macro:" + m.id, 8);       // 沒有資料夾的預設灰色
    return row;
  });
  if (draft?.isFolder) rows.push(draft.row);
  rows.push(...loose);
  if (draft && !draft.isFolder) rows.push(draft.row);
  $("list").replaceChildren(...rows, addRow());
}

async function refresh() {
  try {
    tree = await call("list");
    const macro = allMacros().find(m => m.id === selected);
    render();
    showTitle(macro);
    if (!macro) { selected = null; Editor.clear(); return; }
    const data = await call("get", macro.id);
    if (selected === macro.id) Editor.render(macro.id, data, macro.running, macro.recording);
  } catch (error) { log(error.message); }
}

$("splitter").onpointerdown = event => {
  const bar = event.target;
  bar.setPointerCapture(event.pointerId);
  bar.onpointermove = e => $("side").style.width = Math.min(Math.max(e.clientX, 240), innerWidth - 400) + "px";
  bar.onpointerup = () => bar.onpointermove = null;
};

// 標題列的縮到最小、最大化、關閉
for (const button of document.querySelectorAll(".win button"))
  button.onclick = () => call("window", button.value);

// 在沒有作用的地方按住左鍵拖動視窗，連點兩下最大化／還原
let press = null;
function blank(event) {
  const node = event.target;
  if (node.closest("button, input, select, .row, .handle, .grip, #splitter, #log, #palette")) return false;
  // 按在捲軸上不算
  return !(node.scrollHeight > node.clientHeight && node.clientHeight && event.offsetX >= node.clientWidth);
}
addEventListener("mousedown", event => {
  press = null;
  if (event.button !== 0 || !blank(event)) return;
  if (event.detail === 2) call("window", "max");
  else press = { x: event.screenX, y: event.screenY };
});
addEventListener("mousemove", event => {
  if (!press || !(event.buttons & 1)) return;
  if (Math.hypot(event.screenX - press.x, event.screenY - press.y) < 5) return;
  press = null;
  call("window", "drag");
});
addEventListener("mouseup", () => press = null);

listeners.log = log;
listeners.changed = refresh;
refresh();
