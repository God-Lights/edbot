// 버전 비교 (안드로이드 앱의 Versions.kt 와 같은 규칙)
"use strict";

/** "0.1.10" -> [0, 1, 10]. 숫자.숫자.숫자 가 아니면 null (시험판 "0.0.0-test.4" 도 null) */
function parts(text) {
  const t = String(text ?? "").trim().replace(/^v/, "");
  if (!/^\d+(\.\d+)*$/.test(t)) return null;
  return t.split(".").map(Number);
}

/** latest 가 current 보다 새것인가 (숫자로 비교) */
function isNewer(latest, current) {
  const a = parts(latest);
  const b = parts(current);
  if (!a || !b) return false;
  for (let i = 0; i < Math.max(a.length, b.length); i++) {
    const x = a[i] ?? 0;
    const y = b[i] ?? 0;
    if (x !== y) return x > y;
  }
  return false;
}

/** 정식 릴리스 버전인가 (개발용 0.0.0, 시험판은 새 버전 안내를 하지 않는다) */
function isRelease(current) {
  const p = parts(current);
  return !!p && p.some((n) => n > 0);
}

/** 릴리스 태그(windows-v0.1.2)에서 버전. 다른 태그면 null */
function fromTag(tag, prefix = "windows-v") {
  const t = String(tag ?? "");
  if (!t.startsWith(prefix)) return null;
  const v = t.slice(prefix.length);
  return parts(v) ? v : null;
}

module.exports = { parts, isNewer, isRelease, fromTag };
