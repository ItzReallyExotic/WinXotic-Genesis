param([Parameter(Mandatory)][string]$Dll,[string]$Dotnet='dotnet')
$ErrorActionPreference='Stop'
$dllPath=(Resolve-Path -LiteralPath $Dll).Path
if([IO.Path]::GetFileName($dllPath) -ne 'WinXoticGenesis.dll'){throw 'Select a published Genesis test DLL.'}
$sdk=(Get-Command $Dotnet -CommandType Application).Source
$temp=New-Item -ItemType Directory -Path (Join-Path ([IO.Path]::GetTempPath()) ('Genesis-check-'+[guid]::NewGuid()))
Push-Location $temp.FullName
try {
    foreach($project in 'Tones','Probe','Fader','Monitor','Meters','Perf','Media'){
        & $sdk build "$PSScriptRoot/$project" -c Release --disable-build-servers -o "$temp/$project"
        if($LASTEXITCODE){throw "Build failed for $project"}
        $file=Get-ChildItem "$temp/$project" -Filter "$project.dll"
        if($project -eq 'Probe'){
            & $sdk $file.FullName $dllPath --mic
            if($LASTEXITCODE){throw 'Microphone check failed'}
        }
        if($project -eq 'Monitor'){ & $sdk $file.FullName $dllPath --stress } elseif($project -eq 'Meters'){ & $sdk $file.FullName $dllPath --system-check --extended } else { & $sdk $file.FullName $dllPath }
        if($LASTEXITCODE -or ($project -eq 'Tones' -and !(Test-Path 'cinema.mp4'))){throw "Check failed for $project"}
    }
} finally {
    Pop-Location
    Write-Host "Generated fixtures and harness builds are in $temp"
}
