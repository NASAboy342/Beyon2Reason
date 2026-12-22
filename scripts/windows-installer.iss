; Inno Setup script for Beyon2Reason's Windows installer.
; Built by scripts/package-windows.ps1, which passes the real app version via
; /DAppVersion=X.Y.Z (read live from Beyon2Reason.csproj, same source of truth as
; the macOS packaging script) — never hardcode a version here.
;
; Unsigned: no code-signing certificate is configured for this project (same
; already-accepted tradeoff as the macOS build's ad-hoc signing). Windows
; SmartScreen will warn on first run until/unless that changes.

#define AppName "Beyon2Reason"
#ifndef AppVersion
  #define AppVersion "0.0.0"
#endif
#define PublishDir "..\Beyon2Reason\bin\Release\net8.0\win-x64\publish"

[Setup]
; Fixed once, kept stable across versions so upgrades/uninstalls work correctly.
; The doubled "{{" escapes Inno's constant syntax - a lone "{" here would make
; the compiler try (and fail) to resolve the GUID as a named constant.
AppId={{8052BE0A-EBCB-4909-98C1-F718A8905426}
AppName={#AppName}
AppVersion={#AppVersion}
AppPublisher={#AppName}
DefaultDirName={autopf}\{#AppName}
DefaultGroupName={#AppName}
DisableProgramGroupPage=yes
OutputDir=..\Deployed\Windows
OutputBaseFilename=Beyon2Reason-{#AppVersion}-win-x64-setup
SetupIconFile=..\Beyon2Reason\AppIcon\app.ico
UninstallDisplayIcon={app}\Beyon2Reason.exe
Compression=lzma2
SolidCompression=yes
ArchitecturesInstallIn64BitMode=x64
WizardStyle=modern

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: "desktopicon"; Description: "Create a &desktop shortcut"; GroupDescription: "Additional shortcuts:"; Flags: unchecked

[Files]
; The whole publish output, recursively — Program.cs resolves both AppIcon/
; and wwwroot/ relative to the executable's own directory, so they need to
; sit next to it, same approach as the macOS .app bundle's loose copies.
Source: "{#PublishDir}\*"; DestDir: "{app}"; Flags: recursesubdirs ignoreversion

[Icons]
Name: "{group}\{#AppName}"; Filename: "{app}\Beyon2Reason.exe"
Name: "{group}\Uninstall {#AppName}"; Filename: "{uninstallexe}"
Name: "{autodesktop}\{#AppName}"; Filename: "{app}\Beyon2Reason.exe"; Tasks: desktopicon

[Run]
Filename: "{app}\Beyon2Reason.exe"; Description: "Launch {#AppName}"; Flags: nowait postinstall skipifsilent
