# COMMANDER 윈도우 게임 앱 (네이티브)

C# · WPF(.NET 8)로 게임 화면을 직접 그리는 윈도우용 클라이언트다. 웹 화면을 불러오지 않고 서버와 직접 말한다 (iOS 앱과 같은 방식).

- 첫 화면에서 서버를 고른다: 공식 서버, 같은 와이파이(mDNS `_commander._tcp`), 최근 서버, 직접 입력(주소 또는 `commander://connect?url=…` 링크)
- 로비(게임 찾기·방 만들기·방 코드·봇 연습) → 준비(상점·대기석·판·재료·무기) → 전투 재생 → 결과
- GL 로그인(기기 로그인), 토큰은 윈도우 DPAPI 로 암호화해 저장
- 새 버전이 있으면 첫 화면에 알려 준다 (GitHub 릴리스 `windows-v*`). 코드 서명이 없어서 자동 설치는 하지 않는다
- 서버를 이 PC에서 켜려면 `commander-server-windows.exe`(서버 릴리스)를 쓴다

## 구성

| 폴더 | 내용 |
|---|---|
| `Commander.Core/` | 모델·API·로그인·방 연결(WebSocket)·서버 주소/링크·크래프팅 계산. 화면과 무관한 순수 라이브러리 (net8.0) |
| `Commander.Core.Tests/` | xUnit. `COMMANDER_TEST_SERVER` 가 있으면 실제 로컬 서버의 봇 방에 붙어 한 판 돌려 본다 |
| `Commander.App/` | WPF 화면 (XAML 없이 C# 코드로 그린다). `Screens/` 가 화면, `AppModel.cs` 가 상태·행동 |
| `installer/` | Inno Setup 스크립트 (내 계정에만 설치, `commander://` 등록) |
| `Commander.App.Check.csproj` | 리눅스에서 WPF 코드를 컴파일만 확인하는 용도 (`dotnet build Commander.App.Check.csproj`) |

## 개발 (윈도우)

```powershell
dotnet test windows-wpf/Commander.Core.Tests
dotnet run --project windows-wpf/Commander.App
dotnet run --project windows-wpf/Commander.App -- --smoke out   # 서버 없이 화면 5장을 PNG 로 저장
```

- 단일 실행: 이미 켜져 있으면 `commander://` 링크만 넘기고 끝낸다. 링크 등록은 앱이 처음 켜질 때 현재 사용자 영역에 한다
- 오류는 `%APPDATA%\COMMANDER\crash.log` 에 남는다
- 릴리스: Actions **Windows** → Run workflow(버전 입력) 또는 태그 `windows-vX.Y.Z`. 시험판은 `test_build`. 포터블은 .NET 이 들어 있는 한 파일이라 따로 설치할 게 없다

## 아직 없는 것
가이드·랭킹·다시보기·팩 리소스·소리, 끌어 놓기(지금은 클릭으로 고르고 놓는다), 진화 유전자 화면
