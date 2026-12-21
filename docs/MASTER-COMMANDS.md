# Local command record

Historical PowerShell commands by phase from the repository root. These are separate sessions. Do not run as one script. The checkpoint and packaging commands are one-time operations. Preserve existing backups and choose new empty destinations for future candidates. Clear test environment variables and generate a fresh isolated test folder per group. Git bundle verification wrote success to stderr and was repeated with normal error handling. Earlier failed test runs are recorded in MASTER-STABILITY.md.

```powershell
$i="$env:LOCALAPPDATA\Programs\WinXotic Genesis";$exe="$i\WinXoticGenesis.exe";$r="$env:LOCALAPPDATA\GenesisRollback-2cd80d1";$bk="$r\master-20261220-nav";$w="$env:LOCALAPPDATA\WinXotic";$g="$env:APPDATA\GHelper"
```

```powershell
git status -sb; git remote get-url genesis; git log -5 --oneline
```

```powershell
Get-WinEvent -FilterHashtable @{LogName='Application';Id=1000,1002,1026;StartTime=(Get-Date).AddDays(-3)} | Where-Object Message -match 'WinXoticGenesis.exe' | Group-Object Id
```

```powershell
$ErrorActionPreference='Stop'
New-Item -ItemType Directory "$bk\settings" | Out-Null
git commit -m "Checkpoint deployed Home navigation and real Library focus tests" -- app/UI/ConsoleHome.cs tests/ConsoleHome/Program.cs tests/IntelligenceSystem/GenesisWindowTests.cs
if($LASTEXITCODE){throw 'commit'}
git bundle create "$bk\source.bundle" --all
$ErrorActionPreference='Continue'
git bundle verify "$bk\source.bundle" *> "$bk\bundle-verify.txt"
if($LASTEXITCODE){throw 'bundle'}
git bundle list-heads "$bk\source.bundle" HEAD
Copy-Item $i "$bk\install" -Recurse
$files=@(Get-ChildItem $i -Recurse -File)
foreach($file in $files){$relative=$file.FullName.Substring($i.Length);if((Get-FileHash $file.FullName).Hash -ne (Get-FileHash "$bk\install$relative").Hash){throw $relative}}
"Verified $($files.Count) files"
foreach($f in "$g\config.json","$w\Intelligence\profiles.json","$w\Intelligence\history.dat","$w\Intelligence\memory.dat"){Copy-Item $f "$bk\settings";if((Get-FileHash $f).Hash -ne (Get-FileHash "$bk\settings\$(Split-Path $f -Leaf)").Hash){throw 'settings'}}
"Verified settings";git status -sb
```

```powershell
$p=Get-Process WinXoticGenesis;$start=Get-Date;$samples=foreach($n in 1..10){Start-Sleep 1;foreach($proc in $p){$proc.Refresh();[pscustomobject]@{id=$proc.Id;time=((Get-Date)-$start).TotalSeconds;cpu=$proc.CPU;mb=$proc.WorkingSet64/1MB;responding=$proc.Responding}}};$samples|Export-Csv "$bk\idle.csv" -NoTypeInformation;$samples|Group-Object id | ForEach-Object {$v=$_.Group; "$($_.Name) cores $(($v[-1].cpu-$v[0].cpu)/($v[-1].time-$v[0].time)) MB $(($v|Measure-Object mb -Average).Average) failed $(@($v|Where-Object {!$_.responding}).Count)"}; Get-CimInstance Win32_Battery | Format-List BatteryStatus,EstimatedChargeRemaining
```

```powershell
1..5 | ForEach-Object {$p=Start-Process -FilePath $exe -WorkingDirectory $i -ArgumentList '--genesis-adlx read' -WindowStyle Hidden -PassThru;if(!$p.WaitForExit(6500)){$p.Kill();throw 'timeout'}; '0x{0:X} {1:N0} ms' -f $p.ExitCode,($p.ExitTime-$p.StartTime).TotalMilliseconds}
```

```powershell
$env:RestoreSources="$HOME\.nuget\packages";$env:NuGetAudit='false';$env:Path="$w\MediaTools\FFmpeg;"+$env:Path;foreach($suite in 'GamepadIsolation','TrayInstance','ConsoleHome','Sidebar','OverlayIsolation'){dotnet run --project "tests/$suite" -c Release --no-restore *> "$bk\$suite-master.txt";"$suite $LASTEXITCODE";Get-Content "$bk\$suite-master.txt" -Tail 2};$env:RestoreSources="$HOME\.nuget\packages";$env:NuGetAudit='false';$env:Path="$w\MediaTools\FFmpeg;"+$env:Path; powershell -NoProfile -ExecutionPolicy Bypass -File scripts/Test-ManagedRegression.ps1 *> "$bk\managed-master.log";"exit $LASTEXITCODE";Get-Content "$bk\managed-master.log" -Tail 8
```

