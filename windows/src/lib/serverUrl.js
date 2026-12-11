// 서버 주소 다듬기 (안드로이드 앱의 ConnectLink.kt 와 같은 규칙)
"use strict";

/** 공식 서버 (iOS·안드로이드 앱의 기본 서버와 같다) */
const OFFICIAL_SERVER = "https://edgame-api.officialgl.com";

/** 같은 와이파이 주소인가: 사설 IP, localhost, .local */
function looksLocal(address) {
  const host = String(address).split("/")[0].split(":")[0].toLowerCase();
  if (host === "localhost" || host.endsWith(".local")) return true;
  const parts = host.split(".").map((p) => (/^\d+$/.test(p) ? Number(p) : NaN));
  if (parts.length !== 4 || parts.some((n) => !(n >= 0 && n <= 255))) return false;
  return (
    parts[0] === 10 || parts[0] === 127 || (parts[0] === 192 && parts[1] === 168) ||
    (parts[0] === 172 && parts[1] >= 16 && parts[1] <= 31) || (parts[0] === 169 && parts[1] === 254)
  );
}

/**
 * 사람이 적은 서버 주소를 http(s) 주소로 다듬는다. 다듬을 수 없으면 null.
 * - 앞뒤 공백과 끝의 / 를 지운다.
 * - 방식(http/https)이 없으면: 같은 와이파이 주소(사설 IP, localhost, .local)는 http, 나머지는 https.
 */
function normalizeServerUrl(text) {
  let url = String(text ?? "").trim();
  if (!url) return null;
  if (!url.includes("://")) url = (looksLocal(url) ? "http://" : "https://") + url;
  url = url.replace(/\/+$/, "");
  let parsed;
  try {
    parsed = new URL(url);
  } catch {
    return null;
  }
  if (parsed.protocol !== "http:" && parsed.protocol !== "https:") return null;
  if (!parsed.hostname) return null;
  return url;
}

/** 이 주소의 게임 화면 안에서 열 수 있는 곳인가: 서버 자신과 GL 계정 로그인(officialgl.com) */
function isInsideApp(targetUrl, serverUrl) {
  let target;
  let server;
  try {
    target = new URL(targetUrl);
    server = new URL(serverUrl);
  } catch {
    return false;
  }
  if (target.protocol !== "http:" && target.protocol !== "https:") return false;
  const host = target.hostname.toLowerCase();
  return host === server.hostname.toLowerCase() || host === "officialgl.com" || host.endsWith(".officialgl.com");
}

module.exports = { OFFICIAL_SERVER, looksLocal, normalizeServerUrl, isInsideApp };
