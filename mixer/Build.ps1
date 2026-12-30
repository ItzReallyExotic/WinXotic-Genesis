param([Parameter(Mandatory)][string]$Dist)
$ErrorActionPreference='Stop'
$folder=(New-Item -ItemType Directory -Force $Dist).FullName
$payload=Join-Path $folder 'app'
dotnet publish "$PSScriptRoot/WinXoticMixer.csproj" -c Release -r win-x64 --self-contained true -o $payload -p:NuGetAudit=false "-p:BaseOutputPath=$folder/build/"
if($LASTEXITCODE){throw 'Publish failed'}
& "$PSScriptRoot/../scripts/Stage-MixerAudio.ps1" -Payload $payload
$iscc=Join-Path $env:LOCALAPPDATA 'Programs/Inno Setup 6/ISCC.exe'
if(!(Test-Path $iscc)){$iscc=(Get-Command ISCC.exe).Source}
& $iscc /Qp "/DDist=$folder" "/DPayload=$payload" "$PSScriptRoot/Setup.iss"
if($LASTEXITCODE){throw 'Installer failed'}
$setup=Get-Item "$folder/WinXotic-Mixer-Setup-1.0.0-x64.exe"
"$((Get-FileHash $setup).Hash)  $($setup.Name)"|Set-Content "$folder/SHA256SUMS.txt" -Encoding ascii