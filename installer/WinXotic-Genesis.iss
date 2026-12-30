#ifndef Payload
  #error Define Payload as the absolute path to the published Windows x64 build
#endif
#ifndef Output
  #error Define Output as the absolute path for release assets
#endif
#define BuildVersion GetStringFileInfo(Payload + "\WinXoticGenesis.exe", "ProductVersion")
#define ProductName "WinXotic Genesis"
#define ProductId "WinXotic.Genesis"
#define AppExe "WinXoticGenesis.exe"

[Setup]
AppId={#ProductId}
AppName={#ProductName}
AppVersion={#BuildVersion}
AppVerName={#ProductName} v{#BuildVersion}
AppPublisher=ItzReallyExotic
AppPublisherURL=https://github.com/ItzReallyExotic/WinXotic-Genesis
AppSupportURL=https://github.com/ItzReallyExotic/WinXotic-Genesis/issues
DefaultDirName={localappdata}\Programs\{#ProductName}
DefaultGroupName={#ProductName}
DisableDirPage=no
DisableProgramGroupPage=yes
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
UninstallDisplayIcon={app}\{#AppExe}
UninstallDisplayName={#ProductName}
SetupIconFile=..\app\favicon.ico
LicenseFile=..\LICENSE
OutputDir={#Output}
OutputBaseFilename=WinXotic-Genesis-Setup-v{#BuildVersion}
Compression=lzma2/fast
SolidCompression=yes
WizardStyle=modern
SetupMutex=Local\WinXotic.Genesis.Maintenance
CloseApplications=yes
RestartApplications=no
#ifdef ProductionSigning
SignTool=WinXotic
SignedUninstaller=yes
SignedUninstallerDir={#SignedUninstallerOutput}
#endif

[Tasks]
Name: desktopicon; Description: "Create a desktop shortcut"; GroupDescription: "Shortcuts:"
Name: startup; Description: "Start WinXotic Genesis and the Axiom background assistant when I sign in (local wake-word voice, controller-to-mouse control before the HUD opens)"; GroupDescription: "Startup:"
Name: playstation; Description: "Set up Exotic PlayStation (official Chiaki-ng download, about 119 MB if needed)"; GroupDescription: "Optional streaming components:"
Name: controllers; Description: "Open missing ViGEmBus and HidHide driver installers (administrator approval and restart may be required)"; GroupDescription: "Optional controller isolation:"; Flags: unchecked; Check: NeedsControllerSetup

[Files]
Source: "{#Payload}\AudioSetup\vc_redist.x64.exe"; DestDir: "{app}\AudioSetup"; Flags: ignoreversion
Source: "{#Payload}\ControllerSetup\ViGEmBus_1.22.0_x64_x86_arm64.exe"; DestDir: "{app}\ControllerSetup"; Flags: ignoreversion
Source: "{#Payload}\ControllerSetup\HidHide_1.5.230_x64.exe"; DestDir: "{app}\ControllerSetup"; Flags: ignoreversion
Source: "{#Payload}\*"; DestDir: "{app}"; Excludes: "vc_redist.x64.exe,ViGEmBus_1.22.0_x64_x86_arm64.exe,HidHide_1.5.230_x64.exe"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{group}\{#ProductName}"; Filename: "{app}\{#AppExe}"; WorkingDir: "{app}"
Name: "{group}\Mixer audio setup"; Filename: "{app}\{#AppExe}"; Parameters: "--mixer-audio-setup"
Name: "{group}\Uninstall {#ProductName}"; Filename: "{uninstallexe}"
Name: "{autodesktop}\{#ProductName}"; Filename: "{app}\{#AppExe}"; WorkingDir: "{app}"; Tasks: desktopicon

[Run]
Filename: "{app}\{#AppExe}"; Parameters: "--mixer-audio-setup"; Description: "Check optional VB-Audio drivers and open setup"; Flags: postinstall unchecked skipifsilent waituntilterminated
Filename: "{app}\{#AppExe}"; WorkingDir: "{app}"; Description: "Launch {#ProductName}"; Flags: nowait postinstall skipifsilent

[UninstallRun]
Filename: "{app}\{#AppExe}"; Parameters: "remove-startup"; Flags: runhidden waituntilterminated; RunOnceId: "WinXoticGenesisRemoveStartup"

[Code]
var
  LegacyUninstall: String;
  LegacyLocation: String;

#include "MixerPrerequisites.iss"

function DriverPresent(Name: String): Boolean;
begin
  Result := RegKeyExists(HKLM64, 'SYSTEM\CurrentControlSet\Services\' + Name) or
    FileExists(ExpandConstant('{sys}\drivers\') + Name + '.sys');
end;

function NeedsControllerSetup: Boolean;
begin
  Result := not WizardSilent and (not DriverPresent('ViGEmBus') or not DriverPresent('HidHide'));
end;

function OfferDriver(Service, Filename, Expected: String): Boolean;
var
  ProgramPath: String;
  Code: Integer;
begin
  Result := True;
  if WizardSilent or DriverPresent(Service) then Exit;
  Result := False;
  ExtractTemporaryFile(Filename);
  ProgramPath := ExpandConstant('{tmp}\') + Filename;
  if CompareText(GetSHA256OfFile(ProgramPath), Expected) <> 0 then
  begin
    MsgBox(Service + ' integrity check failed. The driver was skipped.', mbError, MB_OK);
    Exit;
  end;
  if not ShellExec('runas', ProgramPath, '/norestart', ExpandConstant('{tmp}'),
                   SW_SHOWNORMAL, ewWaitUntilTerminated, Code) then Exit;
  Result := (Code = 0) or (Code = 3010);
end;

procedure OfferControllers;
begin
  if WizardSilent or not WizardIsTaskSelected('controllers') or not NeedsControllerSetup then Exit;
  if MsgBox('These optional system drivers can affect gamepad input. ViGEmBus is retired. HidHide can hide physical controllers when configured. Keep a keyboard or touch input available. Setup leaves isolation off and never removes a shared driver. Open the missing vendor installers now?',
            mbConfirmation, MB_YESNO) <> IDYES then Exit;
  if not OfferDriver('ViGEmBus', 'ViGEmBus_1.22.0_x64_x86_arm64.exe', '89220A7865076B342892F98865F3499FB7C4CFD673159E89D352C360FD014C6A') then Exit;
  if not OfferDriver('HidHide', 'HidHide_1.5.230_x64.exe', 'F4BBBCB82E6258641B887C74BC81C4C5F66E4AA811808DFC304347687B7605F6') then Exit;
  MsgBox('Restart Windows manually before testing controller isolation in Game tools. To undo driver changes, turn off device hiding first and use Windows Installed apps.', mbInformation, MB_OK);
end;

function ExtractExecutable(const Command: String): String;
var
  P: Integer;
begin
  if Copy(Command, 1, 1) = '"' then
  begin
    P := Pos('"', Copy(Command, 2, Length(Command) - 1));
    if P > 0 then
      Result := Copy(Command, 2, P - 1)
    else
      Result := Command;
  end
  else
    Result := Trim(Command);
end;

procedure DetectLegacyInstallation;
var
  Ids: array[0..1] of String;
  I: Integer;
  Key: String;
  UninstallString: String;
begin
  LegacyUninstall := '';
  LegacyLocation := '';
  Ids[0] := 'WinXotic.Desktop_is1';
  Ids[1] := 'WinXotic.Desktop.Preview_is1';
  for I := 0 to 1 do
  begin
    Key := 'Software\Microsoft\Windows\CurrentVersion\Uninstall\' + Ids[I];
    if RegQueryStringValue(HKCU, Key, 'UninstallString', UninstallString) then
    begin
      LegacyUninstall := ExtractExecutable(UninstallString);
      RegQueryStringValue(HKCU, Key, 'InstallLocation', LegacyLocation);
    end;
  end;
end;

function InitializeSetup(): Boolean;
var
  Version: TWindowsVersion;
begin
  GetWindowsVersionEx(Version);
  if (Version.Major < 10) then
  begin
    MsgBox('WinXotic Genesis requires Windows 10 version 2004 or newer (x64).', mbError, MB_OK);
    Result := False;
    Exit;
  end;
  DetectLegacyInstallation;
  Result := True;
end;

procedure BackupUserSettings;
var
  Source, Target: String;
  Stamp: String;
begin
  Source := ExpandConstant('{userappdata}\GHelper\config.json');
  if not FileExists(Source) then Exit;
  Stamp := GetDateTimeString('yyyymmdd-hhnnss', '-', ':');
  Target := ExpandConstant('{userappdata}\GHelper\config.pre-genesis-' + Stamp + '.json');
  if not CopyFile(Source, Target, False) then
    Log('WinXotic Genesis: settings backup could not be created at ' + Target)
  else
    Log('WinXotic Genesis: settings backup created at ' + Target);
end;

function StartupDisabledInConfig: Boolean;
var
  ConfigPath: String;
  Lines: TArrayOfString;
  I: Integer;
begin
  Result := False;
  ConfigPath := ExpandConstant('{userappdata}\GHelper\config.json');
  if not FileExists(ConfigPath) then Exit;
  if LoadStringsFromFile(ConfigPath, Lines) then
    for I := 0 to GetArrayLength(Lines) - 1 do
      if (Pos('"startup_mouse_control": 0', Lines[I]) > 0) or (Pos('"startup_mouse_control":0', Lines[I]) > 0) then
        Result := True;
end;

function MouseControlRequested: Boolean;
begin
  Result := WizardIsTaskSelected('startup') or (ExpandConstant('{param:ENABLEMOUSECONTROL|0}') = '1');
end;

procedure InitializeWizard;
begin
  if StartupDisabledInConfig and (WizardForm.TasksList.Items.Count > 0) then
    WizardForm.TasksList.Checked[0] := False;
end;

procedure VerifyIntelligencePayload;
var
  Model, Svg, Notices, Llama, Vulkan, Kokoro, Misaki, Onnx, Voice, WhisperBase, WhisperSmall, WhisperRuntime, KwsEncoder, KwsTokens, Sherpa: String;
begin
  // Inno Setup Pascal strings use backslash escapes; doubled backslashes are required here.
  // This check runs at ssPostInstall, after [Files] has copied the payload into {app}.
  Model := ExpandConstant('{app}\\Intelligence\\Assets\\Qwen3-4B-Instruct-2507-Q4_K_M.gguf');
  Svg := ExpandConstant('{app}\\Intelligence\\Assets\\atomic-core.svg');
  Notices := ExpandConstant('{app}\\Intelligence\\Assets\\THIRD_PARTY_NOTICES.md');
  Llama := ExpandConstant('{app}\\LLamaSharp.dll');
  Vulkan := ExpandConstant('{app}\\runtimes\\win-x64\\native\\vulkan\\llama.dll');
  Kokoro := ExpandConstant('{app}\\KokoroSharp.dll');
  Misaki := ExpandConstant('{app}\\MisakiSharp.dll');
  Onnx := ExpandConstant('{app}\\onnxruntime.dll');
  Voice := ExpandConstant('{app}\\voices\\af_heart.npy');
  WhisperBase := ExpandConstant('{app}\\Intelligence\\Assets\\ggml-base.en.bin');
  WhisperSmall := ExpandConstant('{app}\\Intelligence\\Assets\\ggml-small.en-q5_1.bin');
  WhisperRuntime := ExpandConstant('{app}\\runtimes\\win-x64\\whisper.dll');
  KwsEncoder := ExpandConstant('{app}\\Intelligence\\Assets\\kws\\encoder-epoch-12-avg-2-chunk-16-left-64.int8.onnx');
  KwsTokens := ExpandConstant('{app}\\Intelligence\\Assets\\kws\\tokens.txt');
  Sherpa := ExpandConstant('{app}\\sherpa-onnx.dll');
#ifdef RequireModel
  if not FileExists(Model) then
    RaiseException('Axiom Intelligence model is missing from the installer payload.');
#endif
  if not FileExists(Svg) then
    RaiseException('Atomic Core asset is missing from the installer payload.');
  if not FileExists(Notices) then
    RaiseException('Third-party notices are missing from the installer payload.');
  if not FileExists(Llama) then
    RaiseException('Axiom Intelligence runtime is missing from the installer payload.');
  if not FileExists(Vulkan) then
    RaiseException('Axiom Intelligence Vulkan runtime is missing from the installer payload.');
  if not FileExists(Kokoro) then
    RaiseException('Axiom neural voice runtime is missing from the installer payload.');
  if not FileExists(Misaki) then
    RaiseException('Axiom neural voice phonemizer is missing from the installer payload.');
  if not FileExists(Onnx) then
    RaiseException('Axiom ONNX runtime is missing from the installer payload.');
  if not FileExists(Voice) then
    RaiseException('Axiom neural voice files are missing from the installer payload.');
  if not FileExists(WhisperBase) then
    RaiseException('Axiom speech recognition base model is missing from the installer payload.');
  if not FileExists(WhisperSmall) then
    RaiseException('Axiom speech recognition accuracy model is missing from the installer payload.');
  if not FileExists(WhisperRuntime) then
    RaiseException('Axiom speech recognition runtime is missing from the installer payload.');
  if not FileExists(KwsEncoder) then
    RaiseException('Axiom local wake-word model is missing from the installer payload.');
  if not FileExists(KwsTokens) then
    RaiseException('Axiom wake-word vocabulary is missing from the installer payload.');
  if not FileExists(Sherpa) then
    RaiseException('Axiom wake-word runtime is missing from the installer payload.');
end;

procedure RunHelper(const Parameters: String);
var
  ResultCode: Integer;
begin
  Exec(ExpandConstant('{app}\{#AppExe}'), Parameters, ExpandConstant('{app}'), SW_HIDE, ewWaitUntilTerminated, ResultCode);
end;

procedure CurStepChanged(CurStep: TSetupStep);
var
  ResultCode: Integer;
begin
  if CurStep = ssInstall then
  begin
    BackupUserSettings;
    Exit;
  end;
  if CurStep <> ssPostInstall then Exit;

  VerifyIntelligencePayload;
  OfferControllers;

  if MouseControlRequested and not StartupDisabledInConfig then
  begin
    WizardForm.StatusLabel.Caption := 'Registering WinXotic Genesis startup, Axiom background assistant and mouse control for this account...';
    RunHelper('schedule-startup');
  end
  else
  begin
    WizardForm.StatusLabel.Caption := 'Removing the previous WinXotic startup entry...';
    RunHelper('remove-startup');
  end;

  if (LegacyUninstall <> '') and FileExists(LegacyUninstall) then
  begin
    WizardForm.StatusLabel.Caption := 'Migrating from the previous WinXotic installation...';
    Exec(LegacyUninstall, '/VERYSILENT /SUPPRESSMSGBOXES /NORESTART', ExpandConstant('{app}'), SW_HIDE, ewWaitUntilTerminated, ResultCode);
    Log('WinXotic Genesis: previous WinXotic uninstall result ' + IntToStr(ResultCode));
  end;

  if WizardIsTaskSelected('playstation') then
  begin
    WizardForm.StatusLabel.Caption := 'Checking the official PlayStation Remote Play component...';
    if (not Exec(ExpandConstant('{app}\{#AppExe}'), 'provision-playstation',
      ExpandConstant('{app}'), SW_HIDE, ewWaitUntilTerminated, ResultCode)) or (ResultCode <> 0) then
      SuppressibleMsgBox('WinXotic Genesis was installed. The PlayStation component needs another attempt. Open Exotic PlayStation in WinXotic Genesis to finish setup.',
        mbInformation, MB_OK, IDOK);
  end;
end;
