param([string]$Root=$PSScriptRoot)
$ErrorActionPreference='Stop'
foreach($file in Get-ChildItem $Root -Filter '*-50.jsonl'){
$prefix=$file.Name.Replace('-50.jsonl','')
$set=@(foreach($n in 10,25,50){Get-Content "$Root\$prefix-$n.jsonl" -Encoding UTF8|ConvertFrom-Json})
if($set.Count -ne 85){continue}
$t=@($set | Select-Object -Last 50)
$times=@($set.ms|Sort-Object)
$med=$times[42]
$tokens=($set.tokens|Measure-Object -Sum).Sum
$duration=($set.ms|Measure-Object -Sum).Sum
$ms=($t.ms|Measure-Object -Average).Average
$mem=($set.ws|Measure-Object -Maximum).Maximum
$cores=($set.cores|Measure-Object -Average).Average
$ts=($set.tps|Measure-Object -Average).Average
$callback=@{4='pocket comet';8='lantern reef';10='lantern reef';14='pocket comet';20='heal';24='harbor light';25='timer|timed|time limit';31='harbor light';41='pocket comet';43='velvet meteor';44='velvet meteor';49='(?s)(?=.*harbor light)(?=.*velvet meteor)';50='(?s)(?=.*axiom)(?=.*winxotic)'}
$c=@($t|Where-Object {$callback.ContainsKey([int]$_.turn) -and $_.a -match $callback[[int]$_.turn]}).Count
$eff=[math]::Round(7*[math]::Min(1.0,1200.0/$med)+3*[math]::Min(1.0,2500000000/(Get-Item "$Root\$($prefix.Split('-')[0]).gguf").Length),1)
[pscustomobject]@{model=$prefix;median=$med;p95=$times[80];load=$set[0].load;workingMiB=$mem;cpu=[math]::Round($cores,2);tps=[math]::Round($ts,1);eff=$eff;context=$c;clipped=@($set|Where-Object finish -eq 'length').Count}
}
