param([Parameter(Mandatory)][string]$Directory)
$ErrorActionPreference='Stop'
$log=Get-Content (Join-Path $Directory 'frames-after.txt')
$readings=Import-Csv (Join-Path $Directory 'gpu-after.csv')
function Get-Statistic($items,$field,$kind) {
    $result=$items|Measure-Object -Property $field -Average -Maximum
    if ($null -ne $result.$kind){[Math]::Round($result.$kind,2)}
}
foreach($entry in $log) {
    if($entry -match '^BEGIN (.+) (\d\d:\d\d:\d\d\.\d+)$'){
        $scene=$Matches[1]
        $begin=[timespan]::Parse($Matches[2])
        $samples=@($readings|Where-Object {
            $time=[timespan]::Parse($_.at)
            $elapsed=($time-$begin).TotalSeconds
            if($elapsed -lt 0){$elapsed+=86400}
            $_.scene -eq $entry -and $elapsed -lt 50
        })
        if(!$samples.Count){throw "No readings for $scene"}
        $battery=@($samples|Where-Object {$_.online -eq 'False' -and [double]$_.mW -gt 0 -and [double]$_.mW -lt 4294967295})
        [pscustomobject]@{
            Scene=$scene
            Samples=$samples.Count
            MeanBusiestEnginePct=Get-Statistic $samples maxEngine Average
            PeakDedicatedMiB=Get-Statistic $samples dedicatedMiB Maximum
            PeakSharedMiB=Get-Statistic $samples sharedMiB Maximum
            BatterySamples=$battery.Count
            MeanSystemDischargeMW=if($battery.Count){Get-Statistic $battery mW Average}
        }
    }
}
