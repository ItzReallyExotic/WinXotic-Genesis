param([Parameter(Mandatory)][string]$AssemblyPath)
$ErrorActionPreference='Stop'
Add-Type -AssemblyName System.Windows.Forms
$asm=[Reflection.Assembly]::LoadFrom((Resolve-Path $AssemblyPath))
$type=$asm.GetType('GHelper.MidiBridge',$true)
$flags=[Reflection.BindingFlags]'NonPublic,Instance'
$recv=$type.GetMethod('Receive',$flags)
$eventType=$recv.GetParameters()[1].ParameterType
$queue=$type.GetNestedType('CommandQueue','NonPublic')
$owner=[Windows.Forms.Control]::new()
$null=$owner.Handle
$owner.Enabled=$false # modal settings owner, no actual MIDI or user devices
$results=[Collections.Generic.List[string]]::new()
function New-TestBridge {
    $instance=[Runtime.CompilerServices.RuntimeHelpers]::GetUninitializedObject($type)
    $type.GetField('queue',$flags).SetValue($instance,[Activator]::CreateInstance($queue,$true))
    $type.GetField('owner',$flags).SetValue($instance,$owner)
    $type.GetField('dispatch',$flags).SetValue($instance,[Action[string,int]]{param($command,$value)$results.Add("$command/$value")})
    return $instance
}
function Send-TestMidi($bridge,$msg){$recv.Invoke($bridge,@($null,$msg))}
function New-TestMessage($status,$key,$val){
    [Activator]::CreateInstance($eventType,@([int]($status+256*$key+65536*$val),[int]0))
}
try{
    $up=New-TestMessage 176 16 1
    $down=New-TestMessage 176 16 127
    $ch=New-TestMessage 176 17 1
    $page=New-TestMessage 144 37 127
    $submix=New-TestMessage 144 38 127
    $selected=New-TestMessage 144 39 127
    $mute=New-TestMessage 144 40 127
    $b=New-TestBridge
    foreach($item in @($up,$up,$ch,$up,$submix,$down,$page,$selected,$mute)){
        Send-TestMidi $b $item
    }
    [Windows.Forms.Application]::DoEvents()
    if(($results -join ',') -ne 'gain/2,channel/1,gain/1,submix/0,gain/-1,page/1,channelmute/0,mute/0'){throw "order: $results"}
    foreach($size in 50,250,1000){
        $results.Clear()
        $expected=[Collections.Generic.List[string]]::new()
        for($i=0;$i -lt 10000;$i++){
            $msg=if($i%97 -eq 1){$expected.Add("channel/1");$ch}
            elseif($i%97 -eq 2){$expected.Add("submix/0");$submix}
            elseif($i%97 -eq 3){$expected.Add("channelmute/0");$selected}
            elseif($i%97 -eq 4){$expected.Add("mute/0");$mute}
            elseif($i%97 -eq 5){$expected.Add("page/1");$page}
            elseif($i%2){$up}else{$down}
            Send-TestMidi $b $msg
            if(($i+1)%$size -eq 0){[Windows.Forms.Application]::DoEvents()}
        }
        $got=$results.Where({!$_.StartsWith("gain/")})
        if(($got -join ',') -ne ($expected -join ',')){throw "dropped transition, batch $size"}
        "PASS 10,000 MIDI callbacks in batches of $size, $($got.Count) ordered transitions"
    }
    $results.Clear()
    for($i=0;$i -lt 2000;$i++){Send-TestMidi $b $ch}
    Send-TestMidi $b $mute
    [Windows.Forms.Application]::DoEvents()
    if(($results -join ',') -ne 'overflow/0'){throw 'failed to latch overflow'}
    $results.Clear()
    $b=New-TestBridge
    Send-TestMidi $b $mute
    $type.GetField('closed',$flags).SetValue($b,$true)
    $new=New-TestBridge
    Send-TestMidi $new $up
    [Windows.Forms.Application]::DoEvents()
    if(($results -join ',') -ne 'gain/1'){throw 'stale mute crossed reconnect'}
    'PASS queue overflow and stale dispatch isolation'
}finally{$owner.Dispose()}