```powershell
dotnet build tests/IntelligenceSystem --no-restore -p:Platform=x64 -c Release *> "$bk\build.log";if($LASTEXITCODE){Get-Content "$bk\build.log" -Tail 9;exit 1};$test=(Resolve-Path tests/IntelligenceSystem/bin/x64/Release/net10.0-windows10.0.19041.0/IntelligenceSystem.exe).Path;$out=Join-Path $env:TEMP ('GenesisCheck-'+[guid]::NewGuid().ToString('N'));New-Item -ItemType Directory $out|Out-Null;Copy-Item "$(Split-Path $test)\*" $out -Recurse -Exclude *.gguf,*.bin; '{"genesis_fixture":1,"intelligence_microphone_enabled":0,"intelligence_background_host":0,"intelligence_voice_commands":0,"cosmic_trailer_enabled":0,"intelligence_download_model":0}'|Set-Content "$out\config.json" -Encoding ascii;$fixtures="$env:TEMP\Genesis-Synthetic-20261220";$env:WINXOTIC_AXIOM_TEST_WAV="$fixtures\neutral.wav";$test="$out\IntelligenceSystem.exe";$env:WINXOTIC_WHISPER_MODEL="$i\Intelligence\Assets\ggml-base.en.bin";$env:WINXOTIC_WHISPER_ACCURATE_MODEL="$i\Intelligence\Assets\ggml-small.en-q5_1.bin";
```

```powershell
foreach($mode in 'guard','segmenter','privacy','service','kws'){ $opts=@();if($mode -eq 'kws'){$opts=@(Get-ChildItem "$fixtures\*.wav" | Where-Object Name -match '^(hey_axiom|neutral|priority_)' | Select-Object -ExpandProperty FullName)};& $test $mode @opts *> "$bk\$mode.txt";"$mode exit $LASTEXITCODE";Get-Content "$bk\$mode.txt" -Tail 1;Select-String 'FAIL' "$bk\$mode.txt" | Select-Object -First 3 -ExpandProperty Line}
```

```powershell
$env:WINXOTIC_AXIOM_TEST_WAV="$fixtures\hey_axiom.wav";$env:WINXOTIC_AXIOM_TEST_LEAD_MS='500'; & $test wake-idle 2>&1 | Select-Object -Last 6; "exit $LASTEXITCODE"
```

```powershell
$model="$bk\Qwen3-1.7B-Q8_0.gguf";curl.exe -fLsS --retry 2 --max-time 300 -C - -o $model 'https://huggingface.co/Qwen/Qwen3-1.7B-GGUF/resolve/90862c4b9d2787eaed51d12237eafdfe7c5f6077/Qwen3-1.7B-Q8_0.gguf?download=true';if($LASTEXITCODE){exit 1};if((Get-FileHash $model).Hash -ne '061b54daade076b5d3362dac252678d17da8c68f07560be70818cace6590cb1a'){throw 'hash'};'verified'
```

```powershell
foreach($backend in 'vulkan','cpu','small'){ $opts=@($backend);if($backend -eq 'small'){$env:WINXOTIC_INTELLIGENCE_MODEL="$bk\Qwen3-1.7B-Q8_0.gguf";if((Get-Item $env:WINXOTIC_INTELLIGENCE_MODEL).Length -ne 1834426016){throw 'small absent'};$opts=@('vulkan','no-think')}; & $test companion-bench @opts *> "$bk\bench-$backend.txt";"$backend $LASTEXITCODE"; Select-String '^BENCH|^TURN|offloaded' "$bk\bench-$backend.txt" | ForEach-Object Line}
```

```powershell
& $test climate *> "$bk\climate.txt";"exit $LASTEXITCODE";Get-Content "$bk\climate.txt" -First 15; & $test router *> "$bk\router.txt"; Select-String 'FAIL|TOTAL' "$bk\router.txt" | Select-Object -First 5 -ExpandProperty Line
```

```powershell
& $test service *> "$bk\service-new.txt"; "exit $LASTEXITCODE";Select-String 'FAIL|TOTAL|Exception|portable' "$bk\service-new.txt" | ForEach-Object Line
```

```powershell
$env:GENESIS_CLIMATE_SHOTS=$bk; & $test genesis-playback "$env:TEMP/Genesis-RealShelf-5fd461d" "$env:TEMP/Genesis-youtube-2cd80d1/Trailers" *> "$bk\climate-playback.txt";"exit $LASTEXITCODE";Get-Content "$bk\climate-playback.txt" -Tail 14
```

