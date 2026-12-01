; VI-Launcher installer: the launcher alone, per user, no admin. victory.exe is built by the
; launcher on its first start (Install on Home), from VIctory-NVIDIA's source with our interface.
#define MyAppName "VI-Launcher"
#define MyAppVersion "2.0.1.4"
#define MyAppPublisher "VIctory-NVIDIA"
#define MyAppExeName "VI-Launcher.exe"

[Setup]
AppId={{D5E92BBF-B9F3-4CAB-8C83-A32D0390495C}
AppName={#MyAppName}
AppVersion={#MyAppVersion}
AppPublisher={#MyAppPublisher}
DefaultDirName={localappdata}\Programs\VI-Launcher
DefaultGroupName=VI-Launcher
DisableProgramGroupPage=yes
PrivilegesRequired=lowest
OutputDir=..\dist
OutputBaseFilename=VI-Launcher-Setup
SetupIconFile=..\.build\vi-launcher.ico
Compression=lzma2/max
SolidCompression=yes
WizardStyle=modern
ShowLanguageDialog=no
LicenseFile=..\LICENSE
ArchitecturesAllowed=x64compatible
UninstallDisplayIcon={app}\{#MyAppExeName}
VersionInfoVersion=2.0.1.4
VersionInfoProductName=VI-Launcher

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"
Name: "russian"; MessagesFile: "compiler:Languages\Russian.isl"

[CustomMessages]
russian.DotNet48Missing=Для запуска VI-Launcher нужен .NET Framework 4.8.`n`nВ Windows 10/11 он уже установлен. Если его нет, установите с https://dotnet.microsoft.com/download/dotnet-framework/net48 и запустите установщик снова.
english.DotNet48Missing=VI-Launcher needs .NET Framework 4.8.`n`nWindows 10/11 already has it. If not, install it from https://dotnet.microsoft.com/download/dotnet-framework/net48 and run this setup again.

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"; Flags: checkedonce

[Files]
Source: "payload\VI-Launcher.exe"; DestDir: "{app}"; Flags: ignoreversion
Source: "README-RU.txt"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\LICENSE"; DestDir: "{app}"; DestName: "LICENSE.txt"; Flags: ignoreversion

[Icons]
Name: "{group}\VI-Launcher"; Filename: "{app}\{#MyAppExeName}"; IconFilename: "{app}\{#MyAppExeName}"; Comment: "VIctory-NVIDIA launcher"
Name: "{autodesktop}\VI-Launcher"; Filename: "{app}\{#MyAppExeName}"; IconFilename: "{app}\{#MyAppExeName}"; Tasks: desktopicon

[Run]
Filename: "{app}\{#MyAppExeName}"; Description: "{cm:LaunchProgram,VI-Launcher}"; Flags: nowait postinstall skipifsilent

[Code]
function IsDotNet48(): Boolean;
var
  Release: Cardinal;
begin
  Result := RegQueryDWordValue(HKLM, 'SOFTWARE\Microsoft\NET Framework Setup\NDP\v4\Full', 'Release', Release) and (Release >= 528040);
  if not Result then
    Result := RegQueryDWordValue(HKLM, 'SOFTWARE\WOW6432Node\Microsoft\NET Framework Setup\NDP\v4\Full', 'Release', Release) and (Release >= 528040);
end;

function InitializeSetup(): Boolean;
begin
  Result := IsDotNet48();
  if not Result then
    MsgBox(ExpandConstant('{cm:DotNet48Missing}'), mbError, MB_OK);
end;
