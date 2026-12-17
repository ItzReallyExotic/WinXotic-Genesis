#ifndef Payload
  #error Define Payload as the absolute path to the published Windows x64 build
#endif
#ifndef Output
  #error Define Output as the absolute path for release assets
#endif
#define BuildVersion GetStringFileInfo(Payload + "\WinXotic.exe", "ProductVersion")

#if Pos("-", BuildVersion) > 0
  #define ProductName "WinXotic Preview"
  #define ProductId "WinXotic.Desktop.Preview"
#else
  #define ProductName "WinXotic"
  #define ProductId "WinXotic.Desktop"
#endif

[Setup]
AppId={#ProductId}
AppName={#ProductName}
AppVersion={#BuildVersion}
AppPublisher=ItzReallyExotic
AppPublisherURL=https://github.com/ItzReallyExotic/WinXotic-Release
DefaultDirName={localappdata}\Programs\{#ProductName}
DefaultGroupName={#ProductName}
DisableProgramGroupPage=yes
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
UninstallDisplayIcon={app}\WinXotic.exe
SetupIconFile=..\app\favicon.ico
LicenseFile=..\LICENSE
OutputDir={#Output}
OutputBaseFilename=WinXotic-v{#BuildVersion}-Setup-x64
Compression=lzma2/fast
SolidCompression=yes
WizardStyle=modern
#ifdef ProductionSigning
SignTool=WinXotic
SignedUninstaller=yes
SignedUninstallerDir={#SignedUninstallerOutput}
#endif
CloseApplications=yes

[Tasks]
Name: playstation; Description: "Set up Exotic PlayStation (official Chiaki-ng download, about 119 MB if needed)"; GroupDescription: "Streaming components:"

[Files]
Source: "{#Payload}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{group}\{#ProductName}"; Filename: "{app}\WinXotic.exe"; WorkingDir: "{app}"
Name: "{group}\Uninstall {#ProductName}"; Filename: "{uninstallexe}"

[Run]
Filename: "{app}\WinXotic.exe"; WorkingDir: "{app}"; Description: "Launch WinXotic"; Flags: nowait postinstall skipifsilent

[Code]
procedure CurStepChanged(CurStep: TSetupStep);
var
  ResultCode: Integer;
begin
  if (CurStep <> ssPostInstall) or not WizardIsTaskSelected('playstation') then
    Exit;
  WizardForm.StatusLabel.Caption := 'Checking the official PlayStation Remote Play component...';
  if (not Exec(ExpandConstant('{app}\WinXotic.exe'), 'provision-playstation',
    ExpandConstant('{app}'), SW_HIDE, ewWaitUntilTerminated, ResultCode)) or (ResultCode <> 0) then
    SuppressibleMsgBox('WinXotic was installed. The PlayStation component needs another attempt. Open Exotic PlayStation in WinXotic to finish setup.',
      mbInformation, MB_OK, IDOK);
end;