```powershell
$sdk="$HOME\Documents\Codex\2026-12-06\begin-phase-1-of-winxotic-development\WinXotic\third_party\ADLX";$env:RestoreSources="$HOME\.nuget\packages";$env:NuGetAudit='false';$env:IncludeAxiomModel='false';$payload="$bk\candidate";powershell -NoProfile -ExecutionPolicy Bypass -File Build-Exotic.ps1 -AdlxSdkRoot $sdk -NativeGenerator "Visual Studio 18 2026" -PublishOutput $payload *> "$bk\native.log";"exit $LASTEXITCODE";Get-Content "$bk\native.log" -Tail 9
```

```powershell
Copy-Item "$w\Intelligence\Voices\kokoro-fp16.onnx" "$bk\candidate\Intelligence\Assets"
```

```powershell
$payload="$bk\candidate";$dest="$bk\packages";$compiler="$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe";powershell -NoProfile -ExecutionPolicy Bypass -File scripts/Package-WinXotic.ps1 -Payload $payload -Output $dest -InnoCompiler $compiler *> "$bk\pack.log";"exit $LASTEXITCODE";Get-Content "$bk\pack.log" -Tail 8;Get-ChildItem $dest | Select-Object Name,Length
```

```powershell
$model='Qwen3-4B-Instruct-2507-Q4_K_M.gguf';$file="$w\Intelligence\Models\$model";$off="$bk\offline-extra\Intelligence\Assets"; New-Item -ItemType Directory $off -Force | Out-Null; Copy-Item $file "$off\$model";if((Get-FileHash "$off\$model").Hash -ne '3605803b982cb64aead44f6c1b2ae36e3acdb41d8e46c8a94c6533bc4c67e597'){throw 'model hash'};$archive="$bk\packages\WinXotic-Genesis-Offline-v2.1.0-alpha.1.zip";tar.exe -a -cf $archive --options zip:compression=store -C "$bk\candidate" . -C "$bk\offline-extra" "Intelligence/Assets/$model"; "zip $LASTEXITCODE"; Get-Item $archive | Select-Object Name,Length
```

```powershell
$ErrorActionPreference='Stop';$payload="$bk\candidate"; $dest="$bk\packages";$sums=foreach($pkg in Get-ChildItem $dest -File | Where-Object Extension -in '.zip','.exe'){if($pkg.Extension -eq '.zip'){$expanded="$bk\verify-"+$pkg.BaseName;New-Item -ItemType Directory $expanded | Out-Null; tar.exe -xf $pkg.FullName -C $expanded;if($LASTEXITCODE){throw 'extract failed'};$found=@(Get-ChildItem $expanded -Recurse -File);$count=0;foreach($f in $found){$relative=$f.FullName.Substring($expanded.Length+1);$src=Join-Path $payload $relative;if($relative -eq 'Intelligence\Assets\Qwen3-4B-Instruct-2507-Q4_K_M.gguf'){$expected='3605803b982cb64aead44f6c1b2ae36e3acdb41d8e46c8a94c6533bc4c67e597'}else{$expected=(Get-FileHash $src).Hash};if((Get-FileHash $f.FullName).Hash -ne $expected){throw $relative};$count++};$required=@(Get-ChildItem $payload -File -Recurse).Count+[int]($pkg.Name -like '*Offline*');if($count -ne $required){throw 'count'};Write-Host "$count assets verified";$p=Start-Process -FilePath "$expanded\WinXoticGenesis.exe" -ArgumentList '--genesis-adlx read' -WindowStyle Hidden -WorkingDirectory $expanded -PassThru;if(!$p.WaitForExit(10000)){$p.Kill();throw 'ADLX timeout'}; Write-Host ('ADLX 0x{0:X}' -f $p.ExitCode)}; "$((Get-FileHash $pkg.FullName).Hash.ToLowerInvariant())  $($pkg.Name)"};$sums | Set-Content "$dest\SHA256SUMS.txt" -Encoding ascii;$sums
```

