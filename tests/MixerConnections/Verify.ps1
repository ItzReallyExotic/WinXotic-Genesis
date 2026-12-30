param([Parameter(Mandatory)][string]$AssemblyPath)
$ErrorActionPreference='Stop'
$asm=[Reflection.Assembly]::LoadFrom((Resolve-Path $AssemblyPath))
$flags=[Reflection.BindingFlags]'NonPublic,Static'
$inventory=$asm.GetType('GHelper.MixerInventory',$true)
$match=$inventory.GetMethod('Matches',$flags)
foreach ($name in 'BEACN','Wave Link','Voicemeeter','GoXLR','RØDECaster') {
    if (!$match.Invoke($null,@("Speakers ($($name.ToUpperInvariant()))",[string[]]@($name)))) { throw $name }
}
if ($match.Invoke($null,@('Speakers (Realtek)',[string[]]@('BEACN','Wave Link')))) { throw 'False device match' }
$scan=$inventory.GetMethod('Scan',$flags)
$list=[Activator]::CreateInstance($scan.GetParameters()[0].ParameterType)
$lines=$scan.Invoke($null,(,$list))
$lines
foreach ($device in $list) {
    if ($device.Name -match 'WinXotic|Voicemeeter|VB-Audio|CABLE Input') {throw 'Internal route exposed'}
    if (!$device.Id -or $device.Volume -lt 0 -or $device.Volume -gt 100) {throw 'Invalid endpoint'}
}
$probe=$asm.GetType('GHelper.WaveLinkBridge',$true).GetMethod('ProbeAsync',$flags)
$token=[Threading.CancellationToken]::new($true)
$task=$probe.Invoke($null,@($token))
if (!$task.IsCanceled) {throw 'Discovery ignored cancellation'}
"PASS recognition, exclusions, cancellation and $($list.Count) external playback outputs"
