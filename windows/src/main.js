"use strict";
// COMMANDER 윈도우용 게임 앱 (Electron).
// 첫 화면(런처)에서 서버를 고르고(공식·같은 와이파이·최근·직접 입력), 고르면 그 서버의 웹 화면(게임 전체)을 연다.
// 안드로이드 게임 앱(android/app)과 같은 흐름이다. commander://connect?url=... 링크로도 열린다.

const fs = require("node:fs");
const path = require("node:path");
const { BrowserWindow, Menu, app, dialog, ipcMain, session, shell } = require("electron");
const { OFFICIAL_SERVER, isInsideApp, normalizeServerUrl } = require("./lib/serverUrl");
const { findLinkInArgs, parseConnectLink, parseTyped } = require("./lib/connectLink");
const { RecentServers } = require("./lib/serverStore");
const { Discovery } = require("./lib/discovery");
const { checkForUpdate } = require("./lib/updater");

const SMOKE = process.env.COMMANDER_SMOKE === "1"; // CI 점검: 창을 띄워 보고 결과를 파일에 적고 끝낸다
if (process.env.COMMANDER_USER_DATA) app.setPath("userData", process.env.COMMANDER_USER_DATA); // 시험에서 데이터 폴더를 따로 쓴다

const ICON = path.join(__dirname, "..", "build", "icon.png");
const BG = "#08071f";

let launcher = null;
let game = null;
let gameServer = null; // 지금 게임 창이 열고 있는 서버 주소
let gameName = null;
let found = [];
let update = null;
let store = null;
let discovery = null;
let quitting = false;

// ---- 하나만 켜진다: 링크를 누르면 켜져 있는 앱이 받는다 ----
if (!SMOKE && !app.requestSingleInstanceLock()) {
  app.quit();
} else {
  app.on("second-instance", (_event, argv) => {
    const target = game ?? launcher;
    if (target) {
      if (target.isMinimized()) target.restore();
      target.show();
      target.focus();
    }
    const link = findLinkInArgs(argv);
    if (link) handleLink(link);
  });
  app.whenReady().then(start);
}

app.on("before-quit", () => { quitting = true; });
app.on("window-all-closed", () => app.quit());

