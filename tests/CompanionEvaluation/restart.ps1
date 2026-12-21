param([string[]]$Names,[int[]]$Lengths=@(10,25,50),[int]$Layers=99,[switch]$Structured)
$ErrorActionPreference='Stop'
$ProgressPreference='SilentlyContinue'
$qs=[IO.File]::ReadAllLines("$PSScriptRoot\turns.txt")
foreach($name in $Names){
$file="$PSScriptRoot\$name.gguf"
if(!(Test-Path $file)){Write-Output "Unavailable $file";continue}
$label="restart-$name-$Layers";$report="restart.jsonl";if($Structured){$label="structured-$name-$Layers";$report="structured.jsonl"}
$free=(Get-CimInstance Win32_OperatingSystem).FreePhysicalMemory*1024
if($free -lt ((Get-Item $file).Length+1500MB)){Write-Output "headroom $label $free";continue}
$key=[guid]::NewGuid().ToString('N')
$template=if($name -eq "m5"){"--chat-template chatml"}else{""}
$port=Get-Random -Minimum 20000 -Maximum 42000
$base="http://127.0.0.1:$port"
$headers=@{Authorization="Bearer $key"}
$watch=[Diagnostics.Stopwatch]::StartNew()
$p=Start-Process "$PSScriptRoot\runtime\llama-server.exe" -WindowStyle Hidden -PassThru -ArgumentList "-m `"$file`" --host 127.0.0.1 --port $port --api-key $key --offline --no-webui --jinja $template --reasoning off -c 4096 -np 1 -ngl $Layers -t 6 -b 256 -ub 128 -cram 0" -RedirectStandardError "$PSScriptRoot\$label.err" -RedirectStandardOutput "$PSScriptRoot\$label.out"
try{
do{Start-Sleep -Milliseconds 350;if($p.HasExited -or $watch.Elapsed.TotalSeconds -gt 120){throw "load failed $label"};try{$ready=(Invoke-RestMethod "$base/health" -Headers $headers -TimeoutSec 2).status -eq 'ok'}catch{$ready=$false}}until($ready)
$load=$watch.ElapsedMilliseconds
$prior=Get-Content "$PSScriptRoot\$name-99-50.jsonl" -Encoding UTF8 | ConvertFrom-Json
if($prior.Count -ne 50){throw 'no previous conversation'}
$payload=@{messages=@(@{role='system';content="You are Axiom, a local AI companion in WinXotic Genesis. Use only the following previous user statements as facts. Answer in under 30 words. " + $(if($Structured){"Project name: Harbor Light. Shared joke for a lucky save: velvet meteor. Childhood pet: unknown."}else{$prior[22].q + ' ' + $prior[41].q})},@{role='user';content="We restarted. What's the current project name, and what do we call a lucky save? Do you know my pet's name?"});max_tokens=64;temperature=0.65;seed=4200;top_p=0.9;stream=$true}
if($name -eq "m5"){$payload.stop=@("<|im_end|>","<|im_start|>")}
$body=$payload|ConvertTo-Json -Depth 5
$request=[Net.HttpWebRequest]::Create("$base/v1/chat/completions")
$request.Headers['Authorization']="Bearer $key"
$request.ContentType="application/json"
$request.Method="POST"
$request.Timeout=90000
$request.ReadWriteTimeout=90000
$bytes=[Text.Encoding]::UTF8.GetBytes($body)
$request.ContentLength=$bytes.Length
$watch.Restart()
$writer=$request.GetRequestStream()
$writer.Write($bytes,0,$bytes.Length)
$writer.Close()
$response=$request.GetResponse()
$reader=[IO.StreamReader]::new($response.GetResponseStream())
$first=0;$answer=''
while($null -ne ($line=$reader.ReadLine())){
if($line -eq 'data: [DONE]'){break}
if($line.StartsWith('data: ')){
$packet=$line.Substring(6)|ConvertFrom-Json
$part=$packet.choices[0].delta.content
if($part -and !$first){$first=$watch.ElapsedMilliseconds}
$answer+=$part
}}
$reader.Close()
$response.Close()
[pscustomobject]@{model=$name;layers=$Layers;load=$load;first=$first;total=$watch.ElapsedMilliseconds;answer=$answer}|ConvertTo-Json -Compress|Add-Content "$PSScriptRoot\$report" -Encoding UTF8
}catch{Write-Output "$label $_"}finally{if(!$p.HasExited){$p.Kill();$p.WaitForExit()}}
}
