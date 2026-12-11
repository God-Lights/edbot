// 새 버전 안내: GitHub 릴리스(windows-v*)의 설치 파일 중 가장 새 버전을 지금 버전과 비교한다.
// 업데이트는 설치 파일을 브라우저로 받게 한다. (코드 서명이 없어서 앱이 직접 설치하지 않는다)
"use strict";

const { fromTag, isNewer, isRelease } = require("./versions");

const REPO = "God-Lights/edbot";
const RELEASES = `https://api.github.com/repos/${REPO}/releases?per_page=30`;

/** 설치 파일 이름: COMMANDER-Setup-0.1.2.exe */
const isInstaller = (name) => /^COMMANDER-Setup-.+\.exe$/.test(String(name));

/**
 * 릴리스 목록(GitHub API 응답)에서 지금 버전보다 새 정식 릴리스를 찾는다. 없으면 null.
 * 초안·시험판은 건너뛴다.
 */
function pickUpdate(releases, current) {
  if (!isRelease(current) || !Array.isArray(releases)) return null;
  let best = null;
  for (const r of releases) {
    if (!r || r.draft || r.prerelease) continue;
    const version = fromTag(r.tag_name);
    if (!version) continue;
    const asset = (r.assets ?? []).find((a) => isInstaller(a?.name));
    if (!asset?.browser_download_url) continue;
    if (!best || isNewer(version, best.version)) {
      best = { version, downloadUrl: asset.browser_download_url, pageUrl: r.html_url ?? `https://github.com/${REPO}/releases` };
    }
  }
  return best && isNewer(best.version, current) ? best : null;
}

/** 네트워크로 확인한다. 확인하지 못하면(오프라인, 한도) 조용히 null. */
async function checkForUpdate(current, fetchFn = fetch) {
  if (!isRelease(current)) return null;
  try {
    const res = await fetchFn(RELEASES, {
      headers: { Accept: "application/vnd.github+json", "User-Agent": "COMMANDER-Windows" },
      signal: AbortSignal.timeout(8000),
    });
    if (!res.ok) return null;
    return pickUpdate(await res.json(), current);
  } catch {
    return null;
  }
}

module.exports = { pickUpdate, checkForUpdate, isInstaller, RELEASES };