```powershell
dotnet build tests/IntelligenceSystem --no-restore -p:Platform=x64 -c Release *> "$bk\build.log";if($LASTEXITCODE){Get-Content "$bk\build.log" -Tail 9;exit 1};$test=(Resolve-Path tests/IntelligenceSystem/bin/x64/Release/net10.0-windows10.0.19041.0/IntelligenceSystem.exe).Path;$out=Join-Path $env:TEMP ('GenesisCheck-'+[guid]::NewGuid().ToString('N'));New-Item -ItemType Directory $out|Out-Null;Copy-Item "$(Split-Path $test)\*" $out -Recurse -Exclude *.gguf,*.bin; '{"genesis_fixture":1,"intelligence_microphone_enabled":0,"intelligence_background_host":0,"intelligence_voice_commands":0,"cosmic_trailer_enabled":0,"intelligence_download_model":0}'|Set-Content "$out\config.json" -Encoding ascii;$fixtures="$env:TEMP\Genesis-Synthetic-20261220";$env:WINXOTIC_AXIOM_TEST_WAV="$fixtures\neutral.wav";$test="$out\IntelligenceSystem.exe";$env:WINXOTIC_WHISPER_MODEL="$i\Intelligence\Assets\ggml-base.en.bin";$env:WINXOTIC_WHISPER_ACCURATE_MODEL="$i\Intelligence\Assets\ggml-small.en-q5_1.bin";$env:GENESIS_FRAME_PROBE='1';$frames="$bk\frames.txt";$proc=Start-Process -FilePath $test -ArgumentList @('genesis-playback',"$env:TEMP/Genesis-RealShelf-5fd461d","$env:TEMP/Genesis-youtube-2cd80d1/Trailers") -WindowStyle Hidden -WorkingDirectory $out -RedirectStandardOutput $frames -RedirectStandardError "$bk\frame-errors.txt" -PassThru
$rows=while(!$proc.HasExited){
 $at=Get-Date -Format 'HH:mm:ss.fff';$match="pid_$($proc.Id)_*"
 $group=(Get-Content $frames -ErrorAction SilentlyContinue | Select-String '^BEGIN'|Select-Object -Last 1).Line
 $data=Get-Counter -Counter '\GPU Engine(*)\Utilization Percentage','\GPU Process Memory(*)\Dedicated Usage','\GPU Process Memory(*)\Shared Usage' -ErrorAction SilentlyContinue
 $samples=@($data.CounterSamples|Where-Object InstanceName -like $match)
 if($samples.Count){[pscustomobject]@{at=$at;scene=$group;maxEngine=($samples|Where-Object Path -match 'utilization'|Measure-Object CookedValue -Maximum).Maximum;dedicatedMiB=($samples|Where-Object Path -match 'dedicated'|Measure-Object CookedValue -Sum).Sum/1MB;sharedMiB=($samples|Where-Object Path -match 'shared'|Measure-Object CookedValue -Sum).Sum/1MB}}
 Start-Sleep -Milliseconds 450
}
$rows|Export-Csv "$bk\gpu.csv" -NoTypeInformation
"exit $($proc.ExitCode) samples $($rows.Count)";Get-Content $frames | Select-String 'FRAME|PASS|Exception'; Get-Content "$bk\frame-errors.txt" -Tail 3
```

## Alpha 2 follow-up

Start with the paths above. Each line below assumes the original backup root in $bk at the start of a new session.

