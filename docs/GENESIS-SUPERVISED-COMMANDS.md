# Supervised engineering command record

Historical commands from the Ally. Do not run as a batch. Installation is pinned to the observed process IDs and hashes and is unsafe to reuse on a changed system. From the Genesis root, the command environment used these local directories.

~~~powershell
$w="$env:LOCALAPPDATA\WinXotic";$i="$env:LOCALAPPDATA\Programs\WinXotic Genesis";$bk="$env:LOCALAPPDATA\GenesisRollback-2cd80d1";$g="$env:APPDATA\GHelper";
$b="$env:TEMP\GenesisValidation-21d29b9";$sdk="$HOME\Documents\Codex\2026-12-06\begin-phase-1-of-winxotic-development\WinXotic\third_party\ADLX";$env:RestoreSources="$HOME\.nuget\packages";$env:NuGetAudit="false";$env:DOTNET_CLI_WORKLOAD_UPDATE_NOTIFY_DISABLE="true";$env:DOTNET_CLI_TELEMETRY_OPTOUT="1";
~~~

## vrun

~~~powershell
$b="$env:TEMP\GenesisValidation-21d29b9";$sdk="$HOME\Documents\Codex\2026-12-06\begin-phase-1-of-winxotic-development\WinXotic\third_party\ADLX";$env:RestoreSources="$HOME\.nuget\packages";$env:NuGetAudit="false";$env:DOTNET_CLI_WORKLOAD_UPDATE_NOTIFY_DISABLE="true";$env:DOTNET_CLI_TELEMETRY_OPTOUT="1";$fixtures=Join-Path $env:TEMP 'Genesis-Synthetic-20261220';$env:WINXOTIC_WHISPER_MODEL="$i\Intelligence\Assets\ggml-base.en.bin";$env:WINXOTIC_WHISPER_ACCURATE_MODEL="$i\Intelligence\Assets\ggml-small.en-q5_1.bin";$test="tests\IntelligenceSystem\bin\x64\Release\net10.0-windows10.0.19041.0\IntelligenceSystem.exe";dotnet build tests/IntelligenceSystem --no-restore -p:Platform=x64 -c Release *> "$bk\voicebuild.log";if($LASTEXITCODE){Get-Content "$bk\voicebuild.log" -Tail 6;exit 1};foreach($mode in 'router','guard','segmenter','matcher'){& $test $mode|Select-String 'FAIL|TOTAL|ROUTER'|Select-Object -Last 6};Get-Date -Format T
~~~

## finalchecks

~~~powershell
$b="$env:TEMP\GenesisValidation-21d29b9";$sdk="$HOME\Documents\Codex\2026-12-06\begin-phase-1-of-winxotic-development\WinXotic\third_party\ADLX";$env:RestoreSources="$HOME\.nuget\packages";$env:NuGetAudit="false";$env:DOTNET_CLI_WORKLOAD_UPDATE_NOTIFY_DISABLE="true";$env:DOTNET_CLI_TELEMETRY_OPTOUT="1";$env:Path="$w\MediaTools\FFmpeg;"+$env:Path;$fixtures=Join-Path $env:TEMP 'Genesis-Synthetic-20261220';$env:WINXOTIC_WHISPER_MODEL="$i\Intelligence\Assets\ggml-base.en.bin";$env:WINXOTIC_WHISPER_ACCURATE_MODEL="$i\Intelligence\Assets\ggml-small.en-q5_1.bin";$test="tests\IntelligenceSystem\bin\x64\Release\net10.0-windows10.0.19041.0\IntelligenceSystem.exe";powershell -NoProfile -ExecutionPolicy Bypass -File scripts/Test-ManagedRegression.ps1;"managed exit $LASTEXITCODE";foreach($mode in 'diagnostics','guard','router','matcher','segmenter','analyzer'){ $res=& $test $mode; "$mode exit $LASTEXITCODE";$res|Select-Object -Last 1};foreach($suite in 'TrailerRoute','OfflineTrailers'){ $arg=if($suite -eq 'TrailerRoute'){'--activation'}else{'--migration'}; $res=dotnet run --project tests/$suite -c Release --no-restore -- $arg 2>&1; "$suite $LASTEXITCODE";$res|ForEach-Object {"$_"}|Where-Object {$_ -match 'error CS|Exception|FAIL|PASS'}|Select-Object -Last 2}
~~~

