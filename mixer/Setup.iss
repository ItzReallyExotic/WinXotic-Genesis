[Setup]
AppId=WinXotic.Mixer
AppName=WinXotic Mixer
AppVersion=1.0.1
AppPublisher=WinXotic
DefaultDirName={localappdata}\Programs\WinXotic Mixer
DefaultGroupName=WinXotic Mixer
PrivilegesRequired=lowest
WizardStyle=modern
DisableWelcomePage=no
DisableDirPage=no
DisableProgramGroupPage=yes
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0.20348
OutputDir={#Dist}
OutputBaseFilename=WinXotic-Mixer-Setup-1.0.1-x64
Compression=lzma2/fast
SolidCompression=yes
UninstallDisplayIcon={app}\WinXoticMixer.exe
SetupIconFile=..\app\favicon.ico
InfoBeforeFile=Readme.txt
CloseApplications=no
AppMutex=Local\WinXotic.Mixer.Desktop
[Tasks]
Name: desktopicon; Description: "Create a desktop shortcut"; Flags: unchecked
[Files]
Source: "{#Payload}\AudioSetup\vc_redist.x64.exe"; DestDir: "{app}\AudioSetup"; Flags: ignoreversion
Source: "{#Payload}\*"; DestDir: "{app}"; Excludes: "vc_redist.x64.exe"; Flags: ignoreversion recursesubdirs createallsubdirs
Source: "Readme.txt"; DestDir: "{app}"; Flags: ignoreversion
[Icons]
Name: "{group}\WinXotic Mixer"; Filename: "{app}\WinXoticMixer.exe"
Name: "{group}\Mixer audio setup"; Filename: "{app}\WinXoticMixer.exe"; Parameters: "--mixer-audio-setup"
Name: "{group}\Mixer setup guide"; Filename: "{app}\Readme.txt"
Name: "{autodesktop}\WinXotic Mixer"; Filename: "{app}\WinXoticMixer.exe"; Tasks: desktopicon
[Run]
Filename: "{app}\WinXoticMixer.exe"; Parameters: "--mixer-audio-setup"; Description: "Check optional VB-Audio drivers and open setup"; Flags: postinstall unchecked skipifsilent waituntilterminated
Filename: "{app}\WinXoticMixer.exe"; Description: "Open WinXotic Mixer"; Flags: nowait postinstall skipifsilent

[Code]
#include "..\installer\MixerPrerequisites.iss"

function InitializeUninstall(): Boolean;
begin
  Result := not CheckForMutexes('Local\WinXotic.Mixer.Desktop');
  if not Result then
    SuppressibleMsgBox('Quit WinXotic Mixer from its tray icon before uninstalling. To restore saved Windows defaults first, choose Settings > Restore Original Windows Audio.', mbInformation, MB_OK, IDOK);
end;

procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
var
  Existing: String;
  RunKey: String;
begin
  RunKey := 'Software\Microsoft\Windows\CurrentVersion\Run';
  if (CurUninstallStep = usUninstall) and
     RegQueryStringValue(HKCU, RunKey, 'WinXoticMixer', Existing) and
     (CompareText(Existing, ExpandConstant('"{app}\WinXoticMixer.exe" --tray')) = 0) then
    RegDeleteValue(HKCU, RunKey, 'WinXoticMixer');
end;