```powershell
$bk="$bk\alpha2";New-Item -ItemType Directory -Force $bk|Out-Null;$sdk="$HOME\Documents\Codex\2026-12-06\begin-phase-1-of-winxotic-development\WinXotic\third_party\ADLX";$env:RestoreSources="$HOME\.nuget\packages";$env:NuGetAudit='false';$env:IncludeAxiomModel='false';$payload="$bk\candidate";powershell -NoProfile -ExecutionPolicy Bypass -File Build-Exotic.ps1 -AdlxSdkRoot $sdk -NativeGenerator "Visual Studio 18 2026" -PublishOutput $payload *> "$bk\native.log";"exit $LASTEXITCODE";Get-Content "$bk\native.log" -Tail 9

$bk="$bk\alpha2";New-Item -ItemType Directory -Force $bk|Out-Null;$ErrorActionPreference='Stop';Copy-Item "$w\Intelligence\Voices\kokoro-fp16.onnx" "$bk\candidate\Intelligence\Assets";$payload="$bk\candidate";$dest="$bk\packages";$compiler="$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe";powershell -NoProfile -ExecutionPolicy Bypass -File scripts/Package-WinXotic.ps1 -Payload $payload -Output $dest -InnoCompiler $compiler *> "$bk\pack.log";"exit $LASTEXITCODE";Get-Content "$bk\pack.log" -Tail 8;Get-ChildItem $dest | Select-Object Name,Length;if($LASTEXITCODE){throw 'pack'};$model='Qwen3-4B-Instruct-2507-Q4_K_M.gguf';$file="$w\Intelligence\Models\$model";$off="$bk\offline-extra\Intelligence\Assets"; New-Item -ItemType Directory $off -Force | Out-Null; Copy-Item $file "$off\$model";if((Get-FileHash "$off\$model").Hash -ne '3605803b982cb64aead44f6c1b2ae36e3acdb41d8e46c8a94c6533bc4c67e597'){throw 'model hash'};$archive="$bk\packages\WinXotic-Genesis-Offline-v2.1.0-alpha.2.zip";tar.exe -a -cf $archive --options zip:compression=store -C "$bk\candidate" . -C "$bk\offline-extra" "Intelligence/Assets/$model"; "zip $LASTEXITCODE"; Get-Item $archive | Select-Object Name,Length;$ErrorActionPreference='Stop';$payload="$bk\candidate"; $dest="$bk\packages";$sums=foreach($pkg in Get-ChildItem $dest -File | Where-Object Extension -in '.zip','.exe'){if($pkg.Extension -eq '.zip'){$expanded="$bk\verify-"+$pkg.BaseName;New-Item -ItemType Directory $expanded | Out-Null; tar.exe -xf $pkg.FullName -C $expanded;if($LASTEXITCODE){throw 'extract failed'};$found=@(Get-ChildItem $expanded -Recurse -File);$count=0;foreach($f in $found){$relative=$f.FullName.Substring($expanded.Length+1);$src=Join-Path $payload $relative;if($relative -eq 'Intelligence\Assets\Qwen3-4B-Instruct-2507-Q4_K_M.gguf'){$expected='3605803b982cb64aead44f6c1b2ae36e3acdb41d8e46c8a94c6533bc4c67e597'}else{$expected=(Get-FileHash $src).Hash};if((Get-FileHash $f.FullName).Hash -ne $expected){throw $relative};$count++};$required=@(Get-ChildItem $payload -File -Recurse).Count+[int]($pkg.Name -like '*Offline*');if($count -ne $required){throw 'count'};Write-Host "$count assets verified";$p=Start-Process -FilePath "$expanded\WinXoticGenesis.exe" -ArgumentList '--genesis-adlx read' -WindowStyle Hidden -WorkingDirectory $expanded -PassThru;if(!$p.WaitForExit(10000)){$p.Kill();throw 'ADLX timeout'}; Write-Host ('ADLX 0x{0:X}' -f $p.ExitCode)}; "$((Get-FileHash $pkg.FullName).Hash.ToLowerInvariant())  $($pkg.Name)"};$sums | Set-Content "$dest\SHA256SUMS.txt" -Encoding ascii;$sums

$bk="$bk\alpha2";New-Item -ItemType Directory -Force $bk|Out-Null;dotnet build tests/IntelligenceSystem --no-restore -p:Platform=x64 -c Release *> "$bk\build.log";if($LASTEXITCODE){Get-Content "$bk\build.log" -Tail 9;exit 1};$test=(Resolve-Path tests/IntelligenceSystem/bin/x64/Release/net10.0-windows10.0.19041.0/IntelligenceSystem.exe).Path;$out=Join-Path $env:TEMP ('GenesisCheck-'+[guid]::NewGuid().ToString('N'));New-Item -ItemType Directory $out|Out-Null;Copy-Item "$(Split-Path $test)\*" $out -Recurse -Exclude *.gguf,*.bin; '{"genesis_fixture":1,"intelligence_microphone_enabled":0,"intelligence_background_host":0,"intelligence_voice_commands":0,"cosmic_trailer_enabled":0,"intelligence_download_model":0}'|Set-Content "$out\config.json" -Encoding ascii;$fixtures="$env:TEMP\Genesis-Synthetic-20261220";$env:WINXOTIC_AXIOM_TEST_WAV="$fixtures\neutral.wav";$test="$out\IntelligenceSystem.exe";$env:WINXOTIC_WHISPER_MODEL="$i\Intelligence\Assets\ggml-base.en.bin";$env:WINXOTIC_WHISPER_ACCURATE_MODEL="$i\Intelligence\Assets\ggml-small.en-q5_1.bin";& $test service *> "$bk\service-new.txt"; "exit $LASTEXITCODE";Select-String 'FAIL|TOTAL|Exception|portable' "$bk\service-new.txt" | ForEach-Object Line;& $test climate *> "$bk\climate.txt";"exit $LASTEXITCODE";Get-Content "$bk\climate.txt" -First 15; & $test router *> "$bk\router.txt"; Select-String 'FAIL|TOTAL' "$bk\router.txt" | Select-Object -First 5 -ExpandProperty Line;$env:GENESIS_CLIMATE_SHOTS=$bk; & $test genesis-playback "$env:TEMP/Genesis-RealShelf-5fd461d" "$env:TEMP/Genesis-youtube-2cd80d1/Trailers" *> "$bk\climate-playback.txt";"exit $LASTEXITCODE";Get-Content "$bk\climate-playback.txt" -Tail 14; & $test companion-bench vulkan *> "$bk\ten.txt";"bench $LASTEXITCODE";Get-Content "$bk\ten.txt" -Tail 4

$bk="$bk\alpha2";New-Item -ItemType Directory -Force $bk|Out-Null;dotnet build tests/IntelligenceSystem --no-restore -p:Platform=x64 -c Release *> "$bk\build.log";if($LASTEXITCODE){Get-Content "$bk\build.log" -Tail 9;exit 1};$test=(Resolve-Path tests/IntelligenceSystem/bin/x64/Release/net10.0-windows10.0.19041.0/IntelligenceSystem.exe).Path;$out=Join-Path $env:TEMP ('GenesisCheck-'+[guid]::NewGuid().ToString('N'));New-Item -ItemType Directory $out|Out-Null;Copy-Item "$(Split-Path $test)\*" $out -Recurse -Exclude *.gguf,*.bin; '{"genesis_fixture":1,"intelligence_microphone_enabled":0,"intelligence_background_host":0,"intelligence_voice_commands":0,"cosmic_trailer_enabled":0,"intelligence_download_model":0}'|Set-Content "$out\config.json" -Encoding ascii;$fixtures="$env:TEMP\Genesis-Synthetic-20261220";$env:WINXOTIC_AXIOM_TEST_WAV="$fixtures\neutral.wav";$test="$out\IntelligenceSystem.exe";$env:WINXOTIC_WHISPER_MODEL="$i\Intelligence\Assets\ggml-base.en.bin";$env:WINXOTIC_WHISPER_ACCURATE_MODEL="$i\Intelligence\Assets\ggml-small.en-q5_1.bin";& $test climate *> "$bk\climate.txt";"exit $LASTEXITCODE";Get-Content "$bk\climate.txt" -First 15; & $test router *> "$bk\router.txt"; Select-String 'FAIL|TOTAL' "$bk\router.txt" | Select-Object -First 5 -ExpandProperty Line;$env:GENESIS_CLIMATE_SHOTS=$bk; & $test genesis-playback "$env:TEMP/Genesis-RealShelf-5fd461d" "$env:TEMP/Genesis-youtube-2cd80d1/Trailers" *> "$bk\climate-playback.txt";"exit $LASTEXITCODE";Get-Content "$bk\climate-playback.txt" -Tail 14
```

