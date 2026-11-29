; Inno Setup script for PC Health Cleaner.
; Build: iscc /DAppVersion=1.0.0 /DSourceDir=..\publish installer\PcHealthCleaner.iss
; GitHub Actions runs this automatically (see .github/workflows/build.yml).

#ifndef AppVersion
  #define AppVersion "1.0.0"
#endif
#ifndef SourceDir
  #define SourceDir "..\publish"
#endif

#define AppName "PC Health Cleaner"
#define AppExe "PcHealthCleaner.exe"

[Setup]
; Fixed id so upgrades replace the old version instead of installing twice.
AppId={{6A2E3C1B-7F4D-4E8A-9B0C-3D5E7F9A1C2E}
AppName={#AppName}
AppVersion={#AppVersion}
AppVerName={#AppName} {#AppVersion}
AppPublisher=TuaCreations
AppPublisherURL=https://github.com/TuaCreations/pc-health-cleaner
DefaultDirName={autopf}\PC Health Cleaner
DefaultGroupName={#AppName}
DisableProgramGroupPage=yes
; Installs for the current user without an admin prompt; the person can choose "all users" instead.
PrivilegesRequired=lowest
PrivilegesRequiredOverridesAllowed=dialog
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0
OutputDir=..\installer-output
OutputBaseFilename=PcHealthCleaner-Setup-{#AppVersion}
SetupIconFile=..\src\PcHealth.App\Assets\app.ico
UninstallDisplayIcon={app}\{#AppExe}
UninstallDisplayName={#AppName}
Compression=lzma2/max
SolidCompression=yes
WizardStyle=modern

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: "desktopicon"; Description: "Create a desktop shortcut"; GroupDescription: "Shortcuts:"

[Files]
Source: "{#SourceDir}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{autoprograms}\{#AppName}"; Filename: "{app}\{#AppExe}"
Name: "{autodesktop}\{#AppName}"; Filename: "{app}\{#AppExe}"; Tasks: desktopicon

[Run]
Filename: "{app}\{#AppExe}"; Description: "Open {#AppName} now"; Flags: nowait postinstall skipifsilent

; Logs in %LOCALAPPDATA%\PcHealthCleaner are kept on uninstall, so there's always a record of what was cleaned.