function start() {
  store = new RecentServers(path.join(app.getPath("userData"), "recent-servers.json"));
  if (app.isPackaged) app.setAsDefaultProtocolClient("commander"); // commander:// 링크(서버 QR·링크)가 이 앱으로 열린다
  hardenSession(session.fromPartition("persist:commander"));
  createLauncher();
  discovery = new Discovery((list) => {
    found = list;
    send("found", found);
  });
  if (!SMOKE) discovery.start();
  checkForUpdate(app.getVersion()).then((u) => {
    update = u;
    if (u) send("update", u);
  });
  ipcMain.handle("state", (event) => {
    if (!fromLauncher(event)) return null;
    return {
      official: OFFICIAL_SERVER,
      recent: store.list(),
      found,
      update,
      version: app.getVersion(),
      chrome: process.versions.chrome,
      electron: process.versions.electron,
    };
  });
  ipcMain.handle("open", (event, url, name) => {
    if (!fromLauncher(event)) return { ok: false };
    const clean = normalizeServerUrl(url);
    if (!clean) return { ok: false, error: "서버 주소를 확인해 주세요" };
    openGame(clean, typeof name === "string" && name ? name : null);
    return { ok: true };
  });
  ipcMain.handle("open-typed", (event, text) => {
    if (!fromLauncher(event)) return { ok: false };
    const parsed = parseTyped(text);
    if (!parsed) return { ok: false, error: /^commander:\/\//i.test(String(text).trim()) ? "COMMANDER 서버 링크가 아니에요" : "서버 주소를 확인해 주세요" };
    openGame(parsed.serverUrl, parsed.name);
    return { ok: true };
  });
  ipcMain.handle("forget", (event, url) => {
    if (!fromLauncher(event)) return [];
    store.forget(String(url));
    return store.list();
  });
  ipcMain.handle("open-update", (event) => {
    if (fromLauncher(event) && update) openExternal(update.downloadUrl);
  });
  // 오류 화면(file:)의 단추. 게임 창의 파일 화면에서만 받는다.
  ipcMain.handle("game-retry", (event) => {
    if (game && event.sender === game.webContents && gameServer) game.loadURL(gameServer);
  });
  ipcMain.handle("game-back", (event) => {
    if (game && event.sender === game.webContents) game.close();
  });

  const link = findLinkInArgs(process.argv);
  if (link) handleLink(link);
  if (SMOKE) runSmoke();
}

const fromLauncher = (event) => !!launcher && !launcher.isDestroyed() && event.sender === launcher.webContents;
const send = (channel, payload) => {
  if (launcher && !launcher.isDestroyed()) launcher.webContents.send(channel, payload);
};

/** 게임 창이 쓰는 세션: 마이크·카메라·위치 같은 권한은 모두 거절한다 (전체 화면과 복사만 허용) */
function hardenSession(ses) {
  ses.setPermissionRequestHandler((_webContents, permission, callback) => callback(permission === "fullscreen" || permission === "clipboard-sanitized-write"));
  ses.setPermissionCheckHandler((_webContents, permission) => permission === "fullscreen" || permission === "clipboard-sanitized-write");
}

// ---- 런처 (서버 고르기) ----

function createLauncher() {
  launcher = new BrowserWindow({
    width: 580,
    height: 820,
    minWidth: 460,
    minHeight: 600,
    title: "COMMANDER",
    backgroundColor: BG,
    icon: ICON,
    show: false,
    autoHideMenuBar: true,
    webPreferences: { preload: path.join(__dirname, "launcherPreload.js"), contextIsolation: true, nodeIntegration: false, sandbox: true },
  });
  launcher.setMenu(null);
  launcher.loadFile(path.join(__dirname, "launcher", "index.html"));
  launcher.once("ready-to-show", () => launcher.show());
  launcher.on("closed", () => {
    launcher = null;
    app.quit();
  });
}

// ---- 링크 (commander://connect?url=...) ----

function handleLink(link) {
  const parsed = parseConnectLink(link);
  if (!parsed) {
    send("toast", "COMMANDER 서버 링크가 아니에요");
    return;
  }
  if (game) {
    const choice = dialog.showMessageBoxSync(game, {
      type: "question",
      buttons: ["옮기기", "취소"],
      defaultId: 0,
      cancelId: 1,
      message: `${parsed.name ?? parsed.serverUrl} 서버로 옮길까요?`,
    });
    if (choice !== 0) return;
    store.remember(parsed.serverUrl, parsed.name);
    gameServer = parsed.serverUrl;
    gameName = parsed.name;
    game.setTitle(titleFor(gameName));
    game.loadURL(parsed.serverUrl);
    return;
  }
  openGame(parsed.serverUrl, parsed.name);
}

// ---- 게임 창 (서버의 웹 화면) ----

const titleFor = (name) => (name ? `COMMANDER · ${name}` : "COMMANDER");

function stateFile() { return path.join(app.getPath("userData"), "window-state.json"); }
function loadWindowState() {
  try {
    const s = JSON.parse(fs.readFileSync(stateFile(), "utf8"));
    const ok = (n) => Number.isFinite(n) && n >= 640 && n <= 8000;
    return { width: ok(s.width) ? s.width : 1280, height: ok(s.height) ? s.height : 800, maximized: s.maximized === true };
  } catch {
    return { width: 1280, height: 800, maximized: false };
  }
}
function saveWindowState(win) {
  try {
    const maximized = win.isMaximized();
    const { width, height } = maximized ? loadWindowState() : win.getBounds();
    fs.mkdirSync(path.dirname(stateFile()), { recursive: true });
    fs.writeFileSync(stateFile(), JSON.stringify({ width, height, maximized }));
  } catch { /* 저장하지 못해도 게임에는 영향이 없다 */ }
}

/** 밖으로 나가는 링크: http(s)는 브라우저로, commander:// 는 서버 옮기기, 나머지는 무시 */
function openExternal(target) {
  let url;
  try { url = new URL(target); } catch { return; }
  if (url.protocol === "https:" || url.protocol === "http:") shell.openExternal(url.href);
  else if (url.protocol === "commander:") handleLink(url.href);
}

function openGame(url, name) {
  store.remember(url, name);
  send("recent", store.list());
  gameServer = url;
  gameName = name;
  if (game) {
    game.setTitle(titleFor(name));
    game.loadURL(url);
    game.show();
    return;
  }
  const state = loadWindowState();
  game = new BrowserWindow({
    width: state.width,
    height: state.height,
    minWidth: 640,
    minHeight: 420,
    title: titleFor(name),
    backgroundColor: BG,
    icon: ICON,
    show: false,
    autoHideMenuBar: true,
    webPreferences: {
      partition: "persist:commander", // GL 계정 로그인이 다음에도 남는다
      preload: path.join(__dirname, "gamePreload.js"),
      contextIsolation: true,
      nodeIntegration: false,
      sandbox: true,
      autoplayPolicy: "no-user-gesture-required",
      backgroundThrottling: false, // 창이 가려져도 타이머가 늦어지지 않게
    },
  });
  const wc = game.webContents;
  game.setMenu(gameMenu());
  if (state.maximized) game.maximize();
  game.once("ready-to-show", () => {
    game.show();
    if (launcher && !launcher.isDestroyed()) launcher.hide();
  });
  game.on("page-title-updated", (event) => event.preventDefault()); // 창 이름은 우리가 정한다
  wc.setWindowOpenHandler(({ url: target }) => {
    if (isInsideApp(target, gameServer)) wc.loadURL(target);
    else openExternal(target);
    return { action: "deny" };
  });
  wc.on("will-navigate", (event, target) => {
    if (isInsideApp(target, gameServer)) return;
    event.preventDefault();
    openExternal(target);
  });
  wc.on("did-fail-load", (_event, code, description, failedUrl, isMainFrame) => {
    if (!isMainFrame || code === -3 || failedUrl.startsWith("file:")) return; // -3: 다른 곳으로 옮겨 가서 취소됨
    wc.loadFile(path.join(__dirname, "launcher", "error.html"), { query: { url: gameServer ?? "", desc: description } });
  });
  // Esc 로 전체 화면에서 나온다
  wc.on("before-input-event", (event, input) => {
    if (input.type === "keyDown" && input.key === "Escape" && game.isFullScreen()) {
      game.setFullScreen(false);
      event.preventDefault();
    }
  });
  game.on("close", () => saveWindowState(game));
  game.on("closed", () => {
    game = null;
    gameServer = null;
    gameName = null;
    if (quitting) return;
    if (launcher && !launcher.isDestroyed()) {
      send("recent", store.list());
      launcher.show();
      launcher.focus();
    } else {
      app.quit();
    }
  });
  game.loadURL(url);
}

function gameMenu() {
  const toggleFullscreen = () => game && game.setFullScreen(!game.isFullScreen());
  return Menu.buildFromTemplate([
    {
      label: "게임",
      submenu: [
        { label: "서버 목록으로", accelerator: "CmdOrCtrl+Shift+L", click: () => game && game.close() },
        { type: "separator" },
        { label: "다시 불러오기", accelerator: "F5", click: () => game && game.webContents.reload() },
        { label: "처음부터 다시 불러오기", accelerator: "CmdOrCtrl+Shift+R", click: () => game && game.webContents.reloadIgnoringCache() },
        { type: "separator" },
        { label: "종료", accelerator: "CmdOrCtrl+Q", click: () => app.quit() },
      ],
    },
    {
      label: "보기",
      submenu: [
        { label: "전체 화면", accelerator: "F11", click: toggleFullscreen },
        { label: "전체 화면 (Alt+Enter)", accelerator: "Alt+Enter", visible: false, click: toggleFullscreen },
        { label: "소리 끄기", type: "checkbox", accelerator: "CmdOrCtrl+M", click: (item) => game && game.webContents.setAudioMuted(item.checked) },
        { type: "separator" },
        { label: "원래 크기", role: "resetZoom" },
        { label: "확대", role: "zoomIn" },
        { label: "축소", role: "zoomOut" },
        { type: "separator" },
        { label: "개발자 도구", accelerator: "F12", click: () => game && game.webContents.toggleDevTools() },
      ],
    },
  ]);
}

// ---- CI 점검 (COMMANDER_SMOKE=1): 창이 뜨고 화면이 그려지는지만 본다 ----

async function runSmoke() {
  const result = { ok: false, steps: [] };
  const done = (ok) => {
    result.ok = ok;
    if (process.env.COMMANDER_SMOKE_OUT) fs.writeFileSync(process.env.COMMANDER_SMOKE_OUT, JSON.stringify(result));
    app.exit(ok ? 0 : 1);
  };
  const timer = setTimeout(() => { result.error = "시간 초과"; done(false); }, 60_000);
  try {
    await new Promise((resolve) => (launcher.webContents.isLoading() ? launcher.webContents.once("did-finish-load", resolve) : resolve()));
    const title = await launcher.webContents.executeJavaScript(`document.querySelector("h1")?.textContent ?? ""`);
    result.steps.push(`런처: ${title}`);
    if (!title.includes("COMMANDER")) throw new Error("런처 화면이 그려지지 않았다");
    const rows = await launcher.webContents.executeJavaScript(`document.querySelectorAll(".row").length`);
    result.steps.push(`서버 줄 ${rows}개`);
    if (rows < 1) throw new Error("공식 서버 줄이 없다");
    const url = process.env.COMMANDER_SMOKE_URL;
    if (url) {
      const clean = normalizeServerUrl(url);
      if (!clean) throw new Error("COMMANDER_SMOKE_URL 이 틀렸다");
      openGame(clean, "점검");
      await new Promise((resolve, reject) => {
        const wc = game.webContents;
        wc.once("did-finish-load", resolve);
        wc.once("did-fail-load", (_e, _c, desc) => reject(new Error(`게임 화면을 열지 못했다: ${desc}`)));
      });
      await new Promise((resolve) => setTimeout(resolve, 1500));
      const body = await game.webContents.executeJavaScript(`document.body.innerText.length`);
      result.steps.push(`게임 화면 글자 ${body}개`);
      if (!(body > 0)) throw new Error("게임 화면이 비어 있다");
    }
    clearTimeout(timer);
    done(true);
  } catch (error) {
    result.error = String(error?.message ?? error);
    clearTimeout(timer);
    done(false);
  }
}
