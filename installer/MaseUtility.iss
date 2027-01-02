; Mase Utility Inno Setup 6 script
; Build via: build\build-release.ps1 -Version 1.0.0-beta.1

#ifndef AppVersion
  #define AppVersion "1.0.0-beta.1"
#endif

#define AppName "Mase Utility"
#define AppPublisher "dzpsy"
#define AppURL "https://github.com/dzpsy/MaseUtility"
#define AppExeName "MaseUtility.exe"

[Setup]
AppId={{8E9B7D4A-4C61-4F3B-9E12-7A4D8B2C5F01}
AppName={#AppName}
AppVersion={#AppVersion}
AppVerName={#AppName} {#AppVersion}
AppPublisher={#AppPublisher}
AppCopyright=Copyright (C) 2026-2027 dzpsy
AppPublisherURL={#AppURL}
AppSupportURL={#AppURL}/issues
AppUpdatesURL={#AppURL}/releases
DefaultDirName={autopf}\{#AppName}
DefaultGroupName={#AppName}
DisableProgramGroupPage=yes
PrivilegesRequired=admin
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0.22000
WizardStyle=modern
SetupIconFile=..\Win11GamingOptimizer\Assets\mase_logo.ico
UninstallDisplayIcon={app}\{#AppExeName}
OutputDir=..\publish
OutputBaseFilename=MaseUtility-Setup-{#AppVersion}
Compression=lzma2
SolidCompression=yes
CloseApplications=force
CloseApplicationsFilter=MaseUtility.exe
ShowLanguageDialog=yes
UsePreviousLanguage=yes

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"
Name: "german"; MessagesFile: "compiler:Languages\German.isl"

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"; Flags: unchecked

[Files]
Source: "..\publish\{#AppExeName}"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
Name: "{autoprograms}\{#AppName}"; Filename: "{app}\{#AppExeName}"
Name: "{autodesktop}\{#AppName}"; Filename: "{app}\{#AppExeName}"; Tasks: desktopicon

[Registry]
Root: HKLM; Subkey: "SOFTWARE\Mase Utility"; ValueType: string; ValueName: "InstallPath"; ValueData: "{app}"; Flags: uninsdeletekey
Root: HKLM; Subkey: "SOFTWARE\Mase Utility"; ValueType: string; ValueName: "Language"; ValueData: "{code:GetLangCode}"; Flags: uninsdeletekey

[Run]
Filename: "{app}\{#AppExeName}"; Description: "{cm:LaunchProgram,{#StringChange(AppName, '&', '&&')}}"; Flags: nowait postinstall skipifsilent runascurrentuser
Filename: "{app}\{#AppExeName}"; Flags: nowait postinstall skipifnotsilent runascurrentuser; Check: ShouldRelaunch

[Code]
function GetLangCode(Param: string): string;
begin
  if ActiveLanguage = 'german' then
    Result := 'de'
  else
    Result := 'en';
end;

function ShouldRelaunch(): Boolean;
begin
  Result := ExpandConstant('{param:RELAUNCH|0}') = '1';
end;

