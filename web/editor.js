// 右側的指令編輯器
const Editor = (() => {
  let id = null, data = null, locked = false, shown = "", addType = "key";
  const ACTIONS = {
    key: { tap: "按下彈起", down: "按下", up: "彈起" },
    mouse: { tap: "按下彈起", down: "按下", up: "彈起", move: "移動", current_click: "點目前位置", right_tap: "右鍵", right_down: "右鍵按下", right_up: "右鍵彈起" }
  };
  const TYPES = { key: "鍵盤", mouse: "滑鼠", wait: "等待", repeat_range: "範圍重複", check: "判定執行" };
  const SPEEDS = [0.25, 0.5, 0.75, 1, 1.25, 1.5, 2, 3];
  let customSpeed = null;    // 選了「自訂」的巨集
  const SIMILAR = { text: 80, color: 90, image: 95 };    // 預設相似度，要和 Vision.cs 一樣

  // 舊格式轉成新格式（只有使用者修改那一列時才寫回檔案）
  function normal(c) {
    const n = { ...c };
    if (n.type === "click") { n.type = "mouse"; if (!n.action) { n.action = "tap"; n.duration = 0.05; } }
    if (n.type === "move") { n.type = "mouse"; n.action = "move"; }
    if (n.type === "key" && !n.action) { n.action = "tap"; n.duration = (n.hold_ms ?? 120) / 1000; delete n.hold_ms; }
    if (n.type === "mouse") n.action ||= "tap";
    return n;
  }

  async function save() {
    shown = "";
    try { await call("save", id, data); } catch (error) { notice(error.message); }
    await refresh();
  }
  function edit(index, change) {
    const command = normal(data.commands[index]);
    change(command);
    data.commands[index] = command;
    save();
  }

  function select(options, value, action) {
    const node = element("select", "");
    for (const [key, text] of Object.entries(options)) node.add(new Option(text, key));
    node.value = value;
    node.onchange = () => action(node.value);
    return node;
  }
  function number(value, action, min = 0) {
    const node = element("input", "num");
    node.type = "number";
    node.value = value;
    node.onchange = () => {
      const next = Number(node.value);
      if (node.value === "" || !Number.isFinite(next) || next < min) node.value = value;
      else action(next);
    };
    return node;
  }
  const label = text => element("span", "", text);

  // 按鍵欄：按下鍵盤直接輸入，支援組合鍵
  function keyName(code) {
    if (/^Key[A-Z]$/.test(code) || /^Digit\d$/.test(code)) return code.slice(-1);
    if (/^F([1-9]|1[0-2])$/.test(code)) return code;
    if (/^(Shift|Control|Alt)/.test(code)) return code.startsWith("Shift") ? "SHIFT" : code.startsWith("Alt") ? "ALT" : "CTRL";
    return { Backspace: "BACKSPACE", Tab: "TAB", Enter: "ENTER", NumpadEnter: "ENTER", Escape: "ESC", Space: "SPACE",
      ArrowLeft: "LEFT", ArrowUp: "UP", ArrowRight: "RIGHT", ArrowDown: "DOWN", Delete: "DELETE" }[code];
  }
  function keyInput(value, action, hotkey) {
    const node = element("input", "keybox");
    node.readOnly = true;
    node.value = value || "";
    let keys = [];
    node.onfocus = () => { keys = []; node.value = "請按鍵…"; call("suspend", true); };
    node.onblur = () => { node.value = value || ""; call("suspend", false); };
    node.onkeydown = event => {
      event.preventDefault();
      // 設定快捷鍵時：Esc 取消，Backspace 清除
      if (hotkey && !keys.length && !event.ctrlKey && !event.altKey && !event.shiftKey
        && (event.code === "Escape" || event.code === "Backspace")) {
        node.blur();
        if (event.code === "Backspace") action("");
        return;
      }
      const name = keyName(event.code);
      if (name && !keys.includes(name)) keys.push(name);
      if (keys.length) node.value = keys.join("+");
    };
    node.onkeyup = event => {
      event.preventDefault();
      if (keys.length) { const result = keys.join("+"); keys = []; node.blur(); action(result); }
    };
    return node;
  }

  // ---- 範圍重複 ----
  const isRange = c => c.type === "repeat_range" || c.type === "check";
  // 這個範圍最多能包含幾列（到下一個範圍重複或結尾）
  function limit(list, index) {
    let end = index + 1;
    while (end < list.length && !isRange(list[end])) end++;
    return end - index - 1;
  }
  const size = (list, i) => Math.min(list[i].range_count || 0, limit(list, i));
  function clamp() {
    data.commands.forEach((c, i) => { if (isRange(c)) c.range_count = size(data.commands, i); });
  }

  // 移動（to 是拿掉之後的插入位置）或刪除（to 是 null），並修正範圍數量
  // join：移動後要加入的範圍（沒有就是 null）
  function relocate(from, to, join = null) {
    const list = data.commands;
    const ranges = list.filter(isRange).map(c => ({ c, at: list.indexOf(c), count: size(list, list.indexOf(c)) }));
    for (const r of ranges) if (from > r.at && from <= r.at + r.count) r.count--;
    const [moved] = list.splice(from, 1);
    if (to !== null) {
      for (const r of ranges) if (r.c === join && !isRange(moved)) r.count++;
      list.splice(to, 0, moved);
      if (!isRange(moved)) retake(to);
    }
    ranges.forEach(r => r.c.range_count = r.count);
    clamp();
    save();
  }

  // ---- 一次錄下來的指令（take 相同） ----
  // 拖進框裡就算進那一段，拖出去就拿掉標記
  function retake(at) {
    const list = data.commands, moved = list[at], near = [list[at - 1]?.take, list[at + 1]?.take];
    if (near[0] && near[0] === near[1]) moved.take = near[0];
    else if (!near.includes(moved.take) && list.some(c => c !== moved && c.take === moved.take)) delete moved.take;
  }
  function removeRows(from, count) {
    const list = data.commands;
    list.forEach((c, i) => {
      if (!isRange(c)) return;
      const length = size(list, i);
      let inside = 0;
      for (let n = i + 1; n <= i + length; n++) if (n >= from && n < from + count) inside++;
      c.range_count = length - inside;
    });
    list.splice(from, count);
    clamp();
    save();
  }
  // 把同一段錄製的列包進一個框
  function takes(rows) {
    const nodes = [];
    for (let i = 0; i < rows.length;) {
      const take = data.commands[i].take;
      if (!take) { nodes.push(rows[i++]); continue; }
      let end = i + 1;
      while (end < rows.length && data.commands[end].take === take) end++;
      const from = i, count = end - i;
      const box = element("div", "take"), head = element("div", "takehead");
      const remove = element("button", "", "刪除這段錄製");
      remove.onclick = async () => {
        const target = data;
        const yes = await askDelete(`要刪除這段錄製嗎？\n共 ${count} 個指令，刪除後無法復原。`);
        if (yes && data === target && !locked) removeRows(from, count);    // 等待時內容變了就不刪
      };
      head.append(label(`錄製內容（${count} 個指令）`), remove);
      box.append(head, ...rows.slice(i, end));
      nodes.push(box);
      i = end;
    }
    return nodes;
  }

  // 滑鼠位置對應到哪裡：
  //   index 放開後插在第幾列前面、join 要加入的範圍（null 是不加入）、mark 要標示的元素、side 標示的位置
  function place(e) {
    const list = data.commands, rows = [...$("detail").querySelectorAll(".command")];
    if (!rows.length) return null;
    const last = rows[rows.length - 1];
    // 清單下面的空白處：放到最後面，不屬於任何範圍
    if (e.clientY > last.getBoundingClientRect().bottom)
      return { index: rows.length, join: null, mark: last, side: "bottom" };
    const hit = document.elementFromPoint(e.clientX, e.clientY);
    const row = hit?.closest(".command");
    if (!row) return null;
    const target = Number(row.dataset.index), command = list[target];
    const range = list.find((c, i) => isRange(c) && target >= i && target <= i + size(list, i)) || null;
    const grip = row.querySelector(".grip");
    // 範圍底部的「拖拉調整範圍」：放在這裡是移出範圍；範圍還是空的時候是加入
    if (grip && hit.closest(".grip"))
      return { index: target + 1, join: size(list, list.indexOf(range)) ? null : range, mark: grip, side: "bottom" };
    const box = row.getBoundingClientRect();
    const bottom = grip ? grip.getBoundingClientRect().top : box.bottom;
    const after = e.clientY > (box.top + bottom) / 2;
    // 放在「範圍重複」這一列的上半，是放到整個範圍前面
    const join = isRange(command) && !after ? null : range;
    return { index: target + (after ? 1 : 0), join, mark: row, side: after ? "bottom" : "top" };
  }

  // 共用的拖拉。找位置用 find，放開時把結果交給 done
  function drag(event, kind, find, done) {
    if (locked || event.button !== 0) return;
    event.preventDefault();
    let mark = null;
    const clean = () => mark?.classList.remove("over", "top", "bottom");
    const move = e => {
      clean();
      const spot = find(e);
      mark = spot?.mark;
      mark?.classList.add("over", spot.side);
    };
    const end = e => {
      removeEventListener("pointermove", move);
      removeEventListener("pointerup", end);
      removeEventListener("pointercancel", end);
      clean();
      document.body.classList.remove(kind);
      const spot = e.type === "pointerup" && find(e);
      if (spot) done(spot);
    };
    document.body.classList.add(kind);
    addEventListener("pointermove", move);
    addEventListener("pointerup", end);
    addEventListener("pointercancel", end);
  }

  // ---- 判定執行 ----
  // 框選的按鈕：有內容就上色，滑鼠移上去顯示框到的畫面
  function peek(index, kind, title, picture, note, apply, color) {
    const box = element("span", "peek");
    const button = element("button", "swatch" + (picture || color ? " set" : ""));
    button.append(element("i", ""), title);
    if (color) button.firstChild.style.background = color;
    button.onclick = async () => {
      try {
        const result = await call("grab", id, kind);
        if (result) edit(index, n => apply(n, result));
      } catch (error) { notice(error.message); }
    };
    const tip = element("span", "tip");
    if (picture) {
      const image = element("img", "");
      image.src = "data:image/png;base64," + picture;
      tip.append(image);
    }
    tip.append(element("span", "", note));
    box.append(button, tip);
    return box;
  }
  function checkFields(row, c, i, set) {
    const mode = c.mode || "text", area = c.region;
    row.append(select({ text: "文字", color: "顏色", image: "圖片" }, mode,
      value => edit(i, n => { n.mode = value; n.similarity = SIMILAR[value]; })));
    const where = area ? `X ${area.x}，Y ${area.y}，寬 ${area.w}，高 ${area.h}` : "";
    // 圖片只要框一次，位置和截圖一起存。文字和顏色只需要範圍
    if (mode !== "image") row.append(peek(i, "region", "範圍", area?.preview,
      area ? "判定範圍：" + where : "還沒框選判定範圍",
      (n, result) => { n.region = result; delete n.image; }));
    if (mode === "text") {
      const text = element("input", "wanted");
      text.value = c.text || "";
      text.placeholder = "要判定的文字";
      text.onchange = () => set("text", text.value);
      row.append(text);
    } else if (mode === "color")
      row.append(peek(i, "color", "顏色", null, c.color || "還沒選顏色", (n, result) => n.color = result.color, c.color));
    else {
      row.append(peek(i, "image", "框選圖片", c.image,
        !c.image ? "還沒框選" : c.anywhere ? "在整個畫面裡找這張圖" : "這個位置要是這個樣子：" + where,
        (n, result) => { n.region = result.region; n.image = result.image; }));
      const anywhere = element("label", "anywhere"), box = element("input", "");
      box.type = "checkbox";
      box.checked = !!c.anywhere;
      box.onchange = () => edit(i, n => { if (box.checked) n.anywhere = true; else delete n.anywhere; });
      anywhere.title = "圖片會出現在不同位置時才勾。會比較慢";
      anywhere.append(box, "位置會移動");
      row.append(anywhere);
    }
    const test = element("button", "", "測試");
    test.title = "照現在的畫面判定一次";
    test.onclick = async () => {
      try { await notice(await call("testCheck", id, c)); } catch (error) { notice(error.message); }
    };
    row.append(label("相似度"), number(c.similarity ?? SIMILAR[mode], v => set("similarity", Math.min(100, Math.round(v))), 1),
      label("%"), test);
  }

  function commandRow(raw, i) {
    const c = normal(raw);
    const row = element("div", "command");
    row.dataset.index = i;
    const handle = element("span", "handle", "⠿");
    handle.onpointerdown = event => drag(event, "moving", place, ({ index, join }) => {
      const to = index > i ? index - 1 : index;
      const from = data.commands.find((c, n) => isRange(c) && i > n && i <= n + size(data.commands, n)) || null;
      if (to !== i || (!isRange(raw) && join !== from)) relocate(i, to, join);
    });
    row.append(handle, element("span", "type", `${i + 1}. ${TYPES[c.type] || c.type}`));

    const set = (key, value) => edit(i, n => n[key] = value);
    const time = (key, fallback) => row.append(
      number(Math.round((c[key] ?? fallback) * 1000), v => set(key, v / 1000)), label("毫秒"));

    if (c.type === "key" || c.type === "mouse") {
      row.append(select(ACTIONS[c.type], c.action, value => edit(i, n => {
        n.action = value;
        if (n.type === "mouse" && ["tap", "down", "move", "right_tap", "right_down"].includes(value)) { n.x ??= 0; n.y ??= 0; }
        if (value === "right_tap") n.duration ||= 0.05;
      })));
      if (c.type === "key") row.append(keyInput(c.key, v => set("key", v)));
      else if (["tap", "down", "move", "right_tap", "right_down"].includes(c.action)) {
        const target = element("button", "", "⊙");
        target.title = "在畫面上選座標（Esc 取消）";
        target.onclick = () => pick(i);
        row.append(label("X"), number(c.x ?? 0, v => set("x", Math.round(v)), -Infinity),
          label("Y"), number(c.y ?? 0, v => set("y", Math.round(v)), -Infinity), target);
      }
      if (["tap", "down", "right_tap", "right_down"].includes(c.action)) time("duration", 0);
    } else if (c.type === "wait") time("seconds", 0);
    else if (c.type === "check") { row.classList.add("check"); checkFields(row, c, i, set); }
    else if (isRange(c)) row.append(label("下面"), label(String(size(data.commands, i))),
      label("列，重複"), number(c.count ?? 1, v => set("count", Math.round(v))), label("次"));

    const note = element("input", "note");
    note.placeholder = "備註";
    note.value = c.note || "";
    note.onchange = () => set("note", note.value);
    const remove = element("button", "icon", "×");
    remove.onclick = () => relocate(i, null);
    row.append(note, remove);
    return row;
  }

  function commandList() {
    const rows = data.commands.map(commandRow);
    data.commands.forEach((c, i) => {
      if (!isRange(c)) return;
      const count = size(data.commands, i);
      for (let n = i; n <= i + count; n++) rows[n].classList.add("inrange");
      const grip = element("div", "grip" + (count ? "" : " empty"));
      grip.onpointerdown = event => drag(event, "resizing", place, ({ index }) => {
        c.range_count = Math.max(0, Math.min(index - 1 - i, limit(data.commands, i)));
        save();
      });
      rows[i + count].append(grip);
    });
    return takes(rows);
  }

  function settings() {
    const first = element("div", "settings"), second = element("div", "settings");
    const set = (key, value) => { data[key] = value; save(); };
    const mode = data.execution_mode || "background";
    first.append(label("執行模式"), select({ background: "背景執行", foreground: "前景執行" }, mode, v => set("execution_mode", v)));
    if (mode === "background") {
      const current = data.window_title || "";
      const list = select({ [current]: current || "請選擇" }, current, v => set("window_title", v));
      list.classList.add("windows");
      const load = async () => {
        if (document.activeElement === list) return;
        const titles = await call("windows");
        list.replaceChildren(...[...new Set([current, ...titles])].map(t => new Option(t || "請選擇", t)));
        list.value = current;
      };
      list.onpointerenter = load;
      load();
      first.append(label("目標視窗"), list);
    }
    const repeat = { mode: "once", interval: 30, ...data.repeat };
    const update = (key, value) => set("repeat", { ...repeat, [key]: value });
    second.append(label("執行方式"), select({ once: "單次", interval: "間隔重複", loop: "無限循環", timed: "限時" },
      repeat.mode, v => update("mode", v)));
    if (repeat.mode === "interval" || repeat.mode === "timed")
      second.append(number(repeat.interval, v => update("interval", v)), label("秒"));

    // 執行速度：下拉選單，「自訂」時多一個輸入框（0.1～100 倍）
    const speed = data.speed ?? 1;
    const custom = customSpeed === id || !SPEEDS.includes(speed);
    const options = [...SPEEDS.map(v => [v, "x" + v]), ["custom", "自訂"]];
    const list = element("select", "");
    for (const [value, text] of options) list.add(new Option(text, value));
    list.value = custom ? "custom" : speed;
    list.onchange = () => {
      if (list.value === "custom") { customSpeed = id; shown = ""; refresh(); }
      else { customSpeed = null; set("speed", Number(list.value)); }
    };
    second.append(label("執行速度"), list);
    if (custom) second.append(label("x"),
      number(speed, v => set("speed", Math.min(100, Math.max(0.1, v))), -Infinity));
    return [first, second];
  }

  async function pick(index) {
    try {
      const point = await call("pick", id);
      if (point) edit(index, n => { n.x = point.x; n.y = point.y; });
    } catch (error) { notice(error.message); }
  }

  function adder(running, recording) {
    const bar = element("div", "settings adder");
    const add = element("fieldset", "add");
    add.disabled = locked;
    const type = select(TYPES, addType, value => addType = value);
    const button = element("button", "", "＋ 新增指令");
    button.onclick = () => {
      data.commands.push({
        key: { type: "key", key: "SPACE", action: "tap", duration: 0.05, note: "" },
        mouse: { type: "mouse", x: 0, y: 0, action: "tap", duration: 0.05, note: "" },
        wait: { type: "wait", seconds: 0.5, note: "" },
        repeat_range: { type: "repeat_range", count: 2, range_count: 0, note: "" },
        check: { type: "check", mode: "text", text: "", similarity: SIMILAR.text, range_count: 0, note: "" }
      }[type.value]);
      save();
    };
    add.append(type, button);
    const record = element("button", "record" + (recording ? " active" : ""));
    record.append(element("i", ""), recording ? "停止錄製" : "錄製");
    record.disabled = running;
    record.onclick = () => act(() => call(recording ? "stopRecord" : "record", id));
    // 最右邊：燈號、狀態、執行／停止（同一顆按鈕）
    const box = element("div", "runbox");
    const light = element("span", recording ? "recording" : running ? "running" : data.enabled ? "enabled" : "");
    light.id = "light";
    const toggle = element("button", running ? "stop" : "green", running ? "停止" : "執行");
    toggle.disabled = recording;
    const stop = () => act(() => call("stop", id));
    if (running) {
      // 按下滑鼠就停止：巨集打字時 click 可能被打斷。detail 為 0 是用鍵盤按的
      toggle.onpointerdown = stop;
      toggle.onclick = event => { if (!event.detail) stop(); };
    } else toggle.onclick = () => act(() => call("run", id));
    box.append(light, label(recording ? "錄製中" : running ? "執行中" : data.enabled ? "已啟用" : "未啟用"), toggle);
    bar.append(label("指令列表"), add, record, box);
    return bar;
  }

  function render(nextId, next, running, recording) {
    const stamp = JSON.stringify([nextId, next, running, recording]);
    if (stamp === shown) return;     // 沒變就不重畫，避免打字被打斷
    shown = stamp;
    // 記住目前選到的欄位，重畫後放回去
    const fields = () => [...$("detail").querySelectorAll("input, select")];
    const focused = id === nextId ? fields().indexOf(document.activeElement) : -1;
    id = nextId; data = next; locked = running || recording;
    data.commands ||= [];
    const top = element("fieldset", ""), list = element("fieldset", "commands");
    top.disabled = list.disabled = locked;
    top.append(...settings());
    list.append(...commandList());
    $("detail").replaceChildren(top, adder(running, recording), list);
    fields()[focused]?.focus();
  }
  function clear() { shown = ""; $("detail").replaceChildren(); }
  return { render, clear, keyInput };
})();
