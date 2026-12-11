"use strict";
const test = require("node:test");
const assert = require("node:assert/strict");
const { EventEmitter } = require("node:events");
const { Discovery } = require("../src/lib/discovery");

function fakeBonjour() {
  const browser = new EventEmitter();
  browser.stop = () => { browser.stopped = true; };
  const bonjour = { find: (opts) => { bonjour.opts = opts; return browser; }, destroy: () => { bonjour.destroyed = true; } };
  return { bonjour, browser };
}

test("서버가 나타나고 사라지면 목록이 바뀐다", () => {
  const { bonjour, browser } = fakeBonjour();
  const seen = [];
  const d = new Discovery((list) => seen.push(list), () => bonjour);
  d.start();
  assert.deepEqual(bonjour.opts, { type: "commander", protocol: "tcp" });
  browser.emit("up", { name: "집", port: 8787, addresses: ["10.0.0.2"], txt: { name: "우리집", ip: "10.0.0.2", port: "8787", ed: "expert" } });
  assert.deepEqual(seen.at(-1), [{ name: "우리집", url: "http://10.0.0.2:8787", expert: true }]);
  // TXT 가 없으면 찾은 주소로
  browser.emit("up", { name: "방", port: 9000, addresses: ["fe80::1", "10.0.0.9"], txt: {} });
  assert.equal(seen.at(-1).length, 2);
  assert.equal(seen.at(-1)[1].url, "http://10.0.0.9:9000");
  // 못 읽는 것은 무시
  browser.emit("up", { name: "이상함", txt: {}, addresses: [] });
  assert.equal(seen.at(-1).length, 2);
  browser.emit("down", { name: "집" });
  assert.deepEqual(seen.at(-1).map((s) => s.url), ["http://10.0.0.9:9000"]);
  d.stop();
  assert.equal(browser.stopped, true);
  assert.equal(bonjour.destroyed, true);
});

test("찾기를 시작하지 못해도 앱은 멀쩡하다", () => {
  const d = new Discovery(() => assert.fail("부르면 안 된다"), () => { throw new Error("firewall"); });
  d.start(); // 던지지 않는다
  d.stop();
});
