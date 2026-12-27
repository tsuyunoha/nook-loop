// 設定面板。設定存在 Data/config.json
(() => {
  const $ = id => document.getElementById(id);
  const fonts = [["noto-sans-tc", "思源黑體"], ["noto-serif-tc", "思源宋體"], ["chocolate-classical-sans", "朱古力黑體"],
    ["cactus-classical-serif", "仙人掌明體"], ["chiron-goround-tc", "昭源環方"], ["huninn", "粉圓體"],
    ["lxgw-wenkai-tc", "霞鶩文楷"], ["iansui", "芫荽"], ["system", "系統字型"]];
  const themes = [["night", "松影"], ["sea", "深海"], ["paper", "米紙"], ["celadon", "青瓷"]];
  const defaults = { theme: "night", font: "chiron-goround-tc", zoom: 100, show_log: false };
  const faces = new Map();      // 匯入的字體檔名 → 字型名稱
  let settings = { ...defaults }, own = [];

  const button = (text, onclick) => Object.assign(document.createElement("button"), { textContent: text, onclick });

  // 舊版設定換成新的
  function upgrade(s) {
    const next = { ...defaults, ...s };
    next.theme = { dark: "night", light: "celadon" }[next.theme] || next.theme;
    return next;
  }

  async function loadFont(file) {
    if (!faces.has(file)) {
      const data = await call("fontData", file);
      const family = "own-" + faces.size;
      const face = new FontFace(family, Uint8Array.from(atob(data), c => c.charCodeAt(0)));
      document.fonts.add(await face.load());
      faces.set(file, family);
    }
    return faces.get(file);
  }

  async function apply() {
    const root = document.documentElement, s = settings;
    root.dataset.theme = themes.some(t => t[0] === s.theme) ? s.theme : "night";
    root.style.fontSize = s.zoom * 0.225 + "px";
    $("size").value = s.zoom;
    $("sizeValue").textContent = s.zoom + "%";
    $("log").hidden = !s.show_log;
    $("log").scrollTop = $("log").scrollHeight;
    $("logToggle").textContent = s.show_log ? "隱藏執行日誌" : "顯示執行日誌";
    for (const b of document.querySelectorAll("#themes button")) b.classList.toggle("picked", b.dataset.theme === root.dataset.theme);
    for (const b of document.querySelectorAll("#fonts button, #ownFonts > div"))
      b.classList.toggle("picked", b.dataset.font === s.font);

    let family = s.font === "system" ? "" : s.font;
    if (s.font.startsWith("own:")) {
      const file = s.font.slice(4);
      try { family = own.includes(file) ? await loadFont(file) : defaults.font; }
      catch (error) { family = defaults.font; toast("字體載入失敗：" + file); }
    }
    if (settings.font !== s.font) return;     // 載入中又換了別的
    if (family) root.style.setProperty("--family", `"${family}"`);
    else root.style.removeProperty("--family");
  }

  async function change(changes) {
    settings = { ...settings, ...changes };
    apply();
    try { await call("setConfig", changes); } catch (error) { notice(error.message); }
  }

  function renderOwn() {
    $("ownFonts").replaceChildren(...own.map(file => {
      const row = document.createElement("div");
      row.dataset.font = "own:" + file;
      const name = file.replace(/\.[^.]+$/, "");
      row.append(button(name, () => change({ font: "own:" + file })), button("×", async () => {
        if (!await ask(`移除字體「${name}」？`)) return;
        try { await call("removeFont", file); } catch (error) { return notice(error.message); }
        own = own.filter(f => f !== file);
        renderOwn();
        if (settings.font === "own:" + file) change({ font: defaults.font }); else apply();
      }));
      return row;
    }));
  }

  async function load() {
    const config = await call("config");
    settings = upgrade(config.settings);
    settings.show_log = false;      // 執行日誌每次開啟都先關著
    own = config.fonts;
    listeners.colors?.(config.settings.lineColors || {});
    $("version").textContent = "版本 " + config.version;
    renderOwn();
    await apply();
  }

  $("fonts").append(...fonts.map(([id, name]) => {
    const b = button(name, () => change({ font: id }));
    b.dataset.font = id;
    // 名稱用 names.svg 畫出來，不用為了選單載入每個字型
    if (id !== "system") {
      b.title = name;
      b.innerHTML = `<svg viewBox="0 0 ${name.length * 1000} 1000" aria-label="${name}"><use href="fonts/names.svg#${id}"/></svg>`;
    }
    return b;
  }));
  $("themes").append(...themes.map(([id, name]) => {
    const b = button("", () => change({ theme: id }));
    b.dataset.theme = id;
    b.append(document.createElement("i"), name);
    return b;
  }));

  $("size").oninput = () => { settings.zoom = Number($("size").value); apply(); };
  $("size").onchange = () => change({ zoom: Number($("size").value) });
  $("logToggle").onclick = () => { change({ show_log: !settings.show_log }); placeLog(true); };

  // 日誌是設定正下方獨立的框，不擠動設定。視窗不夠高時請主程式暫時加高
  function placeLog(fit) {
    const log = $("log"), open = $("prefs").matches(":popover-open") && !log.hidden;
    if (!open) { if (fit) call("window", "fit", 0); return; }
    const below = document.querySelector(".panel").getBoundingClientRect().bottom, height = log.offsetHeight;
    if (fit) call("window", "fit", Math.ceil((below + height + 20) * devicePixelRatio));
    log.style.top = Math.max(8, Math.min(below, innerHeight - height - 10)) + "px";
    log.scrollTop = log.scrollHeight;
  }
  $("prefs").addEventListener("toggle", () => placeLog(true));
  addEventListener("resize", () => placeLog(false));
  // 設定框的高度改變（字體、大小）時，日誌要跟著貼齊
  new ResizeObserver(() => placeLog(false)).observe(document.querySelector(".panel"));
  $("reset").onclick = () => { change({ ...defaults }); placeLog(true); };
  $("importFont").onclick = async () => {
    try {
      const file = await call("importFont");
      if (!file) return;
      own.push(file);
      renderOwn();
      change({ font: "own:" + file });
    } catch (error) { notice(error.message); }
  };
  $("openData").onclick = () => call("openData").catch(error => notice(error.message));
  for (const id of ["exportBackup", "importBackup"]) $(id).onclick = async () => {
    try {
      const message = await call(id);
      if (!message) return;
      if (id === "importBackup") { await load(); listeners.changed(); }
      await notice(message);
    } catch (error) { notice(error.message); }
  };

  load().catch(error => toast("讀取設定失敗：" + error.message));
})();
