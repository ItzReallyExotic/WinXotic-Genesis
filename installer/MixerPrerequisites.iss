// Shared by the per-user Genesis and Mixer installers. The runtime is machine-wide.
// Never uninstall a shared Microsoft runtime or a third-party audio driver.
function CurrentVcFile(Name: String): Boolean;
var
  Hi, Lo: Cardinal;
begin
  Result := False;
  if GetVersionNumbers(ExpandConstant('{sys}\') + Name, Hi, Lo) then
    Result := (Hi > 917556) or ((Hi = 917556) and ((Lo shr 16) >= 37029));
end;

function VcReady: Boolean;
begin
  Result := CurrentVcFile('vcruntime140.dll') and CurrentVcFile('vcruntime140_1.dll') and
    CurrentVcFile('msvcp140.dll');
end;

function PrepareToInstall(var NeedsRestart: Boolean): String;
var
  Runtime, Args: String;
  Code: Integer;
begin
  Result := '';
#ifdef GenesisUpgrade
  try
    Result := UpgradeProblem();
  except
    Result := 'Cannot write to this installation folder. Check permissions or choose a writable per-user folder.';
  end;
  if Result <> '' then Exit;
#endif
  if VcReady then Exit;
  Result := 'Microsoft Visual C++ x64 14.52.37029 or newer is required. Run the Microsoft installer, then retry setup.';
  if WizardSilent then Exit;
  if MsgBox('Microsoft Visual C++ x64 is needed for audio processing. Open the included Microsoft installer now? Windows may request administrator approval.', mbConfirmation, MB_YESNO) <> IDYES then Exit;
  ExtractTemporaryFile('vc_redist.x64.exe');
  Runtime := ExpandConstant('{tmp}\vc_redist.x64.exe');
  if CompareText(GetSHA256OfFile(Runtime), '9C02C9ED120F671B900E6B9471D890E3B2414117A7E53F4AE2E855466FA2B7C9') <> 0 then
  begin
    Result := 'Microsoft runtime integrity check failed. Obtain a new WinXotic installer.';
    Exit;
  end;
  Args := '/install /norestart';
  if not ShellExec('runas', Runtime, Args, ExpandConstant('{tmp}'), SW_SHOWNORMAL, ewWaitUntilTerminated, Code) then Exit;
  if (Code = 3010) or (Code = 1641) then
  begin
    Result := 'The Microsoft runtime requires a restart. Restart Windows manually, then run setup again.';
    Exit;
  end;
  if VcReady then Result := '';
end;
