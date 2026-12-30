param([Parameter(Mandatory)][string]$AssemblyPath)
$ErrorActionPreference='Stop'
$assembly=[Reflection.Assembly]::LoadFrom((Resolve-Path $AssemblyPath))
$t=$assembly.GetType('GHelper.MixerProfileStore',$true)
$flags=[Reflection.BindingFlags]'NonPublic,Public,Instance'
$dir=New-Item -ItemType Directory -Path (Join-Path ([IO.Path]::GetTempPath()) ([guid]::NewGuid().ToString()))
function New-MixStore { [Activator]::CreateInstance($t,$flags,$null,@($dir.FullName),$null) }
function Read-MixData($store){$t.GetMethod('Read',$flags).Invoke($store,@('wx_mix_0','null'))}
function Write-MixData($store,[string]$value,$baseline){if($null -ne $baseline){$baseline=[string]$baseline};$t.GetMethod('Write',$flags).Invoke($store,@('wx_mix_0',$value,$baseline))}
try {
    foreach($choice in '1','0','1'){
        $t.GetMethod('Write',$flags).Invoke((New-MixStore),@('wx_filter_heavy',$choice,$null))
        if($t.GetMethod('Read',$flags).Invoke((New-MixStore),@('wx_filter_heavy','missing')) -ne $choice){throw 'Filter was not restored'}
    }
    'PASS Heavy, Light and Heavy across independent store instances'
    $desktop=New-MixStore
    $hub=New-MixStore
    $base='{"Routes":{"Mic.1":true,"Game.1":false},"Draft":{"Game":0.5},"StripOrder":["Game","Mic"]}'
    Write-MixData $desktop $base $null
    $old=Read-MixData $hub
    if($old -ne $base){throw 'Hub read failed'}
    Write-MixData $desktop ($base.Replace('false','true')) $base
    Write-MixData $hub ($old.Replace('0.5','0.7')) $old
    $live=Read-MixData (New-MixStore)
    $state=$live|ConvertFrom-Json -AsHashtable
    if(!$state.Routes['Game.1'] -or $state.Draft.Game -ne 0.7 -or $state.StripOrder[0] -ne 'Game'){throw 'Concurrent change lost'}
    foreach($n in 1..32){
        $next=$live|ConvertFrom-Json -AsHashtable
        $next.Routes["Game.$($n%6)"]=[bool]($n%2)
        $json=$next|ConvertTo-Json -Depth 8 -Compress
        Write-MixData $desktop $json $live
        $live=Read-MixData $hub
        if($live -ne $json){throw 'Desktop to Hub mismatch'}
        $next.Draft.Game=$n/100
        $json=$next|ConvertTo-Json -Depth 8 -Compress
        Write-MixData $hub $json $live
        $live=Read-MixData $desktop
        if($live -ne $json){throw 'Hub to Desktop mismatch'}
    }
    # A hidden owner consumes only persisted matrix changes. The local mic
    # authorization cannot be widened, even if a newer profile enables a bus.
    $form=$assembly.GetType('GHelper.SettingsForm',$true)
    $model=$form.GetNestedType('MixSnapshot','NonPublic')
    $static=[Reflection.BindingFlags]'NonPublic,Static'
    $current=[Activator]::CreateInstance($model,$true)
    $current.MicSends=6
    $current.Draft['Game']=.75
    $stale=[guid]::NewGuid()
    foreach($n in 1..32){
        $ticket=[guid]::NewGuid()
        $ackName=$form.GetMethod('AckName',$static).Invoke($null,@($ticket))
        $ack=[Threading.EventWaitHandle]::new($false,[Threading.EventResetMode]::ManualReset,$ackName)
        try {
            $next=$live|ConvertFrom-Json -AsHashtable
            $next['MuteRevision']=$ticket
            $next['MutedBuses']=@{Mic=63;Game=2*($n%2)}
            $next.Routes['Mic.2']=$false
            $next.Routes['Mic.3']=$true
            $json=$next|ConvertTo-Json -Depth 8 -Compress
            Write-MixData $desktop $json $live
            $live=Read-MixData $hub
            $newState=[Text.Json.JsonSerializer]::Deserialize([string]$live,$model,[Text.Json.JsonSerializerOptions]$null)
            $form.GetMethod('ApplyMuteRevision',$static).Invoke($null,@($current,$newState))
            if($current.MicSends -ne 2 -or $current.MutedBuses['Mic'] -ne 63 -or $current.MutedBuses['Game'] -ne 2*($n%2) -or $current.Draft['Game'] -ne .75){throw 'Unsafe remote mute transfer'}
            $form.GetMethod('ConfirmMute',$static).Invoke($null,@($stale))
            if($ack.WaitOne(0)){throw 'Stale acknowledgement'}
            $form.GetMethod('ConfirmMute',$static).Invoke($null,@($current.MuteRevision))
            if(!$ack.WaitOne(0)){throw 'No owner acknowledgement'}
            $stale=$ticket
        } finally {$ack.Dispose()}
    }
    'PASS 32 remote mute transfers with revocation and version-specific acknowledgements'
    [IO.File]::WriteAllText((Join-Path $dir.FullName 'wx_mix_0.json'),'{')
    $backup=Read-MixData (New-MixStore)
    if($backup -eq 'null'){throw 'Recovery failed'}
    Write-MixData $desktop $base $null
    foreach($damaged in 'null','{}','{"Routes":null}','{"Routes":{"Game.1":"bad"}}','{"Routes":{},"StripOrder":null}','{"Routes":{},"Draft":{"Mic":-1}}','{"Routes":{},"Extras":[null]}','{"Routes":{},"Modes":{"Mic":99}}','{"Routes":{},"MutedBuses":{"Mic":-1}}','{"Routes":{},"Labels":{"Game":null}}','{"Routes":{},"Symbols":{"Game":99999}}'){
        [IO.File]::WriteAllText((Join-Path $dir.FullName 'wx_mix_0.json'),$damaged)
        if((Read-MixData (New-MixStore)) -ne $backup){throw "Damaged backup or invalid schema accepted $damaged"}
    }
    if(Get-ChildItem $dir.FullName -Filter '*.tmp'){throw 'Orphan profile transaction'}
    'PASS 64 cross-view transfers, overlapping changes, restart and backup recovery'
} finally {
    foreach($name in 'wx_mix_0.json','wx_mix_0.json.bak','wx_filter_heavy.json','wx_filter_heavy.json.bak'){
        Remove-Item -LiteralPath (Join-Path $dir.FullName $name) -ErrorAction SilentlyContinue
    }
    [IO.Directory]::Delete($dir.FullName)
}
