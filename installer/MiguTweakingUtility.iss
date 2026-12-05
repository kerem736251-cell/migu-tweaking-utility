; Inno Setup script for Migu Tweaking Utility (Windows 10/11, 64-bit).
; Build the app first:  dotnet publish src\Migu.App -c Release -r win-x64 --self-contained true -o publish
; Then compile this script with Inno Setup 6 (ISCC.exe installer\MiguTweakingUtility.iss).

#define AppName "Migu Tweaking Utility"
#ifndef AppVersion
  #define AppVersion "1.0.0"
#endif
#ifndef AppBuild
  #define AppBuild AppVersion + ".0"
#endif
#define AppExe "MiguTweakingUtility.exe"

[Setup]
AppId={{6B3E7C1A-9F2D-4E8B-A5C4-2D1F0E9B8A77}
AppName={#AppName}
AppVersion={#AppVersion}
AppPublisher=Migu Tweaks
AppPublisherURL=https://discord.gg/ZPDD3afJK
DefaultDirName={autopf}\Migu Tweaking Utility
DefaultGroupName={#AppName}
DisableProgramGroupPage=yes
OutputDir=..\release
OutputBaseFilename=MiguTweakingUtility-Setup-{#AppBuild}
VersionInfoVersion={#AppBuild}
SetupIconFile=..\src\Migu.App\Assets\migu.ico
UninstallDisplayIcon={app}\{#AppExe}
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0.19041
Compression=lzma2/max
SolidCompression=yes
WizardStyle=modern
PrivilegesRequired=admin
CloseApplications=yes
RestartApplications=yes

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"
Name: "german"; MessagesFile: "compiler:Languages\German.isl"

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"

[Files]
Source: "..\publish\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{group}\{#AppName}"; Filename: "{app}\{#AppExe}"
Name: "{autodesktop}\{#AppName}"; Filename: "{app}\{#AppExe}"; Tasks: desktopicon

[Run]
Filename: "{app}\{#AppExe}"; Description: "{cm:LaunchProgram,{#AppName}}"; Flags: nowait postinstall skipifsilent
