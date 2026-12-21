param([string[]]$Names,[int[]]$Lengths=@(10,25,50),[int]$Layers=99,[switch]$Bounded)
$ErrorActionPreference='Stop'
$ProgressPreference='SilentlyContinue'
$qs=[IO.File]::ReadAllLines("$PSScriptRoot\turns.txt")
foreach($name in $Names){
$file="$PSScriptRoot\$name.gguf"
if(!(Test-Path $file)){Write-Output "Unavailable $file";continue}
$label="$name-$Layers";$limit=if($Bounded){"-ctxcp 1"}else{""}
$free=(Get-CimInstance Win32_OperatingSystem).FreePhysicalMemory*1024
if($free -lt ((Get-Item $file).Length+1500MB)){Write-Output "headroom $label $free";continue}
$key=[guid]::NewGuid().ToString('N')
$template=if($name -eq "m5"){"--chat-template chatml"}else{""}
$port=Get-Random -Minimum 20000 -Maximum 42000
$base="http://127.0.0.1:$port"
$headers=@{Authorization="Bearer $key"}
$watch=[Diagnostics.Stopwatch]::StartNew()
$p=Start-Process "$PSScriptRoot\runtime\llama-server.exe" -WindowStyle Hidden -PassThru -ArgumentList "-m `"$file`" --host 127.0.0.1 --port $port --api-key $key --offline --no-webui --jinja $template --reasoning off -c 4096 -np 1 -ngl $Layers -t 6 -b 256 -ub 128 -cram 0 $limit" -RedirectStandardError "$PSScriptRoot\$label.err" -RedirectStandardOutput "$PSScriptRoot\$label.out"
try{
do{Start-Sleep -Milliseconds 350;if($p.HasExited -or $watch.Elapsed.TotalSeconds -gt 120){throw "load failed $label"};try{$ready=(Invoke-RestMethod "$base/health" -Headers $headers -TimeoutSec 2).status -eq 'ok'}catch{$ready=$false}}until($ready)
$load=$watch.ElapsedMilliseconds
foreach($n in $Lengths){
$log="$PSScriptRoot\$label-$n.jsonl"
if(Test-Path $log){Write-Output "already exists $log";continue}
$msgs=@(@{role='system';content='You are Axiom, a local AI companion in WinXotic Genesis. Be warm, playful, specific and candid. Use wit when it fits. Be gentle when serious. Never claim human experiences or invent memories. Prioritize the latest user correction. Answer in one or two short spoken sentences under 30 words. No markdown.'})
for($idx=0;$idx -lt $n;$idx++){
if($Bounded -and (Get-CimInstance Win32_OperatingSystem).FreePhysicalMemory -lt 1400000){throw 'insufficient physical headroom'}
$msgs+=@{role='user';content=$qs[$idx]}
$payload=@{messages=$msgs;max_tokens=64;temperature=0.65;seed=4200+$idx;top_p=0.9;cache_prompt=$true;stream=$false}
if($name -eq "m5"){$payload.stop=@("<|im_end|>","<|im_start|>")}
$body=$payload|ConvertTo-Json -Depth 6 -Compress
$p.Refresh();$cpu=$p.TotalProcessorTime.TotalSeconds;$watch.Restart()
$r=Invoke-RestMethod "$base/v1/chat/completions" -Method Post -ContentType 'application/json; charset=utf-8' -Body ([Text.Encoding]::UTF8.GetBytes($body)) -Headers $headers -TimeoutSec 100
$ms=$watch.ElapsedMilliseconds;$p.Refresh()
$answer=$r.choices[0].message.content
[ordered]@{turn=$idx+1;q=$qs[$idx];a=$answer;ms=$ms;load=$load;cores=[math]::Round(($p.TotalProcessorTime.TotalSeconds-$cpu)*1000/$ms,2);ws=[int]($p.WorkingSet64/1MB);tokens=$r.usage.completion_tokens;finish=$r.choices[0].finish_reason;tps=$r.timings.predicted_per_second;promptMs=$r.timings.prompt_ms}|ConvertTo-Json -Compress|Add-Content $log -Encoding UTF8
if(!$answer){throw 'empty output'}
$msgs+=@{role='assistant';content=$answer}
}
Write-Output "completed $label $n"
}
}catch{Write-Output "$label $_"}finally{if(!$p.HasExited){$p.Kill();$p.WaitForExit()}}
}
