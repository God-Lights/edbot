// 같은 와이파이의 COMMANDER 로컬 서버를 찾는다. (mDNS `_commander._tcp`, 서버가 TXT 에 주소를 실어 보낸다)
"use strict";

const { foundFromTxt } = require("./connectLink");

/**
 * onChange(list): 찾은 서버 목록이 바뀔 때마다 부른다. [{ name, url, expert }]
 * createBonjour: 시험에서 가짜로 바꿔 끼운다. 기본은 bonjour-service.
 */
class Discovery {
  constructor(onChange, createBonjour = () => new (require("bonjour-service").Bonjour)()) {
    this.onChange = onChange;
    this.createBonjour = createBonjour;
    this.found = new Map(); // 서비스 이름 -> 서버
    this.bonjour = null;
    this.browser = null;
  }

  start() {
    if (this.browser) return;
    try {
      this.bonjour = this.createBonjour();
      this.browser = this.bonjour.find({ type: "commander", protocol: "tcp" });
      this.browser.on("up", (service) => this.#up(service));
      this.browser.on("down", (service) => {
        if (this.found.delete(service?.name)) this.#publish();
      });
    } catch (error) {
      // 방화벽이 막거나 네트워크가 없으면 찾기만 못 한다. 직접 연결은 된다.
      console.warn("[찾기] 시작하지 못했다:", error?.message ?? error);
      this.stop();
    }
  }

  #up(service) {
    const txt = service?.txt ?? {};
    const server =
      foundFromTxt(txt, service?.name) ??
      (service?.addresses?.length && service?.port
        ? foundFromTxt({ ip: service.addresses.find((a) => !a.includes(":")) ?? service.addresses[0], port: service.port, name: service.name }, service.name)
        : null);
    if (!server) return;
    this.found.set(service.name, server);
    this.#publish();
  }

  #publish() {
    this.onChange([...this.found.values()]);
  }

  stop() {
    try { this.browser?.stop(); } catch { /* 이미 멈췄다 */ }
    try { this.bonjour?.destroy(); } catch { /* 이미 멈췄다 */ }
    this.browser = null;
    this.bonjour = null;
    this.found.clear();
  }
}

module.exports = { Discovery };
