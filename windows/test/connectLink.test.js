"use strict";
const test = require("node:test");
const assert = require("node:assert/strict");
const { parseConnectLink, parseTyped, findLinkInArgs, foundFromTxt } = require("../src/lib/connectLink");

test("commander://connect 링크", () => {
  assert.deepEqual(parseConnectLink("commander://connect?url=http%3A%2F%2F192.168.0.5%3A8787&name=%EB%82%B4%20%EC%84%9C%EB%B2%84"), { serverUrl: "http://192.168.0.5:8787", name: "내 서버" });
  assert.deepEqual(parseConnectLink("COMMANDER://Connect?url=pc.local:8787"), { serverUrl: "http://pc.local:8787", name: null });
  assert.deepEqual(parseConnectLink("commander://connect?url=x.example.com&name=%20%20"), { serverUrl: "https://x.example.com", name: null });
});

test("commander://connect 링크가 아니면 null", () => {
  for (const bad of ["https://example.com", "commander://other?url=http%3A%2F%2Fx", "commander://connect", "commander://connect?url=ftp%3A%2F%2Fx", "commander://connect?url=", "", null, "commander://connect?url=javascript%3Aalert(1)"]) {
    assert.equal(parseConnectLink(bad), null, String(bad));
  }
});

test("직접 적은 글자: 링크도 주소도 받는다", () => {
  assert.deepEqual(parseTyped("192.168.0.10:8787"), { serverUrl: "http://192.168.0.10:8787", name: null });
  assert.deepEqual(parseTyped(" commander://connect?url=http%3A%2F%2F10.0.0.2%3A8787&name=a "), { serverUrl: "http://10.0.0.2:8787", name: "a" });
  assert.equal(parseTyped("commander://nope"), null);
  assert.equal(parseTyped("???"), null);
});

test("명령줄에서 링크 찾기", () => {
  assert.equal(findLinkInArgs(["C:\\COMMANDER.exe", "--flag", "commander://connect?url=x.com"]), "commander://connect?url=x.com");
  assert.equal(findLinkInArgs(["C:\\COMMANDER.exe"]), null);
  assert.equal(findLinkInArgs(undefined), null);
});

test("같은 와이파이에서 찾은 서버 (TXT)", () => {
  assert.deepEqual(foundFromTxt({ name: "집", ip: "10.0.0.2,10.0.0.3", port: "8787", ed: "expert" }, "x"), { name: "집", url: "http://10.0.0.2:8787", expert: true });
  assert.deepEqual(foundFromTxt({ ip: "10.0.0.2", port: "8787" }, "대체 이름"), { name: "대체 이름", url: "http://10.0.0.2:8787", expert: false });
  assert.equal(foundFromTxt({ ip: "10.0.0.2" }, "x"), null);
  assert.equal(foundFromTxt({ ip: "10.0.0.2", port: "99999" }, "x"), null);
  assert.equal(foundFromTxt({ port: "8787" }, "x"), null);
  // 서버가 보낸 값이 주소가 되므로 주소 글자만 받는다
  assert.equal(foundFromTxt({ ip: "evil.com/x#", port: "8787" }, "x"), null);
  assert.equal(foundFromTxt({ ip: "10.0.0.2@evil.com", port: "8787" }, "x"), null);
  assert.deepEqual(foundFromTxt({ ip: "fe80::1", port: "8787" }, "v6"), { name: "v6", url: "http://[fe80::1]:8787", expert: false });
});