## Focus regression and alpha 3

Independent sessions after setting paths above. Long commands below mirror the local session. Check individual test exit codes and logs.

```powershell
$bk="$bk\focus";New-Item -ItemType Directory -Force $bk|Out-Null;dotnet build tests/IntelligenceSystem --no-restore -p:Platform=x64 -c Release *> "$bk\build.log";if($LASTEXITCODE){Get-Content "$bk\build.log" -Tail 9;exit 1};$test=(Resolve-Path tests/IntelligenceSystem/bin/x64/Release/net10.0-windows10.0.19041.0/IntelligenceSystem.exe).Path;$out=Join-Path $env:TEMP ('GenesisCheck-'+[guid]::NewGuid().ToString('N'));New-Item -ItemType Directory $out|Out-Null;Copy-Item "$(Split-Path $test)\*" $out -Recurse -Exclude *.gguf,*.bin; '{"genesis_fixture":1,"intelligence_microphone_enabled":0,"intelligence_background_host":0,"intelligence_voice_commands":0,"cosmic_trailer_enabled":0,"intelligence_download_model":0}'|Set-Content "$out\config.json" -Encoding ascii;$fixtures="$env:TEMP\Genesis-Synthetic-20261220";$env:WINXOTIC_AXIOM_TEST_WAV="$fixtures\neutral.wav";$test="$out\IntelligenceSystem.exe";$env:WINXOTIC_WHISPER_MODEL="$i\Intelligence\Assets\ggml-base.en.bin";$env:WINXOTIC_WHISPER_ACCURATE_MODEL="$i\Intelligence\Assets\ggml-small.en-q5_1.bin";$env:GENESIS_CLIMATE_SHOTS=$bk; & $test genesis-playback "$env:TEMP/Genesis-RealShelf-5fd461d" "$env:TEMP/Genesis-youtube-2cd80d1/Trailers" *> "$bk\climate-playback.txt";"exit $LASTEXITCODE";Get-Content "$bk\climate-playback.txt" -Tail 14

$bk="$bk\alpha3";New-Item -ItemType Directory -Force $bk|Out-Null;$sdk="$HOME\Documents\Codex\2026-12-06\begin-phase-1-of-winxotic-development\WinXotic\third_party\ADLX";$env:RestoreSources="$HOME\.nuget\packages";$env:NuGetAudit='false';$env:IncludeAxiomModel='false';$payload="$bk\candidate";powershell -NoProfile -ExecutionPolicy Bypass -File Build-Exotic.ps1 -AdlxSdkRoot $sdk -NativeGenerator "Visual Studio 18 2026" -PublishOutput $payload *> "$bk\native.log";"exit $LASTEXITCODE";Get-Content "$bk\native.log" -Tail 9;if($LASTEXITCODE){throw 'build'};$ErrorActionPreference='Stop';Copy-Item "$w\Intelligence\Voices\kokoro-fp16.onnx" "$bk\candidate\Intelligence\Assets";$payload="$bk\candidate";$dest="$bk\packages";$compiler="$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe";powershell -NoProfile -ExecutionPolicy Bypass -File scripts/Package-WinXotic.ps1 -Payload $payload -Output $dest -InnoCompiler $compiler *> "$bk\pack.log";"exit $LASTEXITCODE";Get-Content "$bk\pack.log" -Tail 8;Get-ChildItem $dest | Select-Object Name,Length;if($LASTEXITCODE){throw 'pack'};$model='Qwen3-4B-Instruct-2507-Q4_K_M.gguf';$file="$w\Intelligence\Models\$model";$off="$bk\offline-extra\Intelligence\Assets"; New-Item -ItemType Directory $off -Force | Out-Null; Copy-Item $file "$off\$model";if((Get-FileHash "$off\$model").Hash -ne '3605803b982cb64aead44f6c1b2ae36e3acdb41d8e46c8a94c6533bc4c67e597'){throw 'model hash'};$archive="$bk\packages\WinXotic-Genesis-Offline-v2.1.0-alpha.3.zip";tar.exe -a -cf $archive --options zip:compression=store -C "$bk\candidate" . -C "$bk\offline-extra" "Intelligence/Assets/$model"; "zip $LASTEXITCODE"; Get-Item $archive | Select-Object Name,Length;$ErrorActionPreference='Stop';$payload="$bk\candidate"; $dest="$bk\packages";$sums=foreach($pkg in Get-ChildItem $dest -File | Where-Object Extension -in '.zip','.exe'){if($pkg.Extension -eq '.zip'){$expanded="$bk\verify-"+$pkg.BaseName;New-Item -ItemType Directory $expanded | Out-Null; tar.exe -xf $pkg.FullName -C $expanded;if($LASTEXITCODE){throw 'extract failed'};$found=@(Get-ChildItem $expanded -Recurse -File);$count=0;foreach($f in $found){$relative=$f.FullName.Substring($expanded.Length+1);$src=Join-Path $payload $relative;if($relative -eq 'Intelligence\Assets\Qwen3-4B-Instruct-2507-Q4_K_M.gguf'){$expected='3605803b982cb64aead44f6c1b2ae36e3acdb41d8e46c8a94c6533bc4c67e597'}else{$expected=(Get-FileHash $src).Hash};if((Get-FileHash $f.FullName).Hash -ne $expected){throw $relative};$count++};$required=@(Get-ChildItem $payload -File -Recurse).Count+[int]($pkg.Name -like '*Offline*');if($count -ne $required){throw 'count'};Write-Host "$count assets verified";$p=Start-Process -FilePath "$expanded\WinXoticGenesis.exe" -ArgumentList '--genesis-adlx read' -WindowStyle Hidden -WorkingDirectory $expanded -PassThru;if(!$p.WaitForExit(10000)){$p.Kill();throw 'ADLX timeout'}; Write-Host ('ADLX 0x{0:X}' -f $p.ExitCode)}; "$((Get-FileHash $pkg.FullName).Hash.ToLowerInvariant())  $($pkg.Name)"};$sums | Set-Content "$dest\SHA256SUMS.txt" -Encoding ascii;$sums

$bk="$bk\alpha3";New-Item -ItemType Directory -Force $bk|Out-Null;dotnet build tests/IntelligenceSystem --no-restore -p:Platform=x64 -c Release *> "$bk\build.log";if($LASTEXITCODE){Get-Content "$bk\build.log" -Tail 9;exit 1};$test=(Resolve-Path tests/IntelligenceSystem/bin/x64/Release/net10.0-windows10.0.19041.0/IntelligenceSystem.exe).Path;$out=Join-Path $env:TEMP ('GenesisCheck-'+[guid]::NewGuid().ToString('N'));New-Item -ItemType Directory $out|Out-Null;Copy-Item "$(Split-Path $test)\*" $out -Recurse -Exclude *.gguf,*.bin; '{"genesis_fixture":1,"intelligence_microphone_enabled":0,"intelligence_background_host":0,"intelligence_voice_commands":0,"cosmic_trailer_enabled":0,"intelligence_download_model":0}'|Set-Content "$out\config.json" -Encoding ascii;$fixtures="$env:TEMP\Genesis-Synthetic-20261220";$env:WINXOTIC_AXIOM_TEST_WAV="$fixtures\neutral.wav";$test="$out\IntelligenceSystem.exe";$env:WINXOTIC_WHISPER_MODEL="$i\Intelligence\Assets\ggml-base.en.bin";$env:WINXOTIC_WHISPER_ACCURATE_MODEL="$i\Intelligence\Assets\ggml-small.en-q5_1.bin";foreach($mode in 'guard','segmenter','privacy','service','kws'){ $opts=@();if($mode -eq 'kws'){$opts=@(Get-ChildItem "$fixtures\*.wav" | Where-Object Name -match '^(hey_axiom|neutral|priority_)' | Select-Object -ExpandProperty FullName)};& $test $mode @opts *> "$bk\$mode.txt";"$mode exit $LASTEXITCODE";Get-Content "$bk\$mode.txt" -Tail 1;Select-String 'FAIL' "$bk\$mode.txt" | Select-Object -First 3 -ExpandProperty Line};foreach($gap in 0,1800,6300){& $test wake-turn "$fixtures\hey_axiom.wav" $gap *> "$bk\turn-$gap.txt";"gap=$gap exit=$LASTEXITCODE";Get-Content "$bk\turn-$gap.txt" -Tail 3};& $test climate *> "$bk\climate.txt";"exit $LASTEXITCODE";Get-Content "$bk\climate.txt" -First 15; & $test router *> "$bk\router.txt"; Select-String 'FAIL|TOTAL' "$bk\router.txt" | Select-Object -First 5 -ExpandProperty Line;$env:GENESIS_CLIMATE_SHOTS=$bk; & $test genesis-playback "$env:TEMP/Genesis-RealShelf-5fd461d" "$env:TEMP/Genesis-youtube-2cd80d1/Trailers" *> "$bk\climate-playback.txt";"exit $LASTEXITCODE";Get-Content "$bk\climate-playback.txt" -Tail 14;$env:RestoreSources="$HOME\.nuget\packages";$env:NuGetAudit='false';$env:Path="$w\MediaTools\FFmpeg;"+$env:Path; powershell -NoProfile -ExecutionPolicy Bypass -File scripts/Test-ManagedRegression.ps1 *> "$bk\managed.log";"exit $LASTEXITCODE";Get-Content "$bk\managed.log" -Tail 8
```