## service

~~~powershell
dotnet build tests/IntelligenceSystem --no-restore -p:Platform=x64 -c Release |Select-Object -Last 4;if($LASTEXITCODE){exit 1};$fixtures=Join-Path $env:TEMP 'Genesis-Synthetic-20261220';$env:WINXOTIC_WHISPER_MODEL="$i\Intelligence\Assets\ggml-base.en.bin";$env:WINXOTIC_WHISPER_ACCURATE_MODEL="$i\Intelligence\Assets\ggml-small.en-q5_1.bin";$test="tests\IntelligenceSystem\bin\x64\Release\net10.0-windows10.0.19041.0\IntelligenceSystem.exe";$out=Join-Path $env:TEMP ('GenesisWindow-'+[guid]::NewGuid().ToString('N'));New-Item -ItemType Directory $out|Out-Null;Copy-Item "$(Split-Path $test)\*" $out -Recurse -Exclude *.gguf,*.bin; '{"genesis_fixture":1,"intelligence_microphone_enabled":0,"intelligence_background_host":0,"intelligence_voice_commands":0,"cosmic_trailer_enabled":0}'|Set-Content "$out\config.json" -Encoding ascii;Write-Output $out; & "$out\IntelligenceSystem.exe" service *> "$bk\service-run.txt";"exit $LASTEXITCODE";Select-String 'FAIL|TOTAL|Exception' "$bk\service-run.txt"|ForEach-Object Line|Select-Object -First 6;Get-Date -Format T
~~~

## privacy

~~~powershell
dotnet build tests/IntelligenceSystem --no-restore -p:Platform=x64 -c Release |Select-Object -Last 4;if($LASTEXITCODE){exit 1};$fixtures=Join-Path $env:TEMP 'Genesis-Synthetic-20261220';$env:WINXOTIC_WHISPER_MODEL="$i\Intelligence\Assets\ggml-base.en.bin";$env:WINXOTIC_WHISPER_ACCURATE_MODEL="$i\Intelligence\Assets\ggml-small.en-q5_1.bin";$test="tests\IntelligenceSystem\bin\x64\Release\net10.0-windows10.0.19041.0\IntelligenceSystem.exe";$out=Join-Path $env:TEMP ('GenesisWindow-'+[guid]::NewGuid().ToString('N'));New-Item -ItemType Directory $out|Out-Null;Copy-Item "$(Split-Path $test)\*" $out -Recurse -Exclude *.gguf,*.bin; '{"genesis_fixture":1,"intelligence_microphone_enabled":0,"intelligence_background_host":0,"intelligence_voice_commands":0,"cosmic_trailer_enabled":0}'|Set-Content "$out\config.json" -Encoding ascii;Write-Output $out; $env:WINXOTIC_AXIOM_TEST_WAV="$fixtures\neutral.wav";& "$out\IntelligenceSystem.exe" privacy;"exit $LASTEXITCODE"
~~~

## mediacheck

