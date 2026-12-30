param([Parameter(Mandatory)][string]$AssemblyPath)
$ErrorActionPreference='Stop'
Add-Type -AssemblyName System.Windows.Forms
$path=Resolve-Path $AssemblyPath
foreach($name in 'NAudio.Core','NAudio.Wasapi','NAudio.WinMM','NAudio'){
    [void][Reflection.Assembly]::LoadFrom((Join-Path (Split-Path $path) "$name.dll"))
}
$asm=[Reflection.Assembly]::LoadFrom($path)
$flags=[Reflection.BindingFlags]'Static,NonPublic'
$form=$asm.GetType('GHelper.SettingsForm',$true)
$mm=[NAudio.CoreAudioApi.MMDeviceEnumerator]::new()
function Get-AudioSnapshot {
    foreach($flow in 'Capture','Render'){
        foreach($role in 'Console','Multimedia','Communications'){
            $d=$mm.GetDefaultAudioEndpoint($flow,$role)
            try { $d.ID } finally { $d.Dispose() }
        }
    }
    foreach($file in 'wx_mic_device','wx_mix_0','wx_filter_heavy'){
        $f=Join-Path $env:LOCALAPPDATA "WinXotic Mixer/$file.json"
        if(Test-Path $f){(Get-FileHash -LiteralPath $f).Hash}
    }
}
try {
    $before=Get-AudioSnapshot
    $inputs=$asm.GetType('GHelper.Intelligence.MicrophoneCapture',$true).GetMethod('Inputs',$flags).Invoke($null,$null)
    foreach($mic in $inputs){
        $d=$mm.GetDevice($mic.Id)
        try{
            if($form.GetMethod('CallAudio',$flags).Invoke($null,@($d)) -or !$form.GetMethod('IsMic',$flags).Invoke($null,@($d))){throw 'Unsafe Axiom input'}
        }finally{$d.Dispose()}
    }
    "Axiom eligible physical inputs: $($inputs.Count)"
    $selected=$form.GetMethod('ResolveMic',$flags).Invoke($null,@($mm,''))
    $d=$mm.GetDevice($selected)
    try{
        if($form.GetMethod('CallAudio',$flags).Invoke($null,@($d))){throw 'Call capture selected'}
        "Mixer automatic input: $($d.FriendlyName)"
    }finally{$d.Dispose()}
    $listener=$asm.GetType('GHelper.Intelligence.SpeechService',$true).GetMethod('PersonalOutput',$flags).Invoke($null,$null)
    try{
        if($listener.DataFlow -ne 'Render' -or $listener.FriendlyName -match 'WinXotic|Voicemeeter|VB-Audio|CABLE Input'){throw 'Virtual output selected'}
        "Axiom physical output: $($listener.FriendlyName)"
        $level=$listener.AudioEndpointVolume.MasterVolumeLevelScalar
        $mute=$listener.AudioEndpointVolume.Mute
        $out=[NAudio.Wave.WasapiOut]::new($listener,'Shared',$true,80)
        try{
            $wave=[NAudio.Wave.WaveFormat]::new(16000,16,1)
            $silence=[NAudio.Wave.BufferedWaveProvider]::new($wave)
            $silence.ReadFully=$true
            $out.Init($silence)
            $out.Play()
            Start-Sleep -Milliseconds 350
            if($out.GetPosition() -le 0){throw 'Silent shared stream did not advance'}
            $out.Stop()
        }finally{$out.Dispose()}
        if($level -ne $listener.AudioEndpointVolume.MasterVolumeLevelScalar -or $mute -ne $listener.AudioEndpointVolume.Mute){throw 'Listener changed'}
    }finally{$listener.Dispose()}
    if(Compare-Object $before (Get-AudioSnapshot)){throw 'Defaults or mixer preferences changed'}
    'PASS silent Axiom playback, Windows defaults, endpoint volume, mute and mixer profile isolation'
}finally{$mm.Dispose()}
