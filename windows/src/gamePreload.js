"use strict";
// 게임 창의 준비 스크립트. 서버의 웹 화면에는 아무것도 내보내지 않고, 우리 오류 화면(file:)에만 단추 두 개를 준다.
const { contextBridge, ipcRenderer } = require("electron");

if (location.protocol === "file:") {
  contextBridge.exposeInMainWorld("commanderGame", {
    retry: () => ipcRenderer.invoke("game-retry"),
    back: () => ipcRenderer.invoke("game-back"),
  });
}
