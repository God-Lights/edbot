"use strict";
const test = require("node:test");
const assert = require("node:assert/strict");
const { parts, isNewer, isRelease, fromTag } = require("../src/lib/versions");
const { pickUpdate, checkForUpdate, isInstaller } = require("../src/lib/updater");

test("버전 비교", () => {
  assert.deepEqual(parts("v0.1.10"), [0, 1, 10]);
  assert.equal(parts("0.0.0-test.4"), null);
  assert.equal(isNewer("0.1.10", "0.1.9"), true);
  assert.equal(isNewer("0.2", "0.1.9"), true);
  assert.equal(isNewer("0.1.0", "0.1"), false);
  assert.equal(isNewer("1.0.0", "1.0.0"), false);
  assert.equal(isNewer("x", "1.0.0"), false);
  assert.equal(isRelease("0.0.0"), false);
  assert.equal(isRelease("0.0.0-test.3"), false);
  assert.equal(isRelease("0.1.0"), true);
  assert.equal(fromTag("windows-v0.1.2"), "0.1.2");
  assert.equal(fromTag("android-v0.1.2"), null);
  assert.equal(fromTag("windows-vabc"), null);
});

const release = (tag, extra = {}) => ({
  tag_name: tag, html_url: `https://github.com/x/y/releases/tag/${tag}`,
  assets: [{ name: `COMMANDER-Setup-${tag.replace("windows-v", "")}.exe`, browser_download_url: `https://dl/${tag}.exe` }, { name: "other.zip", browser_download_url: "https://dl/other" }],
  ...extra,
});

test("새 정식 릴리스 고르기: 시험판·초안·다른 앱은 건너뛴다", () => {
  const list = [
    release("windows-v0.3.0", { prerelease: true }),
    release("windows-v0.4.0", { draft: true }),
    release("android-v9.9.9"),
    release("windows-v0.2.0"),
    release("windows-v0.1.5"),
    { tag_name: "windows-v0.9.0", assets: [{ name: "COMMANDER-0.9.0-portable.exe", browser_download_url: "https://dl/p" }] }, // 설치 파일이 없다
  ];
  const up = pickUpdate(list, "0.1.0");
  assert.equal(up.version, "0.2.0");
  assert.equal(up.downloadUrl, "https://dl/windows-v0.2.0.exe");
  assert.equal(pickUpdate(list, "0.2.0"), null);
  assert.equal(pickUpdate(list, "0.0.0"), null); // 개발용은 안내하지 않는다
  assert.equal(pickUpdate("not a list", "0.1.0"), null);
  assert.equal(isInstaller("COMMANDER-Setup-0.2.0.exe"), true);
  assert.equal(isInstaller("COMMANDER-0.2.0-portable.exe"), false);
});

test("네트워크로 확인: 실패하면 조용히 null", async () => {
  const ok = async () => ({ ok: true, json: async () => [release("windows-v0.2.0")] });
  assert.equal((await checkForUpdate("0.1.0", ok)).version, "0.2.0");
  assert.equal(await checkForUpdate("0.1.0", async () => ({ ok: false })), null);
  assert.equal(await checkForUpdate("0.1.0", async () => { throw new Error("offline"); }), null);
  assert.equal(await checkForUpdate("0.0.0", ok), null);
});
