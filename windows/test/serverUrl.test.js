"use strict";
const test = require("node:test");
const assert = require("node:assert/strict");
const { OFFICIAL_SERVER, looksLocal, normalizeServerUrl, isInsideApp } = require("../src/lib/serverUrl");

test("공식 서버 주소", () => {
  assert.equal(OFFICIAL_SERVER, "https://edgame-api.officialgl.com");
});

test("같은 와이파이 주소 판별", () => {
  for (const a of ["localhost", "localhost:8787", "192.168.0.10", "10.1.2.3:8787", "172.16.0.1", "172.31.255.1", "169.254.1.1", "127.0.0.1", "내서버.local", "pc.local:8787/x"]) {
    assert.equal(looksLocal(a), true, a);
  }
  for (const a of ["example.com", "8.8.8.8", "172.32.0.1", "172.15.0.1", "192.169.0.1", "300.1.1.1", "1.2.3"]) {
    assert.equal(looksLocal(a), false, a);
  }
});

test("서버 주소 다듬기: 방식이 없으면 같은 와이파이는 http, 나머지는 https", () => {
  assert.equal(normalizeServerUrl("192.168.0.10:8787"), "http://192.168.0.10:8787");
  assert.equal(normalizeServerUrl("  localhost:8787/ "), "http://localhost:8787");
  assert.equal(normalizeServerUrl("edgame-api.officialgl.com"), "https://edgame-api.officialgl.com");
  assert.equal(normalizeServerUrl("https://a.example.com///"), "https://a.example.com");
  assert.equal(normalizeServerUrl("http://pc.local:8787"), "http://pc.local:8787");
});

test("서버 주소 다듬기: 못 쓰는 것은 null", () => {
  for (const bad of ["", "   ", null, undefined, "ftp://x.com", "javascript:alert(1)", "file:///C:/x", "http://", "https://a b.com", "http:// x"]) {
    assert.equal(normalizeServerUrl(bad), null, String(bad));
  }
});

test("앱 안에서 열 수 있는 곳: 서버 자신과 GL 계정 로그인", () => {
  const server = "http://192.168.0.10:8787";
  assert.equal(isInsideApp("http://192.168.0.10:8787/api/x", server), true);
  assert.equal(isInsideApp("https://account.officialgl.com/?return=x", server), true);
  assert.equal(isInsideApp("https://officialgl.com/", server), true);
  assert.equal(isInsideApp("https://evil-officialgl.com/", server), false);
  assert.equal(isInsideApp("https://officialgl.com.evil.com/", server), false);
  assert.equal(isInsideApp("https://example.com/", server), false);
  assert.equal(isInsideApp("file:///C:/Windows/win.ini", server), false);
  assert.equal(isInsideApp("javascript:alert(1)", server), false);
  assert.equal(isInsideApp("not a url", server), false);
});
