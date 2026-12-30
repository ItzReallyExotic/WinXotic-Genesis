param([Parameter(Mandatory)][string]$AssemblyPath)
$ErrorActionPreference='Stop'
Add-Type -AssemblyName System.Windows.Forms
$asm=[Reflection.Assembly]::LoadFrom((Resolve-Path $AssemblyPath))
$form=$asm.GetType('GHelper.SettingsForm',$true)
$flags=[Reflection.BindingFlags]'NonPublic,Static'
$g=$form.GetMethod('GainFor',$flags)
$s=[Activator]::CreateInstance($form.GetNestedType('MixSnapshot','NonPublic'),$true)
$scope=$form.GetNestedType('MixDesk','NonPublic').GetMethod('Scope',$flags)
$write=$form.GetNestedType('MixDesk','NonPublic').GetMethod('WritePair',$flags)
$count=0
foreach($name in 'Mic','System','Chat','Music','Browser','Game','Aux','Alerts'){
    foreach($linked in $true,$false){
        foreach($right in $true,$false){
            $pair=[Activator]::CreateInstance($form.GetNestedType('MixSnapshot','NonPublic'),$true)
            if(!$linked){[void]$pair.Unlinked.Add($name)}
            $pair.MicSends=3
            $pair.Routes["$name.0"]=$true
            $pair.Routes["$name.1"]=$true
            $pair.Draft[$name]=.25
            $pair.Draft["$name.aud"]=.75
            $personal=$write.Invoke($null,@($pair,$name,$right,[single]0.375))
            $mix=$g.Invoke($null,@($pair,$name,$true))
            $leftGain=if(!$right){.375}elseif($linked){0}else{.25}
            $rightGain=if($right){.375}elseif($linked){.875}else{.75}
            if($personal -ne ($linked -or !$right) -or $mix.Live -ne $rightGain -or $mix.Personal -ne $leftGain){
                throw "Bad pair $name linked=$linked right=$right"
            }
            $count++
        }
    }
}
"PASS $count linked and independent fader cases"
$toggle=$form.GetNestedType('MixDesk','NonPublic').GetMethod('TogglePair',$flags)
foreach($sign in 1,-1){
    $pair=[Activator]::CreateInstance($form.GetNestedType('MixSnapshot','NonPublic'),$true)
    [void]$pair.Unlinked.Add('Music')
    $left=[single](.5-$sign*.125)
    $right=[single](.5+$sign*.125)
    $pair.Draft['Music']=$left
    $pair.Draft['Music.aud']=$right
    $toggle.Invoke($null,@($pair,'Music',$left))
    if($pair.Draft['Music'] -ne $left -or $pair.Draft['Music.aud'] -ne $right){throw 'Link moved a fader'}
    foreach($moveRight in $true,$false){
        foreach($v in 0,1,.5,.125,.875,.5){
            [void]$write.Invoke($null,@($pair,'Music',$moveRight,[single]$v))
            $p=if($moveRight){[Math]::Clamp([double]($v-$sign*.25),0.0,1.0)}else{$v}
            $a=if($moveRight){$v}else{[Math]::Clamp([double]($v+$sign*.25),0.0,1.0)}
            if($pair.Draft['Music'] -ne $p -or $pair.Draft['Music.aud'] -ne $a -or $pair.LinkOffsets['Music'] -ne $sign*.25){throw 'Clipped pair lost its offset'}
            $options=[System.Text.Json.JsonSerializerOptions]::Default
            $json=[System.Text.Json.JsonSerializer]::Serialize($pair,$pair.GetType(),$options)
            if(!$form.GetMethod('ValidMixerProfile',$flags).Invoke($null,@($json))){throw 'Profile rejected signed offset'}
            $pair=[System.Text.Json.JsonSerializer]::Deserialize($json,$pair.GetType(),$options)
        }
    }
    $toggle.Invoke($null,@($pair,'Music',$pair.Draft['Music']))
    if(!$pair.Unlinked.Contains('Music') -or $pair.LinkOffsets.ContainsKey('Music')){throw 'Stale offset after unlink'}
    [void]$write.Invoke($null,@($pair,'Music',$true,[single]0.5))
    [void]$write.Invoke($null,@($pair,'Music',$false,[single]0.5))
    $toggle.Invoke($null,@($pair,'Music',[single]0.5))
    if($pair.LinkOffsets['Music'] -ne 0){throw 'Re-link failed'}
}
'PASS 24 signed offset, clamp, reversal and reload checks plus unlink and re-link'
$s.Draft['Game']=.25
$s.Draft['Game.aud']=.8
$s.Draft['Audience']=.5
$props='Personal','Live','Chat','Vod','Vod2','Vod3'
$count=0
foreach($bits in 0..63){
foreach($row in 0..5){$s.Routes["Game.$row"]=[bool]($bits -band (1 -shl $row))}
foreach($mode in -1..4){
$mask=if($mode -eq -1){0}else{$scope.Invoke($null,@([int]$mode))}
if($mask -ne @(0,63,1,2,4,56)[$mode+1]){throw "bad mask $mode"}
$s.MutedBuses['Game']=$mask
$r=$g.Invoke($null,@($s,'Game',$true))
foreach($j in 0..5){
$expected=if(($bits -band (-bnot $mask)) -band (1 -shl $j)){@(.25,.4,.8,.8,.8,.8)[$j]}else{0}
if([Math]::Abs($expected-$r.($props[$j])) -gt .0001){throw "Mismatch $bits $mode $j $r"};$count++
}
}}
$s.MutedBuses.Clear()
$s.Preview=$true
if([Math]::Abs($g.Invoke($null,@($s,'Game',$true)).Personal-.4) -gt .0001){throw "preview"}
if($g.Invoke($null,@($s,'Game',$false)).Personal -ne 0){throw 'Duplicate direct sound'}
"PASS $count route and mute assertions, preview, direct path"
$s.Preview=$false
foreach($row in 1..5){$s.Routes["Mic.$row"]=$true}
foreach($armed in 0..31){
    $s.MicSends=$armed -shl 1
    $r=$g.Invoke($null,@($s,'Mic',$false))
    foreach($row in 1..5){
        $send=$r.($props[$row])
        if(($send -gt 0) -ne [bool]($s.MicSends -band (1 -shl $row))){throw "Mic $row $armed"}
    }
}
if([System.Text.Json.JsonSerializer]::Serialize($s,$s.GetType(),[System.Text.Json.JsonSerializerOptions]::Default) -match 'MicSends'){throw 'Live mic consent should not persist'}
"PASS 160 Mic Relay send checks, saved microphone privacy"
foreach($channel in 'Mic','System','Game'){
    foreach($armed in 0,2,62){
        $s.MicSends=$armed
        foreach($row in 0..5){$s.Routes["$channel.$row"]=$true}
        foreach($mask in 0,1,2,4,56,63){
            $s.MutedBuses[$channel]=$mask
            $s.Preview=$false
            $personal=$g.Invoke($null,@($s,$channel,($channel -ne 'Mic')))
            $s.Preview=$true
            $preview=$g.Invoke($null,@($s,$channel,($channel -ne 'Mic')))
            if($preview.Personal -ne $personal.Live){throw "Monitor mismatch $channel $mask"}
            foreach($bus in $props[1..5]){
                if($preview.$bus -ne $personal.$bus){throw "Monitor changed $bus"}
            }
            if($s.MicSends -ne $armed){throw "Monitor changed mic authorization"}
        }
    }
}
"PASS 54 listening switch scenarios · Audience, Chat, VOD and mic authorization unchanged"

