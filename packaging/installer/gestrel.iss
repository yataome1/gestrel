; Inno Setup 6 script. Built by .github/workflows/release.yml:
;   ISCC /DAppVersion=0.9.0 /DSourceDir=out\app /DArch=x64compatible /DRid=win-x64 gestrel.iss
; Per-user install, no admin rights needed. Gestrel.exe is Native AOT; Gestrel.Settings.exe needs the
; .NET 10 Desktop Runtime (ADR 0003), which is checked below.

#ifndef AppVersion
  #define AppVersion "0.0.0"
#endif
#ifndef SourceDir
  #define SourceDir "..\..\out\app"
#endif
#ifndef Arch
  #define Arch "x64compatible"
#endif
#ifndef Rid
  #define Rid "win-x64"
#endif

[Setup]
AppId={{6F1E2B7C-4A0D-4C55-9E2B-3B7A1E0C9D41}
AppName=Gestrel
AppVersion={#AppVersion}
AppPublisher=Gestrel contributors
AppPublisherURL=https://github.com/yataome1/gestrel
DefaultDirName={localappdata}\Programs\Gestrel
DefaultGroupName=Gestrel
DisableProgramGroupPage=yes
PrivilegesRequired=lowest
PrivilegesRequiredOverridesAllowed=dialog
ArchitecturesAllowed={#Arch}
ArchitecturesInstallIn64BitMode={#Arch}
MinVersion=10.0.22621
OutputBaseFilename=Gestrel-{#AppVersion}-{#Rid}-setup
SetupIconFile=..\..\assets\gestrel.ico
UninstallDisplayIcon={app}\Gestrel.exe
Compression=lzma2/ultra64
SolidCompression=yes
WizardStyle=modern
CloseApplications=force
RestartApplications=no
LicenseFile=..\..\LICENSE

[Languages]
Name: "en"; MessagesFile: "compiler:Default.isl"
Name: "zh"; MessagesFile: "ChineseSimplified.isl"

[Tasks]
Name: "autostart"; Description: "{cm:AutoStartProgram,Gestrel}"; GroupDescription: "{cm:AdditionalIcons}"
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"; Flags: unchecked

[Files]
Source: "{#SourceDir}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs

[Icons]
Name: "{autoprograms}\Gestrel"; Filename: "{app}\Gestrel.exe"
Name: "{autoprograms}\Gestrel Settings"; Filename: "{app}\Gestrel.Settings.exe"
Name: "{autodesktop}\Gestrel"; Filename: "{app}\Gestrel.exe"; Tasks: desktopicon

[Registry]
; The daemon keeps this value in sync with settings.startWithWindows afterwards.
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueType: string; ValueName: "Gestrel"; \
  ValueData: """{app}\Gestrel.exe"" --autostart"; Flags: uninsdeletevalue; Tasks: autostart

[Run]
Filename: "{app}\Gestrel.exe"; Description: "{cm:LaunchProgram,Gestrel}"; Flags: nowait postinstall skipifsilent

[UninstallRun]
Filename: "{sys}\taskkill.exe"; Parameters: "/IM Gestrel.exe /F"; Flags: runhidden; RunOnceId: "KillDaemon"
Filename: "{sys}\taskkill.exe"; Parameters: "/IM Gestrel.Settings.exe /F"; Flags: runhidden; RunOnceId: "KillSettings"

; Do not blanket-delete {app} on uninstall so any user-placed portable config.json is preserved.

[Code]
function DesktopRuntimeInstalled(): Boolean;
var
  FindRec: TFindRec;
begin
  Result := FindFirst(ExpandConstant('{commonpf64}\dotnet\shared\Microsoft.WindowsDesktop.App\10.*'), FindRec);
  if Result then FindClose(FindRec);
end;

procedure CurStepChanged(CurStep: TSetupStep);
var
  ErrorCode: Integer;
begin
  if (CurStep = ssDone) and (not WizardSilent) and (not DesktopRuntimeInstalled()) then
  begin
    if MsgBox('Gestrel''s gestures work now. The settings window needs the .NET 10 Desktop Runtime (about 55 MB, shared by all apps). Open the download page?'
      + #13#10#13#10 + '手势功能已可使用。设置界面需要 .NET 10 桌面运行时（约 55 MB，各程序共用）。是否打开下载页面？',
      mbConfirmation, MB_YESNO) = IDYES then
      ShellExec('open', 'https://dotnet.microsoft.com/download/dotnet/10.0', '', '', SW_SHOWNORMAL, ewNoWait, ErrorCode);
  end;
end;

procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
var
  ResultCode: Integer;
begin
  if CurUninstallStep = usUninstall then
  begin
    { Remove the per-user autostart value even if the user enabled it from the settings app. }
    RegDeleteValue(HKCU, 'Software\Microsoft\Windows\CurrentVersion\Run', 'Gestrel');
    { The elevated logon task (FR-26) needs admin rights to delete; try silently. }
    Exec(ExpandConstant('{sys}\schtasks.exe'), '/Delete /TN "Gestrel (elevated)" /F', '', SW_HIDE, ewWaitUntilTerminated, ResultCode);
  end;
end;
