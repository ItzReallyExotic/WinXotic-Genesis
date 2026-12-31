param([Parameter(Mandatory)][string]$Payload)
$ErrorActionPreference='Stop'
$stage=(New-Item -Type Directory -Force -Path (Join-Path $Payload 'AudioSetup')).FullName
$packages=@{
    'VBCABLE_Driver_Pack46.zip'='BC44E8974191A5A2427D6C979E2DAB08DBB09925F3F435DFA2F0BA3E45B6EB90'
}
foreach($name in $packages.Keys){
    $destination=Join-Path $stage $name
    if ($env:WINXOTIC_AUDIO_CACHE) {
        Copy-Item -LiteralPath (Join-Path $env:WINXOTIC_AUDIO_CACHE $name) -Destination $destination -Force
    } else {
        Invoke-WebRequest -Uri "https://download.vb-audio.com/Download_CABLE/$name" -OutFile $destination -TimeoutSec 180
    }
    if ((Get-FileHash -LiteralPath $destination).Hash -ne $packages[$name]) {throw "Unverified VB-Audio archive: $name"}
}
# Always package the user guide, never the repository's owner handoff.
Copy-Item "$PSScriptRoot/../installer/Genesis-README.md" "$Payload/README.md" -Force
Copy-Item "$PSScriptRoot/../mixer/Readme.txt" "$stage/Audio guide.txt" -Force

# Microsoft permits redistribution under the Visual Studio license. Use the
# original x64 package from the licensed build tools or a verified offline cache.
$vcName='vc_redist.x64.exe'
$vcHash='9C02C9ED120F671B900E6B9471D890E3B2414117A7E53F4AE2E855466FA2B7C9'
$sources=@(
    if($env:WINXOTIC_AUDIO_CACHE){Join-Path $env:WINXOTIC_AUDIO_CACHE $vcName}
    if($env:VCToolsRedistDir){Join-Path $env:VCToolsRedistDir $vcName}
    foreach($base in @(${env:ProgramFiles(x86)},$env:ProgramFiles)){
        if($base){
            Get-ChildItem -Path "$base/Microsoft Visual Studio/18/*/VC/Redist/MSVC/14.52.37025/$vcName" -File -ErrorAction SilentlyContinue |
                Select-Object -ExpandProperty FullName
        }
    }
)
$vcSource=$sources | Where-Object { (Test-Path -LiteralPath $_ -PathType Leaf) -and (Get-FileHash -LiteralPath $_).Hash -eq $vcHash } | Select-Object -First 1
if(!$vcSource){throw 'Supply the original Microsoft x64 VC++ 14.52.37029.0 package in WINXOTIC_AUDIO_CACHE or install Visual Studio 18 Build Tools 14.52.37025.'}
$vcTarget=Join-Path $stage $vcName
Copy-Item -LiteralPath $vcSource -Destination $vcTarget -Force
$signature=Get-AuthenticodeSignature -LiteralPath $vcTarget
if($signature.Status -ne 'Valid' -or $signature.SignerCertificate.Subject -notmatch '^CN=Microsoft Corporation,' -or (Get-FileHash -LiteralPath $vcTarget).Hash -ne $vcHash){
    throw 'Microsoft Visual C++ redistributable signature or package hash mismatch.'
}
