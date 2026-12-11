"use strict";
// 런처 화면이 쓸 수 있는 것만 내보낸다 (화면에서 Node 나 파일을 직접 만지지 못한다)
const { contextBridge, ipcRenderer } = require("electron");

const listen = (channel) => (callback) => ipcRenderer.on(channel, (_event, payload) => callback(payload));

contextBridge.exposeInMainWorld("commander", {
  state: () => ipcRenderer.invoke("state"),
  open: (url, name) => ipcRenderer.invoke("open", url, name),
  openTyped: (text) => ipcRenderer.invoke("open-typed", text),
  forget: (url) => ipcRenderer.invoke("forget", url),
  openUpdate: () => ipcRenderer.invoke("open-update"),
  onFound: listen("found"),
  onRecent: listen("recent"),
  onUpdate: listen("update"),
  onToast: listen("toast"),
});
