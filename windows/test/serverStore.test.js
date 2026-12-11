"use strict";
const test = require("node:test");
const assert = require("node:assert/strict");
const fs = require("node:fs");
const os = require("node:os");
const path = require("node:path");
const { RecentServers, MAX } = require("../src/lib/serverStore");

const tmp = () => path.join(fs.mkdtempSync(path.join(os.tmpdir(), "commander-recent-")), "sub", "recent.json");

test("기억하고, 최근 것이 앞, 같은 주소는 하나", () => {
  const s = new RecentServers(tmp());
  assert.deepEqual(s.list(), []);
  s.remember("http://a:1", "가");
  s.remember("http://b:2", null);
  s.remember("http://a:1", null); // 이름을 안 주면 기억한 이름을 그대로
  assert.deepEqual(s.list(), [{ url: "http://a:1", name: "가" }, { url: "http://b:2", name: null }]);
});

test("6개까지만, 지우기", () => {
  const s = new RecentServers(tmp());
  for (let i = 0; i < 9; i++) s.remember(`http://h${i}:1`, `n${i}`);
  assert.equal(s.list().length, MAX);
  assert.equal(s.list()[0].url, "http://h8:1");
  s.forget("http://h8:1");
  assert.equal(s.list()[0].url, "http://h7:1");
});

test("파일이 깨졌거나 모양이 틀려도 비어 있는 것으로 본다 (앱이 죽지 않는다)", () => {
  const file = tmp();
  fs.mkdirSync(path.dirname(file), { recursive: true });
  fs.writeFileSync(file, "{깨짐");
  const s = new RecentServers(file);
  assert.deepEqual(s.list(), []);
  fs.writeFileSync(file, JSON.stringify({ not: "array" }));
  assert.deepEqual(s.list(), []);
  fs.writeFileSync(file, JSON.stringify([{ url: "http://ok:1", name: 5 }, null, { name: "x" }, "str"]));
  assert.deepEqual(s.list(), [{ url: "http://ok:1", name: null }]);
  s.remember("http://new:1", "새"); // 깨진 뒤에도 다시 저장된다
  assert.equal(s.list()[0].url, "http://new:1");
});
