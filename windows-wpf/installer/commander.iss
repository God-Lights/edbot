; COMMANDER 설치 파일 (Inno Setup 6). CI 가 iscc 로 만든다:
;   iscc /DAppVersion=0.2.0 /DSourceExe=publish\COMMANDER.exe /DOutDir=dist commander.iss
; 관리자 권한 없이 내 계정에만 설치한다 (%LOCALAPPDATA%\Programs\COMMANDER).
#ifndef AppVersion
  #define AppVersion "0.0.0"
#endif
#ifndef SourceExe
  #define SourceExe "..\publish\COMMANDER.exe"
#endif
#ifndef OutDir
  #define OutDir "..\dist"
#endif

[Setup]
AppId={{6C2F6B0A-3E0E-4C5B-9C57-5E7D0A6F1C21}
AppName=COMMANDER
AppVersion={#AppVersion}
AppPublisher=God-Lights
DefaultDirName={autopf}\COMMANDER
DefaultGroupName=COMMANDER
DisableProgramGroupPage=yes
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
OutputDir={#OutDir}
OutputBaseFilename=COMMANDER-Setup-{#AppVersion}
SetupIconFile=..\Commander.App\Assets\app.ico
UninstallDisplayIcon={app}\COMMANDER.exe
Compression=lzma2
SolidCompression=yes
WizardStyle=modern
CloseApplications=yes
RestartApplications=no

#ifdef KOREAN
[Languages]
Name: "korean"; MessagesFile: "compiler:Languages\Korean.isl"
#endif

[Tasks]
Name: "desktopicon"; Description: "바탕 화면에 바로가기 만들기"; Flags: unchecked

[Files]
Source: "{#SourceExe}"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
Name: "{autoprograms}\COMMANDER"; Filename: "{app}\COMMANDER.exe"
Name: "{autodesktop}\COMMANDER"; Filename: "{app}\COMMANDER.exe"; Tasks: desktopicon

; commander:// 링크(서버 앱의 "컴퓨터에서 열기")를 이 앱으로 연다
[Registry]
Root: HKCU; Subkey: "Software\Classes\commander"; ValueType: string; ValueData: "URL:COMMANDER"; Flags: uninsdeletekey
Root: HKCU; Subkey: "Software\Classes\commander"; ValueType: string; ValueName: "URL Protocol"; ValueData: ""
Root: HKCU; Subkey: "Software\Classes\commander\DefaultIcon"; ValueType: string; ValueData: """{app}\COMMANDER.exe"",0"
Root: HKCU; Subkey: "Software\Classes\commander\shell\open\command"; ValueType: string; ValueData: """{app}\COMMANDER.exe"" ""%1"""

[Run]
Filename: "{app}\COMMANDER.exe"; Description: "COMMANDER 실행"; Flags: nowait postinstall skipifsilent
