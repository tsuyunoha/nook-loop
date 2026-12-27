// 和 C# 溝通
const waiting = new Map();
const listeners = {};
let nextId = 1;

function call(method, ...args) {
  return new Promise((resolve, reject) => {
    const id = nextId++;
    waiting.set(id, { resolve, reject });
    chrome.webview.postMessage({ id, method, args });
  });
}

chrome.webview.addEventListener("message", ({ data }) => {
  if (data.event) { listeners[data.event]?.(data.data); return; }
  const request = waiting.get(data.id);
  waiting.delete(data.id);
  if (data.error) request.reject(new Error(data.error));
  else request.resolve(data.result);
});
