"use strict";
// 서버 고르기 화면. 서버 이름은 같은 와이파이의 누구나 정할 수 있으니 항상 textContent 로만 넣는다.
const $ = (id) => document.getElementById(id);
const api = window.commander;

let current = { official: "", recent: [], found: [], update: null };

function el(tag, className, text) {
  const node = document.createElement(tag);
  if (className) node.className = className;
  if (text !== undefined) node.textContent = text;
  return node;
}

function row(name, addr, onOpen, onForget) {
  const wrap = el("div", "row");
  const main = el("button", "main");
  main.type = "button";
  main.append(el("span", "name", name), el("span", "addr", addr));
  main.addEventListener("click", onOpen);
  wrap.append(main);
  if (onForget) {
    const forget = el("button", "forget", "삭제");
    forget.type = "button";
    forget.title = "최근 서버에서 지우기";
    forget.addEventListener("click", onForget);
    wrap.append(forget);
  }
  return wrap;
}

const hostOf = (url) => url.replace(/^https?:\/\//, "");

function toast(message) {
  const node = $("toast");
  node.textContent = message;
  node.hidden = false;
  clearTimeout(toast.timer);
  toast.timer = setTimeout(() => { node.hidden = true; }, 3500);
}

async function open(url, name) {
  const result = await api.open(url, name);
  if (!result.ok) toast(result.error || "열지 못했어요");
}

function render() {
  const official = $("official");
  official.replaceChildren(row("공식 서버", hostOf(current.official), () => open(current.official, "공식 서버")));

  const found = $("found");
  found.replaceChildren(...current.found.map((s) => row(s.name || s.serverUrl, hostOf(s.serverUrl), () => open(s.serverUrl, s.name))));
  $("found-empty").hidden = current.found.length > 0;

  $("recent-section").hidden = current.recent.length === 0;
  $("recent").replaceChildren(
    ...current.recent.map((s) =>
      row(s.name || hostOf(s.url), hostOf(s.url), () => open(s.url, s.name), async () => {
        current.recent = await api.forget(s.url);
        render();
      }),
    ),
  );

  const resume = $("resume");
  const last = current.recent[0];
  resume.hidden = !last;
  if (last) {
    resume.textContent = `이어하기 · ${last.name || hostOf(last.url)}`;
    resume.onclick = () => open(last.url, last.name);
  }

  const update = $("update");
  update.hidden = !current.update;
  if (current.update) $("update-text").textContent = `새 버전 ${current.update.version} 이(가) 나왔어요`;
}

$("update-btn").addEventListener("click", () => api.openUpdate());

$("manual").addEventListener("submit", async (event) => {
  event.preventDefault();
  const input = $("manual-input");
  const error = $("manual-error");
  error.hidden = true;
  if (!input.value.trim()) return;
  const result = await api.openTyped(input.value);
  if (!result.ok) {
    error.textContent = result.error || "열지 못했어요";
    error.hidden = false;
  } else {
    input.value = "";
  }
});

api.onFound((list) => { current.found = list; render(); });
api.onRecent((list) => { current.recent = list; render(); });
api.onUpdate((u) => { current.update = u; render(); });
api.onToast(toast);

api.state().then((state) => {
  if (!state) return;
  current = state;
  $("footer").textContent = `앱 버전 ${state.version} · Chromium ${state.chrome.split(".")[0]}`;
  render();
});
