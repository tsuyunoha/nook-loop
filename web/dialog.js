// 取代瀏覽器內建的提示視窗，樣式跟著主題
let dialogQueue = Promise.resolve();
function openDialog(message, value, cancel, danger) {
  const show = () => new Promise(resolve => {
    const box = document.getElementById("dialog");
    const input = box.querySelector("input"), [no, yes] = box.querySelectorAll("button");
    box.querySelector("p").textContent = message;
    input.hidden = value === undefined;
    input.value = value ?? "";
    no.hidden = !cancel;
    yes.textContent = danger ? "刪除" : "確定";
    yes.className = danger ? "danger" : "green";
    let ok = false;
    const close = result => { ok = result; box.close(); };
    no.onclick = () => close(false);
    yes.onclick = () => close(true);
    input.onkeydown = e => { if (e.key === "Enter" && !e.isComposing) close(true); };
    box.onclose = () => resolve(value === undefined ? ok : ok ? input.value : null);
    box.showModal();
    (input.hidden ? (danger ? no : yes) : input).focus();     // 刪除時預設停在「取消」
    input.select();
  });
  return dialogQueue = dialogQueue.then(show);
}
// ask(訊息) 回傳 true/false；ask(訊息, 預設文字) 回傳文字或 null
const ask = (message, value) => openDialog(message, value, true);
const notice = message => openDialog(message, undefined, false);
const askDelete = message => openDialog(message, undefined, true, true);

let toastTimer;
function toast(text) {
  const box = document.getElementById("toast");
  box.textContent = text;
  box.hidden = false;
  clearTimeout(toastTimer);
  toastTimer = setTimeout(() => box.hidden = true, 5000);
}
