# Reproduction commands

PowerShell, from the repository root. Commands grouped by purpose. These reproduce the material checks and builds, not every exploratory search. The disposable build worktree must have a fresh path if repeated. Don't run the IntelligenceSystem default suite against a live profile.

~~~powershell
git status -sb
git rev-parse HEAD
git log -10 --oneline
git diff --stat f2a466b c321463
git branch safety/genesis-20261220 HEAD
git switch -c repair/genesis-20261220
dotnet --list-sdks
Get-Process WinXoticGenesis
Get-CimInstance Win32_Process -Filter "Name='WinXoticGenesis.exe'"
Get-ScheduledTask GHelper* | ForEach-Object { $_.Actions | Format-List Execute,Arguments }
Get-CimInstance -Namespace root/wmi BatteryStatus
Get-WinEvent -FilterHashtable @{LogName='Application';Id=1026} -MaxEvents 150 | Where-Object Message -match 'WinXoticGenesis'
Get-WinEvent -FilterHashtable @{LogName='Application';Id=1000,1026,1001} -MaxEvents 500 | Where-Object Message -match 'WinXotic'
$w="$env:LOCALAPPDATA\WinXotic"
$i="$env:LOCALAPPDATA\Programs\WinXotic Genesis"
Get-FileHash "$i\WinXoticGenesis.dll"
powershell -NoProfile -ExecutionPolicy Bypass -File Build-Exotic.ps1 -ManagedValidationOnly
powershell -NoProfile -ExecutionPolicy Bypass -File scripts/Test-ManagedRegression.ps1
powershell -NoProfile -ExecutionPolicy Bypass -File tests/AdlxConcurrency/Run.ps1
dotnet run -c Release --no-build --project tests/AdlxConcurrency -- --read-installed
dotnet restore tests/TrayInstance --source tests/TrayInstance -p:NuGetAudit=false
dotnet run --project tests/TrayInstance -c Release --no-restore
$env:Path="$w\MediaTools\FFmpeg;"+$env:Path;
foreach($mode in '--bulk','--interruption','--player','--migration','--reassign','--same-asset'){
    dotnet run --project tests/OfflineTrailers --no-restore -c Release -- $mode
}
$fixtures=Join-Path $env:TEMP 'Genesis-Synthetic-20261220';$env:WINXOTIC_WHISPER_MODEL="$i\Intelligence\Assets\ggml-base.en.bin";$env:WINXOTIC_WHISPER_ACCURATE_MODEL="$i\Intelligence\Assets\ggml-small.en-q5_1.bin";$test="tests\IntelligenceSystem\bin\x64\Release\net10.0-windows10.0.19041.0\IntelligenceSystem.exe";
New-Item -ItemType Directory -Force $fixtures | Out-Null
Add-Type -AssemblyName System.Speech
$voice=New-Object System.Speech.Synthesis.SpeechSynthesizer
foreach($item in @{'hey_axiom'='Hey Axiom';'priority_stop'='Axiom stop';'neutral'='What time is it?'}.GetEnumerator()){
    $voice.SetOutputToWaveFile("$fixtures\$($item.Key).wav")
    $voice.Speak($item.Value)
    $voice.SetOutputToNull()
}
$voice.Dispose()
dotnet build tests/IntelligenceSystem --no-restore -p:Platform=x64 -c Release
& $test endpoints
& $test samples "$fixtures\neutral.wav"
$list= @("$fixtures\hey_axiom.wav","$fixtures\priority_stop.wav","$fixtures\neutral.wav")*30
& $test kws @list
$fixtures=Join-Path $env:TEMP 'Genesis-Synthetic-20261220';$env:WINXOTIC_WHISPER_MODEL="$i\Intelligence\Assets\ggml-base.en.bin";$env:WINXOTIC_WHISPER_ACCURATE_MODEL="$i\Intelligence\Assets\ggml-small.en-q5_1.bin";$test="tests\IntelligenceSystem\bin\x64\Release\net10.0-windows10.0.19041.0\IntelligenceSystem.exe";$out=Join-Path $env:TEMP ('GenesisWindow-'+[guid]::NewGuid().ToString('N'));New-Item -ItemType Directory $out|Out-Null;Copy-Item "$(Split-Path $test)\*" $out -Recurse -Exclude *.gguf,*.bin; '{"genesis_fixture":1,"intelligence_microphone_enabled":0,"intelligence_background_host":0,"intelligence_voice_commands":0,"cosmic_trailer_enabled":0}'|Set-Content "$out\config.json" -Encoding ascii;Write-Output $out;& "$out\IntelligenceSystem.exe" genesis-windows;"exit $LASTEXITCODE"
dotnet build tests/IntelligenceSystem --no-restore -p:Platform=x64 -c Release |Select-Object -Last 4;if($LASTEXITCODE){exit 1};$fixtures=Join-Path $env:TEMP 'Genesis-Synthetic-20261220';$env:WINXOTIC_WHISPER_MODEL="$i\Intelligence\Assets\ggml-base.en.bin";$env:WINXOTIC_WHISPER_ACCURATE_MODEL="$i\Intelligence\Assets\ggml-small.en-q5_1.bin";$test="tests\IntelligenceSystem\bin\x64\Release\net10.0-windows10.0.19041.0\IntelligenceSystem.exe";$out=Join-Path $env:TEMP ('GenesisWindow-'+[guid]::NewGuid().ToString('N'));New-Item -ItemType Directory $out|Out-Null;Copy-Item "$(Split-Path $test)\*" $out -Recurse -Exclude *.gguf,*.bin; '{"genesis_fixture":1,"intelligence_microphone_enabled":0,"intelligence_background_host":0,"intelligence_voice_commands":0,"cosmic_trailer_enabled":0}'|Set-Content "$out\config.json" -Encoding ascii;Write-Output $out; $env:WINXOTIC_AXIOM_TEST_WAV="$fixtures\neutral.wav";& "$out\IntelligenceSystem.exe" privacy;"exit $LASTEXITCODE"
$b="$env:TEMP\GenesisValidation-21d29b9";$sdk="$HOME\Documents\Codex\2026-12-06\begin-phase-1-of-winxotic-development\WinXotic\third_party\ADLX";$env:RestoreSources="$HOME\.nuget\packages";$env:NuGetAudit="false";$env:DOTNET_CLI_WORKLOAD_UPDATE_NOTIFY_DISABLE="true";$env:DOTNET_CLI_TELEMETRY_OPTOUT="1";$env:Path="$w\MediaTools\FFmpeg;"+$env:Path;$fixtures=Join-Path $env:TEMP 'Genesis-Synthetic-20261220';$env:WINXOTIC_WHISPER_MODEL="$i\Intelligence\Assets\ggml-base.en.bin";$env:WINXOTIC_WHISPER_ACCURATE_MODEL="$i\Intelligence\Assets\ggml-small.en-q5_1.bin";$test="tests\IntelligenceSystem\bin\x64\Release\net10.0-windows10.0.19041.0\IntelligenceSystem.exe";powershell -NoProfile -ExecutionPolicy Bypass -File scripts/Test-ManagedRegression.ps1;"managed exit $LASTEXITCODE";foreach($mode in 'diagnostics','guard','router','matcher','segmenter','analyzer'){ $res=& $test $mode; "$mode exit $LASTEXITCODE";$res|Select-Object -Last 1};foreach($suite in 'TrailerRoute','OfflineTrailers'){ $arg=if($suite -eq 'TrailerRoute'){'--activation'}else{'--migration'}; $res=dotnet run --project tests/$suite -c Release --no-restore -- $arg 2>&1; "$suite $LASTEXITCODE";$res|ForEach-Object {"$_"}|Where-Object {$_ -match 'error CS|Exception|FAIL|PASS'}|Select-Object -Last 2}
~~~

