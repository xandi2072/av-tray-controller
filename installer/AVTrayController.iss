; AV Tray Controller – Inno-Setup-Skript
; Bauen: build.bat (lokal) oder GitHub Actions. Version von außen: ISCC /DAppVersion=1.2.3

#ifndef AppVersion
  #define AppVersion "1.1.0"
#endif
#define AppName "AV Tray Controller"
#define AppExe "AVTrayController.exe"
#define RunValue "AVTrayController"

[Setup]
AppId={{8F3C2B71-4E5A-4C8E-9B1D-6A2F0C7E9D41}
AppName={#AppName}
AppVersion={#AppVersion}
AppVerName={#AppName} {#AppVersion}
AppPublisher=Andreas Stegmann
DefaultDirName={autopf}\{#AppName}
DefaultGroupName={#AppName}
DisableProgramGroupPage=yes
; Installation pro Benutzer ohne Admin-Rechte (auf Wunsch für alle Benutzer)
PrivilegesRequired=lowest
PrivilegesRequiredOverridesAllowed=dialog
OutputDir=..\dist
OutputBaseFilename=AVTrayController-Setup-{#AppVersion}
SetupIconFile=..\assets\app.ico
UninstallDisplayIcon={app}\{#AppExe}
UninstallDisplayName={#AppName}
LicenseFile=..\LICENSE
Compression=lzma2
SolidCompression=yes
WizardStyle=modern
CloseApplications=force
RestartApplications=no
LanguageDetectionMethod=uilanguage
ShowLanguageDialog=no

[Languages]
; Sprache wie die Windows-Oberfläche: Deutsch bei deutschem Windows, sonst Englisch (erste Sprache = Rückfall)
Name: "english"; MessagesFile: "compiler:Default.isl"
Name: "german"; MessagesFile: "compiler:Languages\German.isl"

[CustomMessages]
german.AutoStart=Mit Windows starten
german.Additional=Zusätzlich:
english.AutoStart=Start with Windows
english.Additional=Additional options:

[Tasks]
Name: "autostart"; Description: "{cm:AutoStart}"; GroupDescription: "{cm:Additional}"
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"; Flags: unchecked

[Files]
Source: "..\dist\{#AppExe}"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\LICENSE"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\README.md"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
Name: "{autoprograms}\{#AppName}"; Filename: "{app}\{#AppExe}"
Name: "{autodesktop}\{#AppName}"; Filename: "{app}\{#AppExe}"; Tasks: desktopicon

[Registry]
; Autostart (gleicher Eintrag, den das Programm selbst über "Mit Windows starten" setzt)
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueType: string; ValueName: "{#RunValue}"; ValueData: """{app}\{#AppExe}"" --autostart"; Tasks: autostart
; Beim Deinstallieren: Autostart-Eintrag und Einstellungen entfernen
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueType: none; ValueName: "{#RunValue}"; Flags: uninsdeletevalue
Root: HKCU; Subkey: "Software\AVTrayController"; ValueType: none; Flags: uninsdeletekey

[Run]
Filename: "{app}\{#AppExe}"; Description: "{cm:LaunchProgram,{#AppName}}"; Flags: nowait postinstall skipifsilent

[UninstallRun]
Filename: "{cmd}"; Parameters: "/c taskkill /im {#AppExe} /f"; Flags: runhidden; RunOnceId: "StopApp"