The combined run above triggered the playback fixture guard because the virtual voice suite enables its microphone flag. For a successful UI run start a separate session with the original backup root and a fresh fixture.

```powershell
$bk="$bk\alpha3";New-Item -ItemType Directory -Force $bk|Out-Null;Copy-Item "$bk\climate-playback.txt" "$bk\fixture-guard.txt";dotnet build tests/IntelligenceSystem --no-restore -p:Platform=x64 -c Release *> "$bk\build.log";if($LASTEXITCODE){Get-Content "$bk\build.log" -Tail 9;exit 1};$test=(Resolve-Path tests/IntelligenceSystem/bin/x64/Release/net10.0-windows10.0.19041.0/IntelligenceSystem.exe).Path;$out=Join-Path $env:TEMP ('GenesisCheck-'+[guid]::NewGuid().ToString('N'));New-Item -ItemType Directory $out|Out-Null;Copy-Item "$(Split-Path $test)\*" $out -Recurse -Exclude *.gguf,*.bin; '{"genesis_fixture":1,"intelligence_microphone_enabled":0,"intelligence_background_host":0,"intelligence_voice_commands":0,"cosmic_trailer_enabled":0,"intelligence_download_model":0}'|Set-Content "$out\config.json" -Encoding ascii;$fixtures="$env:TEMP\Genesis-Synthetic-20261220";$env:WINXOTIC_AXIOM_TEST_WAV="$fixtures\neutral.wav";$test="$out\IntelligenceSystem.exe";$env:WINXOTIC_WHISPER_MODEL="$i\Intelligence\Assets\ggml-base.en.bin";$env:WINXOTIC_WHISPER_ACCURATE_MODEL="$i\Intelligence\Assets\ggml-small.en-q5_1.bin";& $test climate *> "$bk\climate.txt";"exit $LASTEXITCODE";Get-Content "$bk\climate.txt" -First 15; & $test router *> "$bk\router.txt"; Select-String 'FAIL|TOTAL' "$bk\router.txt" | Select-Object -First 5 -ExpandProperty Line;$env:GENESIS_CLIMATE_SHOTS=$bk; & $test genesis-playback "$env:TEMP/Genesis-RealShelf-5fd461d" "$env:TEMP/Genesis-youtube-2cd80d1/Trailers" *> "$bk\climate-playback.txt";"exit $LASTEXITCODE";Get-Content "$bk\climate-playback.txt" -Tail 14
```

```powershell
$bk="$bk\alpha3";New-Item -ItemType Directory -Force $bk|Out-Null;git add README.md TRACKER.md HANDOFF.md CHANGELOG.md docs/MASTER-STABILITY.md docs/MASTER-COMMANDS.md tests/IntelligenceSystem/Program.cs 2>$null;git diff --cached --check;if($LASTEXITCODE){throw 'diff'};git commit -m "Test ambient synthesis and record Ally X evidence and open release gates";if($LASTEXITCODE){throw 'commit'};git bundle create "$bk\source-alpha3.bundle" HEAD;if($LASTEXITCODE){throw 'bundle'};git bundle verify "$bk\source-alpha3.bundle";if($LASTEXITCODE){throw 'verification'};git status -sb;(Get-FileHash "$i\WinXoticGenesis.dll").Hash
```
