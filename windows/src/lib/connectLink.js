// QR·링크로 받은 서버 정보와 같은 와이파이에서 찾은 서버 (안드로이드 앱의 ConnectLink.kt 와 같은 규칙)
"use strict";

const { normalizeServerUrl } = require("./serverUrl");

/** commander://connect?url=<서버 주소>&name=<서버 이름> 에서 { serverUrl, name }. 우리 링크가 아니거나 주소가 http(s)가 아니면 null. */
function parseConnectLink(link) {
  let uri;
  try {
    uri = new URL(String(link ?? "").trim());
  } catch {
    return null;
  }
  if (uri.protocol.toLowerCase() !== "commander:" || uri.hostname.toLowerCase() !== "connect") return null;
  const raw = uri.searchParams.get("url");
  if (!raw) return null;
  const serverUrl = normalizeServerUrl(raw);
  if (!serverUrl) return null;
  const name = (uri.searchParams.get("name") ?? "").trim();
  return { serverUrl, name: name || null };
}

/** 붙여 넣거나 적은 글자: commander:// 링크, 서버 주소 모두 받는다. 못 읽으면 null. */
function parseTyped(text) {
  const t = String(text ?? "").trim();
  if (/^commander:\/\//i.test(t)) {
    const link = parseConnectLink(t);
    return link ? { serverUrl: link.serverUrl, name: link.name } : null;
  }
  const serverUrl = normalizeServerUrl(t);
  return serverUrl ? { serverUrl, name: null } : null;
}

/** 명령줄(argv)에서 commander:// 링크 하나를 찾는다. 없으면 null. */
function findLinkInArgs(argv) {
  return (argv ?? []).find((a) => typeof a === "string" && /^commander:\/\//i.test(a)) ?? null;
}

/**
 * 같은 와이파이에서 찾은 서버 한 개 (mDNS `_commander._tcp` 의 TXT).
 * TXT: name, ip(쉼표로 여러 개), port, ed. 주소를 못 만들면 null.
 */
function foundFromTxt(txt, fallbackName) {
  const port = Number(txt?.port);
  if (!Number.isInteger(port) || port < 1 || port > 65535) return null;
  const ip = String(txt?.ip ?? "").split(",").map((s) => s.trim()).find(Boolean);
  if (!ip || /[^0-9a-fA-F:.]/.test(ip)) return null; // 주소 글자만 (서버가 보낸 값이 그대로 주소가 된다)
  const name = String(txt?.name ?? "").trim() || fallbackName;
  return { name, url: `http://${ip.includes(":") ? `[${ip}]` : ip}:${port}`, expert: txt?.ed === "expert" };
}

module.exports = { parseConnectLink, parseTyped, findLinkInArgs, foundFromTxt };