~~~powershell
dotnet build tests/IntelligenceSystem --no-restore -p:Platform=x64 -c Release |Select-Object -Last 4;if($LASTEXITCODE){exit 1};$fixtures=Join-Path $env:TEMP 'Genesis-Synthetic-20261220';$env:WINXOTIC_WHISPER_MODEL="$i\Intelligence\Assets\ggml-base.en.bin";$env:WINXOTIC_WHISPER_ACCURATE_MODEL="$i\Intelligence\Assets\ggml-small.en-q5_1.bin";$test="tests\IntelligenceSystem\bin\x64\Release\net10.0-windows10.0.19041.0\IntelligenceSystem.exe";$out=Join-Path $env:TEMP ('GenesisWindow-'+[guid]::NewGuid().ToString('N'));New-Item -ItemType Directory $out|Out-Null;Copy-Item "$(Split-Path $test)\*" $out -Recurse -Exclude *.gguf,*.bin; '{"genesis_fixture":1,"intelligence_microphone_enabled":0,"intelligence_background_host":0,"intelligence_voice_commands":0,"cosmic_trailer_enabled":0}'|Set-Content "$out\config.json" -Encoding ascii;Write-Output $out;& "$out\IntelligenceSystem.exe" genesis-playback "$env:TEMP\Genesis-steam-2cd80d1\Trailers" "$env:TEMP\Genesis-youtube-2cd80d1\Trailers";"exit $LASTEXITCODE"
~~~

## namedcheck

~~~powershell
$cfg=Get-Content "$g\config.json" -Raw|ConvertFrom-Json;$states=($cfg.phase4_library_state|ConvertFrom-Json).PSObject.Properties.Value;$probe="$w\MediaTools\FFmpeg\ffprobe.exe";$cat=$cfg.phase4_library_catalog|ConvertFrom-Json;$all=$cfg.phase4_library_state|ConvertFrom-Json;$targets=$cat|Where-Object {$_.Name -match 'Crypt Custodian|Sonic Heroes|Dark Souls.*III'};$root="$env:TEMP\Genesis-RealShelf-5fd461d";$n=0;foreach($game in ($targets|Sort-Object Name)){ $m=$all.($game.Path).Metadata;$d=New-Item -ItemType Directory "$root\$n" -Force;Copy-Item -LiteralPath $m.LocalVideo -Destination "$d\full.mp4";Copy-Item -LiteralPath $m.LocalMicroVideo -Destination "$d\micro.mp4";$n++};$env:GENESIS_CHECK_OUTPUT=1;$b="$env:TEMP\GenesisValidation-21d29b9";$sdk="$HOME\Documents\Codex\2026-12-06\begin-phase-1-of-winxotic-development\WinXotic\third_party\ADLX";$env:RestoreSources="$HOME\.nuget\packages";$env:NuGetAudit="false";$env:DOTNET_CLI_WORKLOAD_UPDATE_NOTIFY_DISABLE="true";$env:DOTNET_CLI_TELEMETRY_OPTOUT="1";dotnet build tests/IntelligenceSystem --no-restore -p:Platform=x64 -c Release |Select-Object -Last 4;if($LASTEXITCODE){exit 1};$fixtures=Join-Path $env:TEMP 'Genesis-Synthetic-20261220';$env:WINXOTIC_WHISPER_MODEL="$i\Intelligence\Assets\ggml-base.en.bin";$env:WINXOTIC_WHISPER_ACCURATE_MODEL="$i\Intelligence\Assets\ggml-small.en-q5_1.bin";$test="tests\IntelligenceSystem\bin\x64\Release\net10.0-windows10.0.19041.0\IntelligenceSystem.exe";$out=Join-Path $env:TEMP ('GenesisWindow-'+[guid]::NewGuid().ToString('N'));New-Item -ItemType Directory $out|Out-Null;Copy-Item "$(Split-Path $test)\*" $out -Recurse -Exclude *.gguf,*.bin; '{"genesis_fixture":1,"intelligence_microphone_enabled":0,"intelligence_background_host":0,"intelligence_voice_commands":0,"cosmic_trailer_enabled":0}'|Set-Content "$out\config.json" -Encoding ascii;Write-Output $out;& "$out\IntelligenceSystem.exe" genesis-playback "$root" "$env:TEMP\Genesis-youtube-2cd80d1\Trailers";"exit $LASTEXITCODE"
~~~

## events