## Clean source build

The local SDK directory supplies headers and helper sources only. Earlier builds used the same steps at 21d29b9 and 8788ffc. No download, publishing or package flags.

~~~powershell
$b="$env:TEMP\GenesisValidation-b0ac6b0";$sdk="$HOME\Documents\Codex\2026-12-06\begin-phase-1-of-winxotic-development\WinXotic\third_party\ADLX";$env:RestoreSources="$HOME\.nuget\packages";$env:NuGetAudit="false";$env:DOTNET_CLI_WORKLOAD_UPDATE_NOTIFY_DISABLE="true";$env:DOTNET_CLI_TELEMETRY_OPTOUT="1";git worktree add --detach $b b0ac6b0;if($LASTEXITCODE){exit 1};Copy-Item app/Intelligence/Assets/*.bin,app/Intelligence/Assets/*.gguf "$b\app\Intelligence\Assets";Set-Location $b;powershell -NoProfile -ExecutionPolicy Bypass -File Build-Exotic.ps1 -AdlxSdkRoot $sdk -NativeGenerator "Visual Studio 18 2026" *> "$env:TEMP\GenesisBuildb0ac6b0.log";"build exit $LASTEXITCODE";Get-Content "$env:TEMP\GenesisBuildb0ac6b0.log" -Tail 8;Get-FileHash app/bin/x64/Release/net10.0-windows10.0.19041.0/WinXoticGenesis.exe,app/bin/x64/Release/net10.0-windows10.0.19041.0/WinXoticGenesis.dll |ForEach-Object {$_.Hash};
~~~
