# COMMANDER 윈도우 게임 앱

Electron 으로 만든 윈도우용 게임 클라이언트다. 안드로이드 게임 앱(`android/app`)과 같은 흐름이다.

- 첫 화면에서 서버를 고른다: 공식 서버, 같은 와이파이(mDNS `_commander._tcp`), 최근 서버, 직접 입력(주소 또는 `commander://connect?url=…` 링크)
- 고르면 그 서버의 웹 화면(게임 전체)을 연다. 서버를 이 PC에서 켜려면 `commander-server-windows.exe`(서버 릴리스)를 쓴다
- 새 버전이 있으면 첫 화면에 알려 준다 (GitHub 릴리스 `windows-v*`). 코드 서명이 없어서 자동 설치는 하지 않고 받으러 가는 링크만 연다

## 게임 창 단축키
F5 다시 불러오기 · Ctrl+Shift+R 캐시 없이 · F11 / Alt+Enter 전체 화면 · Esc 전체 화면 끝 · Ctrl+M 소리 끄기 · Ctrl+Shift+L 서버 목록으로 · F12 개발자 도구

## 개발

```bash
cd windows
npm install
npm start          # 실행
npm test           # 단위 시험 (순수 로직)
npm run dist       # 설치형 + 포터블 .exe (dist/, 윈도우에서)
```

- `src/main.js` 메인 프로세스(창, 링크, 단일 실행, 점검 모드), `src/lib/` 서버 주소·링크·최근 서버·새 버전·찾기, `src/launcher/` 첫 화면
- 보안: `contextIsolation`, 샌드박스, 게임 창은 서버 주소(와 GL 로그인 `officialgl.com`) 밖으로 못 간다. 밖 링크는 기본 브라우저로 연다
- 점검 모드(CI): `COMMANDER_SMOKE=1` 이면 첫 화면이 그려지는지 보고 결과를 `COMMANDER_SMOKE_OUT` 파일에 적고 끝낸다. `COMMANDER_USER_DATA` 로 데이터 폴더를 바꾼다
- 릴리스: Actions **Windows** → Run workflow(버전 입력) 또는 태그 `windows-vX.Y.Z`. 시험판은 `test_build`