~~~powershell
$from=(Get-Date).Date.AddHours(13).AddMinutes(6);foreach($q in @(@{LogName='Application';Id=1000,1001,1002,1026;StartTime=$from},@{LogName='System';Id=4101;StartTime=$from})){try{$rows=Get-WinEvent -FilterHashtable $q -ErrorAction Stop|Where-Object {$_.Message -match 'WinXoticGenesis|IntelligenceSystem' -or $_.Id -eq 4101};"$($q.LogName) count=$(@($rows).Count)";$rows|select TimeCreated,Id,ProviderName -First 8}catch{if($_.FullyQualifiedErrorId -like 'NoMatchingEventsFound*'){"$($q.LogName) none"}else{$_.Exception.GetType().Name}}};Get-Date -Format T
~~~

## bench6

~~~powershell
$ids=@(9244,16948);$sw=[Diagnostics.Stopwatch]::StartNew();$file="$bk\post-ec5a94b.csv";foreach($n in 0..120){$bat=Get-CimInstance -Namespace root/wmi BatteryStatus;$mem=Get-CimInstance Win32_PerfFormattedData_GPUPerformanceCounters_GPUProcessMemory -ErrorAction SilentlyContinue;$gpu=Get-CimInstance Win32_PerfFormattedData_GPUPerformanceCounters_GPUEngine -ErrorAction SilentlyContinue;foreach($id in $ids){$p=Get-Process -Id $id -ErrorAction SilentlyContinue; $pattern="pid_${id}_";$m=$mem|Where-Object Name -match $pattern;$u=$gpu|Where-Object Name -match $pattern;[pscustomobject]@{Time=[DateTime]::Now.ToString('o');Seconds=$sw.Elapsed.TotalSeconds;Id=$id;CPU=$p.CPU;WS=$p.WS;Private=$p.PrivateMemorySize64;Handles=$p.HandleCount;Responding=$p.Responding;DischargeMW=$bat.DischargeRate;Capacity=$bat.RemainingCapacity;GpuDedicated=($m|Measure-Object DedicatedUsage -Sum).Sum;GpuShared=($m|Measure-Object SharedUsage -Sum).Sum;PeakEngine=($u|Measure-Object UtilizationPercentage -Maximum).Maximum}|Export-Csv $file -NoTypeInformation -Append};if($n -lt 120){Start-Sleep 5}};$sw.Elapsed.TotalSeconds;Get-Date
~~~

## watch4

~~~powershell
function Read-AxiomStatus {
$c=[IO.Pipes.NamedPipeClientStream]::new('.','WinXotic.Axiom.Agent.v1',[IO.Pipes.PipeDirection]::InOut,[IO.Pipes.PipeOptions]::Asynchronous)
try{$c.Connect(900);$writer=[IO.StreamWriter]::new($c);$writer.WriteLine('{"Op":"status"}');$writer.Flush();$reader=[IO.StreamReader]::new($c);$task=$reader.ReadLineAsync();if($task.Wait(1500)){($task.Result|ConvertFrom-Json).Snapshot|Select-Object ProcessId,Conversation,Listening,ConversationActive,MicrophoneEnabled,WakeWord,Suppressed,WakeEngineAvailable,MessageSeq,Runtime,VisualState,LlmStatus}}finally{$c.Dispose()}}

$last='';$end=(Get-Date).AddMinutes(25)
while((Get-Date) -lt $end){try{$v=Read-AxiomStatus;$line="$($v.ProcessId) $($v.Conversation) $($v.ConversationActive) $($v.MessageSeq) $($v.VisualState) $($v.WakeEngineAvailable)";if($last -ne $line){Add-Content "$bk\physical-04.txt" "$(Get-Date -Format HH:mm:ss.fff) $line";$last=$line}}catch{Start-Sleep 1};Start-Sleep -Milliseconds 300}
~~~

## newbuild

