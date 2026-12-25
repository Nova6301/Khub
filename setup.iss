[Setup]
AppId={{7B1F0B64-2C0E-4E0A-9B53-6C1D2A4F8E21}
AppName=Khub
AppVersion=6.8.0
AppPublisher=Khub
DefaultDirName={autopf}\Khub
DefaultGroupName=Khub
DisableProgramGroupPage=yes
PrivilegesRequired=lowest
PrivilegesRequiredOverridesAllowed=dialog
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0
AppMutex=KhubSingleInstance
OutputDir=dist
OutputBaseFilename=Khub-Setup
SetupIconFile=build\khub.ico
UninstallDisplayIcon={app}\Khub.exe
UninstallDisplayName=Khub
Compression=lzma2
SolidCompression=yes
WizardStyle=modern

[Languages]
Name: "tr"; MessagesFile: "compiler:Languages\Turkish.isl"
Name: "en"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"
Name: "cputemp"; Description: "{cm:CpuTemp}"; GroupDescription: "{cm:Extras}"; Check: NoDriver

[CustomMessages]
tr.Extras=Ek özellikler:
tr.CpuTemp=İşlemci sıcaklığını göster (PawnIO sürücüsünü de kurar)
tr.CpuTempBusy=İşlemci sıcaklığı hazırlanıyor…
en.Extras=Extras:
en.CpuTemp=Show the CPU temperature (also installs the PawnIO driver)
en.CpuTempBusy=Preparing the CPU temperature…
tr.Blocked=Antivirüs programı Khub'ın yeni sürümünü engelledi.
en.Blocked=The antivirus program blocked the new version of Khub.
tr.KeptOld=Önceki sürüm geri kondu, kullanmaya devam edebilirsin.
en.KeptOld=The previous version was put back and keeps working.

[Files]
Source: "dist\Khub.exe"; DestDir: "{app}"; Flags: ignoreversion
Source: "THIRD-PARTY.md"; DestDir: "{app}"; Flags: ignoreversion
Source: "licenses\*"; DestDir: "{app}\licenses"; Flags: ignoreversion

[Icons]
Name: "{autoprograms}\Khub"; Filename: "{app}\Khub.exe"
Name: "{autodesktop}\Khub"; Filename: "{app}\Khub.exe"; Tasks: desktopicon

[Registry]
; Remove the "start with Windows" entry on uninstall
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueType: none; ValueName: "Khub"; Flags: uninsdeletevalue dontcreatekey

[UninstallRun]
Filename: "{sys}\schtasks.exe"; Parameters: "/Delete /TN ""Khub AutoClean"" /F"; Flags: runhidden; RunOnceId: "KhubAutoClean"
Filename: "{sys}\schtasks.exe"; Parameters: "/Delete /TN ""Khub Start"" /F"; Flags: runhidden; RunOnceId: "KhubStart"
; The phone panel firewall rule, if it was made (needs administrator rights; skipped otherwise)
Filename: "{sys}\netsh.exe"; Parameters: "advfirewall firewall delete rule name=""Khub phone panel"""; Flags: runhidden; RunOnceId: "KhubPhoneRule"; Check: IsAdmin

[Run]
Filename: "{app}\Khub.exe"; Description: "{cm:LaunchProgram,Khub}"; Flags: nowait postinstall skipifsilent
; In-app update: reopen Khub when done
Filename: "{app}\Khub.exe"; Parameters: "--restart"; Flags: nowait runasoriginaluser; Check: Relaunch

[Code]
function Relaunch: Boolean;
begin
  Result := ExpandConstant('{param:RELAUNCH|0}') = '1';
end;

function NoDriver: Boolean;
begin
  Result := not FileExists(ExpandConstant('{commonpf64}\PawnIO\PawnIOLib.dll'));
end;

// The new version must be seen to open; if an antivirus refuses it, the previous one comes back
procedure CheckNew;
var
  Code: Integer;
  Exe, Text: String;
begin
  Exe := ExpandConstant('{app}\Khub.exe');
  if Exec(Exe, '--check', '', SW_HIDE, ewWaitUntilTerminated, Code) and (Code = 0) and FileExists(Exe) then begin
    DeleteFile(Exe + '.old');
    Exit;
  end;
  Text := CustomMessage('Blocked');
  if FileExists(Exe + '.old') then begin
    DeleteFile(Exe);
    if RenameFile(Exe + '.old', Exe) then Text := Text + #13#10#13#10 + CustomMessage('KeptOld');
  end;
  MsgBox(Text, mbError, MB_OK);
end;

// Never during silent updates: the driver is installed only by someone who saw the choice
procedure CurStepChanged(CurStep: TSetupStep);
var
  Code: Integer;
begin
  if CurStep = ssInstall then CopyFile(ExpandConstant('{app}\Khub.exe'), ExpandConstant('{app}\Khub.exe.old'), False);
  if CurStep = ssPostInstall then CheckNew;
  if (CurStep = ssPostInstall) and not WizardSilent and NoDriver and WizardIsTaskSelected('cputemp') then begin
    WizardForm.StatusLabel.Caption := CustomMessage('CpuTempBusy');
    ShellExec('runas', ExpandConstant('{app}\Khub.exe'), '--install-temp', '', SW_HIDE, ewWaitUntilTerminated, Code);
  end;
end;

function InitializeSetup: Boolean;
var
  I: Integer;
begin
  // Wait for the Khub that started the update to close
  if Relaunch then begin
    for I := 1 to 50 do begin
      if not CheckForMutexes('KhubSingleInstance') then Break;
      Sleep(200);
    end;
    Sleep(800);
  end;
  Result := True;
end;
