#define MyAppName "Shamm Watermark"
#define MyAppExe "ShammWatermark.exe"

#ifndef Arch
  #define Arch "x64"
#endif

[Setup]
AppId={{8F3C2A91-6B47-4E10-9C3D-5A91E7B2046F}
AppName={#MyAppName}
AppVersion=1.0.0
AppPublisher=9 Multimedia and IT Solutions
DefaultDirName={localappdata}\ShammWatermark
DefaultGroupName={#MyAppName}
DisableProgramGroupPage=yes
OutputDir=..\publish
OutputBaseFilename=ShammWatermark-win-{#Arch}-setup
Compression=lzma
SolidCompression=yes
#if Arch == "x64"
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
#else
ArchitecturesAllowed=x86
#endif
PrivilegesRequired=lowest
UninstallDisplayIcon={app}\{#MyAppExe}

[Files]
Source: "..\publish\win-{#Arch}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs

[Icons]
Name: "{autodesktop}\{#MyAppName}"; Filename: "{app}\{#MyAppExe}"
Name: "{group}\{#MyAppName}"; Filename: "{app}\{#MyAppExe}"

[Run]
Filename: "{app}\{#MyAppExe}"; Description: "Start Shamm Watermark"; Flags: nowait postinstall skipifsilent