~~~powershell
$b="$env:TEMP\GenesisValidation-21d29b9";$sdk="$HOME\Documents\Codex\2026-12-06\begin-phase-1-of-winxotic-development\WinXotic\third_party\ADLX";$env:RestoreSources="$HOME\.nuget\packages";$env:NuGetAudit="false";$env:DOTNET_CLI_WORKLOAD_UPDATE_NOTIFY_DISABLE="true";$env:DOTNET_CLI_TELEMETRY_OPTOUT="1";powershell -NoProfile -ExecutionPolicy Bypass -File Build-Exotic.ps1 -AdlxSdkRoot $sdk -NativeGenerator "Visual Studio 18 2026" *> "$bk\notice-build.log";"build $LASTEXITCODE";Get-Content "$bk\notice-build.log" -Tail 10;if($LASTEXITCODE){exit 1};$new=(Resolve-Path 'app\bin\x64\Release\net10.0-windows10.0.19041.0').Path;(Get-FileHash "$new\WinXoticGenesis.dll").Hash;git log -1 --oneline
~~~

## Pending 3abe412 installation draft, NEVER EXECUTED. Stale process IDs. Do not run.

~~~powershell
function Read-AxiomStatus {
$c=[IO.Pipes.NamedPipeClientStream]::new('.','WinXotic.Axiom.Agent.v1',[IO.Pipes.PipeDirection]::InOut,[IO.Pipes.PipeOptions]::Asynchronous)
try{$c.Connect(900);$writer=[IO.StreamWriter]::new($c);$writer.WriteLine('{"Op":"status"}');$writer.Flush();$reader=[IO.StreamReader]::new($c);$task=$reader.ReadLineAsync();if($task.Wait(1500)){($task.Result|ConvertFrom-Json).Snapshot|Select-Object ProcessId,Conversation,Listening,ConversationActive,MicrophoneEnabled,WakeWord,Suppressed,WakeEngineAvailable,MessageSeq,Runtime,VisualState,LlmStatus}}finally{$c.Dispose()}}
function Stop-GenesisAgent {
$c=[IO.Pipes.NamedPipeClientStream]::new('.','WinXotic.Axiom.Agent.v1',[IO.Pipes.PipeDirection]::InOut,[IO.Pipes.PipeOptions]::Asynchronous)
try{$c.Connect(900);$writer=[IO.StreamWriter]::new($c);$writer.WriteLine('{"Op":"shutdown"}');$writer.Flush();$reader=[IO.StreamReader]::new($c);$task=$reader.ReadLineAsync();if($task.Wait(1500)){($task.Result|ConvertFrom-Json).Snapshot|Select-Object ProcessId,Conversation,Listening,ConversationActive,MicrophoneEnabled,WakeWord,Suppressed,WakeEngineAvailable,MessageSeq,Runtime,VisualState,LlmStatus}}finally{$c.Dispose()}}
$ErrorActionPreference='Stop'
$new=(Resolve-Path 'app\bin\x64\Release\net10.0-windows10.0.19041.0').Path
$restore="$bk\before-3abe412"
$tasks=@(Get-ScheduledTask GHelper*|Where-Object {$_.Actions.Execute -eq "$i\WinXoticGenesis.exe"});$trayTask=@($tasks|Where-Object {$_.Actions.Arguments -eq 'startup'});$agentTask=@($tasks|Where-Object {$_.Actions.Arguments -eq 'axiom-agent'});if($trayTask.Count -ne 1 -or $agentTask.Count -ne 1){throw 'Unexpected tasks'}
$tray=Get-Process -Id 16948;$agent=Get-Process -Id 9244
if($tray.MainWindowHandle -ne 0 -or $tray.Path -ne "$i\WinXoticGenesis.exe" -or $agent.Path -ne $tray.Path -or (Read-AxiomStatus).Conversation -ne 'Standby'){throw 'not idle'}
$f='WinXoticGenesis.dll';$cfg="$g\config.json"
if((Get-FileHash "$i\$f").Hash -ne 'BD013D572C89D2B81C03A949FE002AA6355FBC141A33059F4897545054F96402' -or (Get-FileHash "$new\$f").Hash -ne 'DDCD23E669DA49EA67538C72A3289BD98BD637BCC29AA53A29A28E864A099B0B'){throw 'hash drift'}
$rx=[regex]'("intelligence_spoken_responses"\s*:\s*)1\b'
if($rx.Matches([IO.File]::ReadAllText($cfg)).Count -ne 1){throw 'flag drift'}
New-Item -ItemType Directory $restore|Out-Null
Copy-Item "$i\$f",$cfg $restore
if((Get-FileHash "$restore\$f").Hash -ne (Get-FileHash "$i\$f").Hash){throw 'backup mismatch'}
$trayTask|Stop-ScheduledTask
if(!$tray.WaitForExit(7000)){throw 'tray still running'}
Stop-GenesisAgent|Out-Null
if(!$agent.WaitForExit(8000)){throw 'agent still running'}
if(Get-Process WinXoticGenesis -ErrorAction SilentlyContinue){throw 'other process'}
Copy-Item $cfg "$restore\flushed.json"
Copy-Item "$w\Intelligence\history.dat" $restore
if(Test-Path "$w\Intelligence\memory.dat"){Copy-Item "$w\Intelligence\memory.dat" $restore}
try{
$raw=[IO.File]::ReadAllText($cfg);if($rx.Matches($raw).Count -ne 1){throw 'flag changed'}
$updated=$rx.Replace($raw,'${1}1')
if(($updated|ConvertFrom-Json).intelligence_spoken_responses -ne 1){throw 'invalid flag'}
Copy-Item "$new\$f" "$i\$f" -Force
if((Get-FileHash "$i\$f").Hash -ne (Get-FileHash "$new\$f").Hash){throw 'copy failed'}
if($updated -cne $raw){throw "unexpected settings drift"}
}catch{Copy-Item "$restore\$f" "$i\$f" -Force;Copy-Item "$restore\flushed.json" $cfg -Force;throw}
finally{$agentTask|Start-ScheduledTask;Start-Sleep 1;$trayTask|Start-ScheduledTask}
Start-Sleep 4;Read-AxiomStatus|Format-List;Get-Process WinXoticGenesis|Format-Table Id,Responding;(Get-Content $cfg -Raw|ConvertFrom-Json).intelligence_spoken_responses;Get-Date -Format T
~~~

