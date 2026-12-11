// 최근에 들어간 서버 (최대 6개, 최근 것이 앞). 사용자 데이터 폴더의 JSON 파일 하나.
"use strict";

const fs = require("node:fs");
const path = require("node:path");

const MAX = 6;

class RecentServers {
  constructor(file, fsApi = fs) {
    this.file = file;
    this.fs = fsApi;
  }

  list() {
    try {
      const data = JSON.parse(this.fs.readFileSync(this.file, "utf8"));
      if (!Array.isArray(data)) return [];
      return data
        .filter((e) => e && typeof e.url === "string" && e.url)
        .map((e) => ({ url: e.url, name: typeof e.name === "string" && e.name ? e.name : null }))
        .slice(0, MAX);
    } catch {
      return []; // 파일이 없거나 깨졌다
    }
  }

  remember(url, name) {
    const old = this.list();
    const keepName = name || old.find((e) => e.url === url)?.name || null;
    this.#save([{ url, name: keepName }, ...old.filter((e) => e.url !== url)]);
  }

  forget(url) {
    this.#save(this.list().filter((e) => e.url !== url));
  }

  #save(list) {
    const text = JSON.stringify(list.slice(0, MAX), null, 1);
    this.fs.mkdirSync(path.dirname(this.file), { recursive: true });
    // 임시 파일에 쓰고 이름을 바꿔서, 중간에 꺼져도 반쯤 쓰인 파일이 남지 않게
    const tmp = `${this.file}.tmp`;
    this.fs.writeFileSync(tmp, text, "utf8");
    this.fs.renameSync(tmp, this.file);
  }
}

module.exports = { RecentServers, MAX };
