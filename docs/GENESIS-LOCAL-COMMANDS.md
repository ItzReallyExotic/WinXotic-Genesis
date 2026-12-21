# Local validation command record

Selected executed PowerShell commands in the repository root, grouped by test. Historical record only. Temporary directories and evidence already exist. Live providers use network access. Do not repeat installation or overwrite backups. No raw logs, config files or speech are committed.

~~~powershell
$w="$env:LOCALAPPDATA\WinXotic";$i="$env:LOCALAPPDATA\Programs\WinXotic Genesis";Set-Location "$(Get-Location)";$b="$env:TEMP\GenesisValidation-b0ac6b0\app\bin\x64\Release\net10.0-windows10.0.19041.0";$bk="$env:LOCALAPPDATA\GenesisRollback-2cd80d1";$g="$env:APPDATA\GHelper";
$b="$env:TEMP\GenesisValidation-21d29b9";$sdk="$HOME\Documents\Codex\2026-12-06\begin-phase-1-of-winxotic-development\WinXotic\third_party\ADLX";$env:RestoreSources="$HOME\.nuget\packages";$env:NuGetAudit="false";$env:DOTNET_CLI_WORKLOAD_UPDATE_NOTIFY_DISABLE="true";$env:DOTNET_CLI_TELEMETRY_OPTOUT="1";powershell -NoProfile -ExecutionPolicy Bypass -File Build-Exotic.ps1 -AdlxSdkRoot $sdk -NativeGenerator "Visual Studio 18 2026" *> "$bk\installed-build.log";"build $LASTEXITCODE";Get-Content "$bk\installed-build.log" -Tail 10;if($LASTEXITCODE){exit 1};$new=(Resolve-Path 'app\bin\x64\Release\net10.0-windows10.0.19041.0').Path;git rev-parse HEAD;foreach($f in 'WinXoticGenesis.exe','WinXoticGenesis.dll','ExoticAdlxBridge.dll'){ "$f $((Get-FileHash "$new\$f").Hash)"};dotnet run --project tests/TrayInstance -c Release;$stage=$new;$sw=[Diagnostics.Stopwatch]::StartNew();foreach($n in 1..60){$t=$sw.ElapsedMilliseconds;$p=Start-Process -FilePath "$stage\WinXoticGenesis.exe" -ArgumentList '--genesis-adlx','read' -WorkingDirectory $stage -WindowStyle Hidden -PassThru;if(!$p.WaitForExit(6500)){ $p.Kill();throw 'Read timed out'};$code=$p.ExitCode;"$n $code $($sw.ElapsedMilliseconds-$t)"|Tee-Object "$bk\amd-final.txt" -Append;if(($code -band 0xffc0) -ne 0x5200){throw 'unexpected AMD result'}};Get-Date
$b="$env:TEMP\GenesisValidation-21d29b9";$sdk="$HOME\Documents\Codex\2026-12-06\begin-phase-1-of-winxotic-development\WinXotic\third_party\ADLX";$env:RestoreSources="$HOME\.nuget\packages";$env:NuGetAudit="false";$env:DOTNET_CLI_WORKLOAD_UPDATE_NOTIFY_DISABLE="true";$env:DOTNET_CLI_TELEMETRY_OPTOUT="1";foreach($mode in 'normal','fault','stall'){dotnet run --project tests/AdlxConcurrency -c Release -- --broker $mode;if($LASTEXITCODE){throw $mode}}
$b="$env:TEMP\GenesisValidation-21d29b9";$sdk="$HOME\Documents\Codex\2026-12-06\begin-phase-1-of-winxotic-development\WinXotic\third_party\ADLX";$env:RestoreSources="$HOME\.nuget\packages";$env:NuGetAudit="false";$env:DOTNET_CLI_WORKLOAD_UPDATE_NOTIFY_DISABLE="true";$env:DOTNET_CLI_TELEMETRY_OPTOUT="1";$env:Path="$w\MediaTools\FFmpeg;"+$env:Path;$cases=@('GamepadIsolation','OverlayIsolation','ScreenOff --streams','Recovery','MediaTools','Sidebar','StreamingRoute --hud-preset','ConsoleHome --preview-check','PowerControls --recovery','ScalingTarget --handoff','ScalingTarget --guards','Streaming --profiles','Streaming --origins','SaveSync --conflicts','SaveSync --rollback','RomDiscovery --titles','RomDiscovery --playlist','FullscreenRoute --toggles','FullscreenRoute --tabs','HudReadings --gpu','TrailerRoute --paging');foreach($case in $cases){$n,$opt=$case.Split(' ');$out="$bk\$case.txt";$params=@('run','--project',"tests/$n",'-c','Release');if($opt){$params+=@('--',$opt)};if($n -eq 'MediaTools'){$params+=@('--',"$w\MediaTools\FFmpeg\ffmpeg.exe","$w\MediaTools\FFmpeg\ffprobe.exe")}; & dotnet @params *> $out; "$case exit $LASTEXITCODE pass lines $(@(Select-String -Path $out -Pattern '^PASS').Count)";if($LASTEXITCODE){Get-Content $out|Select-String 'error CS|FAIL|Exception|error NU'|Select-Object -First 1|ForEach-Object {$_.Line.Substring(0,[math]::Min(205,$_.Line.Length))}}};Get-Date
$b="$env:TEMP\GenesisValidation-21d29b9";$sdk="$HOME\Documents\Codex\2026-12-06\begin-phase-1-of-winxotic-development\WinXotic\third_party\ADLX";$env:RestoreSources="$HOME\.nuget\packages";$env:NuGetAudit="false";$env:DOTNET_CLI_WORKLOAD_UPDATE_NOTIFY_DISABLE="true";$env:DOTNET_CLI_TELEMETRY_OPTOUT="1";$env:Path="$w\MediaTools\FFmpeg;"+$env:Path;$fixtures=Join-Path $env:TEMP 'Genesis-Synthetic-20261220';$env:WINXOTIC_WHISPER_MODEL="$i\Intelligence\Assets\ggml-base.en.bin";$env:WINXOTIC_WHISPER_ACCURATE_MODEL="$i\Intelligence\Assets\ggml-small.en-q5_1.bin";$test="tests\IntelligenceSystem\bin\x64\Release\net10.0-windows10.0.19041.0\IntelligenceSystem.exe";powershell -NoProfile -ExecutionPolicy Bypass -File scripts/Test-ManagedRegression.ps1;"managed exit $LASTEXITCODE";foreach($mode in 'diagnostics','guard','router','matcher','segmenter','analyzer'){ $res=& $test $mode; "$mode exit $LASTEXITCODE";$res|Select-Object -Last 1};foreach($suite in 'TrailerRoute','OfflineTrailers'){ $arg=if($suite -eq 'TrailerRoute'){'--activation'}else{'--migration'}; $res=dotnet run --project tests/$suite -c Release --no-restore -- $arg 2>&1; "$suite $LASTEXITCODE";$res|ForEach-Object {"$_"}|Where-Object {$_ -match 'error CS|Exception|FAIL|PASS'}|Select-Object -Last 2}
$src='tests\TrailerSystem\bin\x64\Release\net10.0-windows10.0.19041.0';foreach($provider in 'steam','youtube'){$dir=Join-Path "$env:TEMP" "Genesis-$provider-2cd80d1";New-Item -ItemType Directory $dir -ErrorAction Stop|Out-Null;Copy-Item "$src\*" $dir -Recurse -Exclude *.gguf,*.bin;@{genesis_fixture=1;cosmic_trailer_storage="$dir\";cosmic_media_auto_install=0;cosmic_media_auto_update=0;intelligence_microphone_enabled=0}|ConvertTo-Json|Set-Content "$dir\config.json" -Encoding ascii;& "$dir\TrailerSystem.exe" live-fixture $provider;"$provider exit $LASTEXITCODE";& "$dir\TrailerSystem.exe" live-fixture verify;"restart $LASTEXITCODE"}
$env:Path="$w\MediaTools\FFmpeg;"+$env:Path;$res=foreach($provider in 'steam','youtube'){foreach($f in Get-ChildItem "$env:TEMP\Genesis-$provider-2cd80d1\Trailers" -Recurse -Filter '*.mp4'){$meta=ffprobe -v error -show_entries stream=codec_type,codec_name:format=duration -of json $f.FullName|ConvertFrom-Json;$decode=ffmpeg -nostdin -hide_banner -v info -xerror -threads 2 -i $f.FullName -map 0:v:0 -map '0:a:0?' -af volumedetect -f null - 2>&1;$exit=$LASTEXITCODE;[pscustomobject]@{Provider=$provider;Type=if($f.Name -match 'micro'){'micro'}else{'full'};Seconds=$meta.format.duration;MB=[math]::Round($f.Length/1MB,2);Codec=$meta.streams.codec_name -join ',';Audio=($decode|Select-String 'mean_volume:'|ForEach-Object {($_.Line -split 'mean_volume: ')[1]});ExitCode=$exit;File=$f.Name}}};$res|Export-Csv "$bk\live-media.csv" -NoTypeInformation;$res|Format-Table Provider,Type,Seconds,MB,Codec,Audio,ExitCode
dotnet build tests/IntelligenceSystem --no-restore -p:Platform=x64 -c Release |Select-Object -Last 4;if($LASTEXITCODE){exit 1};$fixtures=Join-Path $env:TEMP 'Genesis-Synthetic-20261220';$env:WINXOTIC_WHISPER_MODEL="$i\Intelligence\Assets\ggml-base.en.bin";$env:WINXOTIC_WHISPER_ACCURATE_MODEL="$i\Intelligence\Assets\ggml-small.en-q5_1.bin";$test="tests\IntelligenceSystem\bin\x64\Release\net10.0-windows10.0.19041.0\IntelligenceSystem.exe";$out=Join-Path $env:TEMP ('GenesisWindow-'+[guid]::NewGuid().ToString('N'));New-Item -ItemType Directory $out|Out-Null;Copy-Item "$(Split-Path $test)\*" $out -Recurse -Exclude *.gguf,*.bin; '{"genesis_fixture":1,"intelligence_microphone_enabled":0,"intelligence_background_host":0,"intelligence_voice_commands":0,"cosmic_trailer_enabled":0}'|Set-Content "$out\config.json" -Encoding ascii;Write-Output $out;& "$out\IntelligenceSystem.exe" genesis-playback "$env:TEMP\Genesis-steam-2cd80d1\Trailers" "$env:TEMP\Genesis-youtube-2cd80d1\Trailers";"exit $LASTEXITCODE"
undefined
dotnet build tests/IntelligenceSystem --no-restore -p:Platform=x64 -c Release |Select-Object -Last 4;if($LASTEXITCODE){exit 1};$fixtures=Join-Path $env:TEMP 'Genesis-Synthetic-20261220';$env:WINXOTIC_WHISPER_MODEL="$i\Intelligence\Assets\ggml-base.en.bin";$env:WINXOTIC_WHISPER_ACCURATE_MODEL="$i\Intelligence\Assets\ggml-small.en-q5_1.bin";$test="tests\IntelligenceSystem\bin\x64\Release\net10.0-windows10.0.19041.0\IntelligenceSystem.exe";$out=Join-Path $env:TEMP ('GenesisWindow-'+[guid]::NewGuid().ToString('N'));New-Item -ItemType Directory $out|Out-Null;Copy-Item "$(Split-Path $test)\*" $out -Recurse -Exclude *.gguf,*.bin; '{"genesis_fixture":1,"intelligence_microphone_enabled":0,"intelligence_background_host":0,"intelligence_voice_commands":0,"cosmic_trailer_enabled":0}'|Set-Content "$out\config.json" -Encoding ascii;Write-Output $out; $env:WINXOTIC_AXIOM_TEST_WAV="$fixtures\neutral.wav";& "$out\IntelligenceSystem.exe" privacy;"exit $LASTEXITCODE"
$fixtures=Join-Path $env:TEMP 'Genesis-Synthetic-20261220';$env:WINXOTIC_WHISPER_MODEL="$i\Intelligence\Assets\ggml-base.en.bin";$env:WINXOTIC_WHISPER_ACCURATE_MODEL="$i\Intelligence\Assets\ggml-small.en-q5_1.bin";$test="tests\IntelligenceSystem\bin\x64\Release\net10.0-windows10.0.19041.0\IntelligenceSystem.exe";Add-Type -AssemblyName System.Speech
$voice=New-Object System.Speech.Synthesis.SpeechSynthesizer
$list=@();$n=0
foreach($v in $voice.GetInstalledVoices()){if(!$v.Enabled -or $v.VoiceInfo.Culture.TwoLetterISOLanguageName -ne 'en'){continue};$voice.SelectVoice($v.VoiceInfo.Name)
foreach($speed in -2,-1,0,1,2){$voice.Rate=$speed;$n++;foreach($item in @{'hey_axiom'='Hey Axiom';'priority_stop'='Axiom stop';'neutral'='Hey Alex, could you pass the controller?';'neutral2'='Can you launch the game?';'neutral3'='We should stop for lunch';'neutral4'='Hey, actually I am busy';'neutral5'='What time is it?'}.GetEnumerator()){
    $f="$fixtures\$($item.Key)_speed$n.wav";$list+=$f
    $voice.SetOutputToWaveFile($f)
    $voice.Speak($item.Value)
    $voice.SetOutputToNull()
}}}
$voice.Dispose()
& $test kws @list > "$bk\rates.txt";"KWS $LASTEXITCODE count=$($list.Count)";Select-String 'FAIL |SUMMARY' "$bk\rates.txt"|ForEach-Object Line
$data=Import-Csv "$bk\installed-mixed.csv";$data|Group-Object Id|ForEach-Object {$a=$_.Group;$x=$a[0];$y=$a[-1];$s=[double]$y.Seconds-$x.Seconds;"PID $($x.Id) n=$($a.Count) duration=$s CPUcores=$(([double]$y.CPU-$x.CPU)/$s) WS=$($x.WS)..$($y.WS) private=$($x.Private)..$($y.Private) handles=$($x.Handles)..$($y.Handles) stalled=$(@($a|Where-Object Responding -ne True).Count) battery=$($x.Capacity)..$($y.Capacity) rate=$((($a|Measure-Object DischargeMW -Average).Average))"};Get-Date;
~~~
Additional executed test commands. Service steps used scoped task stop after Restart Manager returned 351, named pipe shutdown and a two-file replacement with hash checks. See [deployment record](GENESIS-LOCAL.md). Do not reuse historical process identifiers.

~~~powershell
$b="$env:TEMP\GenesisValidation-21d29b9";$sdk="$HOME\Documents\Codex\2026-12-06\begin-phase-1-of-winxotic-development\WinXotic\third_party\ADLX";$env:RestoreSources="$HOME\.nuget\packages";$env:NuGetAudit="false";$env:DOTNET_CLI_WORKLOAD_UPDATE_NOTIFY_DISABLE="true";$env:DOTNET_CLI_TELEMETRY_OPTOUT="1";$env:Path="$w\MediaTools\FFmpeg;"+$env:Path;$cases=@('ConsoleHome --return-race','ConsoleHome --spotlight','FullscreenRoute --shelf','HudReadings --battery','HudReadings --layout','HudReadings --media','HudReadings --compact','Sidebar --clock','PowerControls --sessions','ScalingTarget --settings','StreamingRoute --toggles','SaveSync --review','OfflineTrailers --bulk','OfflineTrailers --interruption','OfflineTrailers --permissions','OfflineTrailers --reassign','OfflineTrailers --same-asset','OfflineTrailers --player','ConsoleHome --profiles','ConsoleHome --readings','ConsoleHome --sidebar');foreach($case in $cases){$n,$opt=$case.Split(' ');$out="$bk\$case.txt";$params=@('run','--no-build','--project',"tests/$n",'-c','Release');if($opt){$params+=@('--',$opt)};if($n -eq 'MediaTools'){$params+=@('--',"$w\MediaTools\FFmpeg\ffmpeg.exe","$w\MediaTools\FFmpeg\ffprobe.exe")}; & dotnet @params *> $out; "$case exit $LASTEXITCODE pass lines $(@(Select-String -Path $out -Pattern '^PASS').Count)";if($LASTEXITCODE){Get-Content $out|Select-String 'error CS|FAIL|Exception|error NU'|Select-Object -First 1|ForEach-Object {$_.Line.Substring(0,[math]::Min(205,$_.Line.Length))}}};Get-Date
dotnet run --no-build --project tests/PowerControls -c Release -- --read-only
dotnet run --no-build --project tests/ScalingTarget -c Release -- --installed
dotnet build tests/ConsoleHome --no-restore -c Release
$b="$env:TEMP\GenesisValidation-21d29b9";$sdk="$HOME\Documents\Codex\2026-12-06\begin-phase-1-of-winxotic-development\WinXotic\third_party\ADLX";$env:RestoreSources="$HOME\.nuget\packages";$env:NuGetAudit="false";$env:DOTNET_CLI_WORKLOAD_UPDATE_NOTIFY_DISABLE="true";$env:DOTNET_CLI_TELEMETRY_OPTOUT="1";$env:Path="$w\MediaTools\FFmpeg;"+$env:Path;$cases=@('ConsoleHome --return-race','ConsoleHome --spotlight','ConsoleHome --profiles','ConsoleHome --readings','ConsoleHome --sidebar','ConsoleHome --preview-check');foreach($case in $cases){$n,$opt=$case.Split(' ');$out="$bk\$case.txt";$params=@('run','--no-build','--project',"tests/$n",'-c','Release');if($opt){$params+=@('--',$opt)};if($n -eq 'MediaTools'){$params+=@('--',"$w\MediaTools\FFmpeg\ffmpeg.exe","$w\MediaTools\FFmpeg\ffprobe.exe")}; & dotnet @params *> $out; "$case exit $LASTEXITCODE pass lines $(@(Select-String -Path $out -Pattern '^PASS').Count)";if($LASTEXITCODE){Get-Content $out|Select-String 'error CS|FAIL|Exception|error NU'|Select-Object -First 1|ForEach-Object {$_.Line.Substring(0,[math]::Min(205,$_.Line.Length))}}};Get-Date
function Read-AxiomStatus {
$c=[IO.Pipes.NamedPipeClientStream]::new('.','WinXotic.Axiom.Agent.v1',[IO.Pipes.PipeDirection]::InOut,[IO.Pipes.PipeOptions]::Asynchronous)
try{$c.Connect(900);$writer=[IO.StreamWriter]::new($c);$writer.WriteLine('{"Op":"status"}');$writer.Flush();$reader=[IO.StreamReader]::new($c);$task=$reader.ReadLineAsync();if($task.Wait(1500)){($task.Result|ConvertFrom-Json).Snapshot|Select-Object ProcessId,Conversation,Listening,ConversationActive,MicrophoneEnabled,WakeWord,Suppressed,WakeEngineAvailable,MessageSeq,Runtime,VisualState,LlmStatus}}finally{$c.Dispose()}}
Read-AxiomStatus|Format-List;Get-Process WinXoticGenesis|Format-Table Id,Path,Responding;Get-Content "$g\log.txt" -Tail 100|Select-String 'startup.*ms|Exception|AMD worker|Startup complete'|ForEach-Object {$_.Line.Substring(0,[math]::Min(90,$_.Line.Length))};foreach($f in 'WinXoticGenesis.exe','WinXoticGenesis.dll','ExoticAdlxBridge.dll'){ "$f $((Get-FileHash "$i\$f").Hash)"};Get-Date;$new=$i;$stage=$new;$sw=[Diagnostics.Stopwatch]::StartNew();foreach($n in 1..5){$t=$sw.ElapsedMilliseconds;$p=Start-Process -FilePath "$stage\WinXoticGenesis.exe" -ArgumentList '--genesis-adlx','read' -WorkingDirectory $stage -WindowStyle Hidden -PassThru;if(!$p.WaitForExit(6500)){ $p.Kill();throw 'Read timed out'};$code=$p.ExitCode;"$n $code $($sw.ElapsedMilliseconds-$t)"|Tee-Object "$bk\amd-installed.txt" -Append;if(($code -band 0xffc0) -ne 0x5200){throw 'unexpected AMD result'}};Get-Date
~~~

Historical local maintenance commands, recorded for diagnosis only. Do not replay on an active installation. The first block returned 351. The scoped task stop and installation ran separately. $b referred to the b0ac6b0 validation output shown above.

~~~powershell
$ErrorActionPreference='Stop';$new=(Resolve-Path 'app\bin\x64\Release\net10.0-windows10.0.19041.0').Path;$files=@('WinXoticGenesis.dll','ExoticAdlxBridge.dll')
$tasks=@(Get-ScheduledTask GHelper*|Where-Object {$_.Actions.Execute -eq "$i\WinXoticGenesis.exe"});$trayTask=@($tasks|Where-Object {$_.Actions.Arguments -eq 'startup'});$agentTask=@($tasks|Where-Object {$_.Actions.Arguments -eq 'axiom-agent'});if($trayTask.Count -ne 1 -or $agentTask.Count -ne 1){throw 'Unexpected tasks'}
foreach($f in $files){if((Get-FileHash "$i\$f").Hash -ne (Get-FileHash "$b\$f").Hash){throw "intermediate mismatch $f"}}
if((Get-FileHash "$i\WinXoticGenesis.exe").Hash -ne (Get-FileHash "$new\WinXoticGenesis.exe").Hash){throw 'apphost mismatch'}
if((Get-FileHash "$new\WinXoticGenesis.dll").Hash -ne 'C58B4BDB637D662B0A52EB4491A49730B31A011272F4A6326EBF30F04201F5E3' -or (Get-FileHash "$new\ExoticAdlxBridge.dll").Hash -ne '203B51E4CFAB9B6399950719D569B753A4FE54CF70490E3D9193041D89BC563B'){throw 'artifact drift'}
Add-Type @'
using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
public class GenesisInstaller {
 [StructLayout(LayoutKind.Sequential)] struct Target {public int id; public System.Runtime.InteropServices.ComTypes.FILETIME time;}
 [DllImport("rstrtmgr.dll", CharSet=CharSet.Unicode)] static extern int RmStartSession(out uint s,int flags,StringBuilder key);
 [DllImport("rstrtmgr.dll")] static extern int RmRegisterResources(uint s,uint files,IntPtr names,uint count,Target[] processes,uint services,IntPtr svcs);
 [DllImport("rstrtmgr.dll")] static extern int RmShutdown(uint s,uint flags,IntPtr cb);
 [DllImport("rstrtmgr.dll")] static extern int RmEndSession(uint s);
 public static int CloseTray(Process tray) {
  long start=tray.StartTime.ToFileTime();
  var target=new Target { id=tray.Id };
  target.time.dwLowDateTime=(int)start; target.time.dwHighDateTime=(int)(start>>32);
  uint s;
  int result=RmStartSession(out s,0,new StringBuilder(33));
  if(result!=0)return result;
  try {
   result=RmRegisterResources(s,0,IntPtr.Zero,1,new[]{target},0,IntPtr.Zero);
   return result==0 ? RmShutdown(s,0,IntPtr.Zero) : result;
  }finally{RmEndSession(s);}
 }
}
'@
function Read-AxiomStatus {
$c=[IO.Pipes.NamedPipeClientStream]::new('.','WinXotic.Axiom.Agent.v1',[IO.Pipes.PipeDirection]::InOut,[IO.Pipes.PipeOptions]::Asynchronous)
try{$c.Connect(900);$writer=[IO.StreamWriter]::new($c);$writer.WriteLine('{"Op":"status"}');$writer.Flush();$reader=[IO.StreamReader]::new($c);$task=$reader.ReadLineAsync();if($task.Wait(1500)){($task.Result|ConvertFrom-Json).Snapshot|Select-Object ProcessId,Conversation,Listening,ConversationActive,MicrophoneEnabled,WakeWord,Suppressed,WakeEngineAvailable,MessageSeq,Runtime,VisualState,LlmStatus}}finally{$c.Dispose()}}
function Stop-GenesisAgent {
$c=[IO.Pipes.NamedPipeClientStream]::new('.','WinXotic.Axiom.Agent.v1',[IO.Pipes.PipeDirection]::InOut,[IO.Pipes.PipeOptions]::Asynchronous)
try{$c.Connect(900);$writer=[IO.StreamWriter]::new($c);$writer.WriteLine('{"Op":"shutdown"}');$writer.Flush();$reader=[IO.StreamReader]::new($c);$task=$reader.ReadLineAsync();if($task.Wait(1500)){($task.Result|ConvertFrom-Json).Snapshot|Select-Object ProcessId,Conversation,Listening,ConversationActive,MicrophoneEnabled,WakeWord,Suppressed,WakeEngineAvailable,MessageSeq,Runtime,VisualState,LlmStatus}}finally{$c.Dispose()}}

$status=Read-AxiomStatus
if($status.Conversation -ne 'Standby' -or $status.ProcessId -ne 19528){throw 'agent busy'}
$tray=Get-Process -Id 14824
if($tray.Path -ne "$i\WinXoticGenesis.exe"){throw 'unexpected path'}
New-Item -ItemType Directory "$bk\intermediate"|Out-Null
foreach($f in $files){Copy-Item "$i\$f" "$bk\intermediate\$f"}
Copy-Item "$g\config.json" "$bk\intermediate\config.json"
"restart manager result $([GenesisInstaller]::CloseTray($tray))"
if(!$tray.WaitForExit(6000)){throw 'tray remains'}

~~~

~~~powershell
$ErrorActionPreference='Stop';$new=(Resolve-Path 'app\bin\x64\Release\net10.0-windows10.0.19041.0').Path;$files=@('WinXoticGenesis.dll','ExoticAdlxBridge.dll')
$tasks=@(Get-ScheduledTask GHelper*|Where-Object {$_.Actions.Execute -eq "$i\WinXoticGenesis.exe"});$trayTask=@($tasks|Where-Object {$_.Actions.Arguments -eq 'startup'});$agentTask=@($tasks|Where-Object {$_.Actions.Arguments -eq 'axiom-agent'});if($trayTask.Count -ne 1 -or $agentTask.Count -ne 1){throw 'Unexpected tasks'}
foreach($f in $files){if((Get-FileHash "$i\$f").Hash -ne (Get-FileHash "$b\$f").Hash){throw "intermediate mismatch $f"}}
if((Get-FileHash "$i\WinXoticGenesis.exe").Hash -ne (Get-FileHash "$new\WinXoticGenesis.exe").Hash){throw 'apphost mismatch'}
if((Get-FileHash "$new\WinXoticGenesis.dll").Hash -ne 'C58B4BDB637D662B0A52EB4491A49730B31A011272F4A6326EBF30F04201F5E3' -or (Get-FileHash "$new\ExoticAdlxBridge.dll").Hash -ne '203B51E4CFAB9B6399950719D569B753A4FE54CF70490E3D9193041D89BC563B'){throw 'artifact drift'}
function Read-AxiomStatus {
$c=[IO.Pipes.NamedPipeClientStream]::new('.','WinXotic.Axiom.Agent.v1',[IO.Pipes.PipeDirection]::InOut,[IO.Pipes.PipeOptions]::Asynchronous)
try{$c.Connect(900);$writer=[IO.StreamWriter]::new($c);$writer.WriteLine('{"Op":"status"}');$writer.Flush();$reader=[IO.StreamReader]::new($c);$task=$reader.ReadLineAsync();if($task.Wait(1500)){($task.Result|ConvertFrom-Json).Snapshot|Select-Object ProcessId,Conversation,Listening,ConversationActive,MicrophoneEnabled,WakeWord,Suppressed,WakeEngineAvailable,MessageSeq,Runtime,VisualState,LlmStatus}}finally{$c.Dispose()}}

$tray=Get-Process -Id 14824
if($tray.Path -ne "$i\WinXoticGenesis.exe" -or (Read-AxiomStatus).Conversation -ne 'Standby'){throw 'state changed'}
if((Get-FileHash "$bk\intermediate\config.json").Hash -ne (Get-FileHash "$g\config.json").Hash){throw 'configuration changed'}
$trayTask |Stop-ScheduledTask
if(!$tray.WaitForExit(7000)){throw 'tray remains'};Get-Date
~~~

~~~powershell
$ErrorActionPreference='Stop';$new=(Resolve-Path 'app\bin\x64\Release\net10.0-windows10.0.19041.0').Path;$files=@('WinXoticGenesis.dll','ExoticAdlxBridge.dll')
$tasks=@(Get-ScheduledTask GHelper*|Where-Object {$_.Actions.Execute -eq "$i\WinXoticGenesis.exe"});$trayTask=@($tasks|Where-Object {$_.Actions.Arguments -eq 'startup'});$agentTask=@($tasks|Where-Object {$_.Actions.Arguments -eq 'axiom-agent'});if($trayTask.Count -ne 1 -or $agentTask.Count -ne 1){throw 'Unexpected tasks'}
foreach($f in $files){if((Get-FileHash "$i\$f").Hash -ne (Get-FileHash "$b\$f").Hash){throw "intermediate mismatch $f"}}
if((Get-FileHash "$i\WinXoticGenesis.exe").Hash -ne (Get-FileHash "$new\WinXoticGenesis.exe").Hash){throw 'apphost mismatch'}
if((Get-FileHash "$new\WinXoticGenesis.dll").Hash -ne 'C58B4BDB637D662B0A52EB4491A49730B31A011272F4A6326EBF30F04201F5E3' -or (Get-FileHash "$new\ExoticAdlxBridge.dll").Hash -ne '203B51E4CFAB9B6399950719D569B753A4FE54CF70490E3D9193041D89BC563B'){throw 'artifact drift'}
function Read-AxiomStatus {
$c=[IO.Pipes.NamedPipeClientStream]::new('.','WinXotic.Axiom.Agent.v1',[IO.Pipes.PipeDirection]::InOut,[IO.Pipes.PipeOptions]::Asynchronous)
try{$c.Connect(900);$writer=[IO.StreamWriter]::new($c);$writer.WriteLine('{"Op":"status"}');$writer.Flush();$reader=[IO.StreamReader]::new($c);$task=$reader.ReadLineAsync();if($task.Wait(1500)){($task.Result|ConvertFrom-Json).Snapshot|Select-Object ProcessId,Conversation,Listening,ConversationActive,MicrophoneEnabled,WakeWord,Suppressed,WakeEngineAvailable,MessageSeq,Runtime,VisualState,LlmStatus}}finally{$c.Dispose()}}
function Stop-GenesisAgent {
$c=[IO.Pipes.NamedPipeClientStream]::new('.','WinXotic.Axiom.Agent.v1',[IO.Pipes.PipeDirection]::InOut,[IO.Pipes.PipeOptions]::Asynchronous)
try{$c.Connect(900);$writer=[IO.StreamWriter]::new($c);$writer.WriteLine('{"Op":"shutdown"}');$writer.Flush();$reader=[IO.StreamReader]::new($c);$task=$reader.ReadLineAsync();if($task.Wait(1500)){($task.Result|ConvertFrom-Json).Snapshot|Select-Object ProcessId,Conversation,Listening,ConversationActive,MicrophoneEnabled,WakeWord,Suppressed,WakeEngineAvailable,MessageSeq,Runtime,VisualState,LlmStatus}}finally{$c.Dispose()}}

if(Get-Process -Id 14824 -ErrorAction SilentlyContinue){throw 'tray active'}
$agent=Get-Process -Id 19528 -ErrorAction SilentlyContinue
if($agent -and $agent.Path -eq "$i\WinXoticGenesis.exe"){Stop-GenesisAgent|Select-Object ProcessId;if(!$agent.WaitForExit(7000)){throw 'agent remains'}}
if(Get-Process WinXoticGenesis -ErrorAction SilentlyContinue){throw 'still active'}
Copy-Item "$g\config.json" "$bk\intermediate\flushed.json"
try{foreach($f in $files){Copy-Item "$new\$f" "$i\$f" -Force;if((Get-FileHash "$i\$f").Hash -ne (Get-FileHash "$new\$f").Hash){throw 'install mismatch'}}}
catch{foreach($f in $files){Copy-Item "$bk\intermediate\$f" "$i\$f" -Force};throw}
finally{$agentTask|Start-ScheduledTask;Start-Sleep 1;$trayTask|Start-ScheduledTask}
Start-Sleep 6;Read-AxiomStatus;Get-Process WinXoticGenesis|Select-Object Id,Path,Responding;Get-Date
~~~

Final installed sampling, for historical process IDs only.

~~~powershell
$timer=[Diagnostics.Stopwatch]::StartNew();foreach($j in 0..60){$power=Get-CimInstance -Namespace root/wmi BatteryStatus;foreach($p in Get-Process -Id 7720,17048 -ErrorAction Stop){[pscustomobject]@{Seconds=$timer.Elapsed.TotalSeconds;Id=$p.Id;CPU=$p.CPU;WS=$p.WorkingSet64;Private=$p.PrivateMemorySize64;Handles=$p.HandleCount;Responding=$p.Responding;DischargeMW=$power.DischargeRate;Capacity=$power.RemainingCapacity}|Export-Csv "$bk\installed-final.csv" -NoTypeInformation -Append};if($j -lt 60){Start-Sleep 5}};$data=Import-Csv "$bk\installed-final.csv";$data|Group-Object Id|ForEach-Object {$a=$_.Group;$x=$a[0];$y=$a[-1];$s=[double]$y.Seconds-$x.Seconds;"PID $($x.Id) n=$($a.Count) duration=$s CPUcores=$(([double]$y.CPU-$x.CPU)/$s) WS=$($x.WS)..$($y.WS) private=$($x.Private)..$($y.Private) handles=$($x.Handles)..$($y.Handles) stalled=$(@($a|Where-Object Responding -ne True).Count) battery=$($x.Capacity)..$($y.Capacity) rate=$((($a|Measure-Object DischargeMW -Average).Average))"};Get-Date;
~~~