## Application and test files changed since 1b4aa4f

~~~
app/Fullscreen/GenesisFullscreenForm.cs
app/Fullscreen/GenesisFullscreenView.Actions.cs
app/Fullscreen/GenesisFullscreenView.cs
app/Intelligence/AudioServices.cs
app/Intelligence/AxiomAgentRuntime.cs
app/Intelligence/AxiomGameLauncher.cs
app/Intelligence/AxiomMemory.cs
app/Intelligence/IntelligencePanel.cs
app/Intelligence/IntelligenceService.Axiom.cs
app/Intelligence/IntelligenceService.Conversation.cs
app/Intelligence/IntelligenceService.cs
app/Intelligence/IntelligenceSettings.cs
app/Intelligence/IntentRouter.cs
app/Intelligence/WhisperRecognizer.cs
app/Library/LibraryGamepad.cs
app/Library/LibraryLauncher.cs
app/Library/RecentTrailerShelf.cs
app/Settings.ConsoleHome.cs
app/Settings.Cosmic.cs
app/Settings.HudController.cs
app/Settings.cs
tests/GamepadIsolation/Program.cs
tests/IntelligenceSystem/GenesisWindowTests.cs
tests/IntelligenceSystem/Program.cs
tests/IntelligenceSystem/QualityTests.cs
tests/IntelligenceSystem/RouterTests.cs
tests/IntelligenceSystem/ServiceTests.cs
~~~