# A saved app that ignores endpoint policy remains part of the aggregate
# System loopback. Dormant rules must protect even the first packet.
$safe=$form.GetMethod('SharedSystemGain',$flags)
$sessionsType=$form.GetNestedType('SystemSessions','NonPublic')
$observed=[Activator]::CreateInstance($sessionsType,$true)
$active=$sessionsType.GetField('Active','NonPublic,Instance').GetValue($observed)
$s=[Activator]::CreateInstance($form.GetNestedType('MixSnapshot','NonPublic'),$true)
foreach($row in 0..5){$s.Routes["System.$row"]=$true}
$s.Rules['PLAYER.EXE']='Music'
if($safe.Invoke($null,@($s,$null)).Live -ne 0){throw 'Unsafe before first scan'}
if($safe.Invoke($null,@($s,$observed)).Live -ne 0){throw 'Dormant rule leaked first packet'}
$active.Add(10,[ValueTuple[string,string]]::new('app:port:player','PLAYER.EXE'))
$checks=0
foreach($bits in 0..31){
    foreach($row in 1..5){$s.Routes["Music.$row"]=[bool]($bits -band (1 -shl ($row-1)))}
    foreach($mask in 0,2,4,56,63){
        $s.MutedBuses['Music']=$mask
        $result=$safe.Invoke($null,@($s,$observed))
        foreach($row in 1..5){
            $expected=[bool]((($bits -shl 1) -band (-bnot $mask)) -band (1 -shl $row))
            if(($result.($props[$row]) -gt 0) -ne $expected){throw "Shared System leak $row $bits $mask"}
            $checks++
        }
        if($result.Personal -ne .5){throw 'Shared System blocked local playback'}
    }
}
$s.MutedBuses.Clear()
$s.Rules['WEB.EXE']='Browser'
$active.Add(11,[ValueTuple[string,string]]::new('app:port:web','WEB.EXE'))
$s.Routes['Browser.2']=$true
$s.Preview=$true
$result=$safe.Invoke($null,@($s,$observed))
if($result.Live -ne 0 -or $result.Personal -ne 0 -or $result.Chat -ne .5){throw 'Two conflicts or preview leak'}
$active.Remove(11)|Out-Null
if($safe.Invoke($null,@($s,$observed)).Live -ne 0){throw 'Shared output exposed before restart'}
$s.Rules.Remove('WEB.EXE')|Out-Null
if($safe.Invoke($null,@($s,$observed)).Live -ne .5){throw 'System did not recover after exclusion removed'}
$s.Draft['Music.aud']=0
if($safe.Invoke($null,@($s,$observed)).Live -ne 0){throw 'Zero-gain exclusion ignored'}
$s.Rules.Clear()
$s.Groups['app:port:player']='Music'
if($safe.Invoke($null,@($s,$observed)).Live -ne 0){throw 'Legacy assignment ignored'}
$active.Clear()
$sessionsType.GetField('Incomplete','NonPublic,Instance').SetValue($observed,$true)
if($safe.Invoke($null,@($s,$observed)).Chat -ne 0){throw 'Unverified session allowed'}
"PASS $checks shared System send combinations, preview, incomplete scan, dormant rules and recovery"
