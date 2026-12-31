[CmdletBinding(DefaultParameterSetName='Package')]
param(
    [Parameter(Mandatory,ParameterSetName='Package')][string]$Payload,
    [Parameter(Mandatory)][string]$Output,
    [Parameter(Mandatory,ParameterSetName='Package')][string]$InnoCompiler,
    [Parameter(ParameterSetName='Package')][switch]$Production,
    [Parameter(Mandatory,ParameterSetName='Source')][switch]$SourceOnly
)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
if ($SourceOnly -or $Production) {
    $version=([xml](Get-Content -LiteralPath "$root/app/GHelper.csproj" -Raw)).Project.PropertyGroup.Version
    $folder=(New-Item -ItemType Directory -Path $Output -Force).FullName
    $source=Join-Path $folder "WinXotic-Genesis-v$version-source.zip"
    if ($SourceOnly) {
        & "$PSScriptRoot/Export-PublicSource.ps1" -Destination $source -Version $version
        return
    }
    $sourceVersion=$version
}
$payload = (Resolve-Path -LiteralPath $Payload).Path
$output = (New-Item -ItemType Directory -Path $Output -Force).FullName
$exe = Get-Item -LiteralPath (Join-Path $payload 'WinXoticGenesis.exe')
$version = $exe.VersionInfo.ProductVersion
if ($version -notmatch '^[0-9]+\.[0-9]+\.[0-9]+(?:-[A-Za-z0-9.-]+)?$') { throw 'Invalid executable version metadata.' }
$setup = Join-Path $output "WinXotic-Genesis-Setup-v$version.exe"
$portable = Join-Path $output "WinXotic-Genesis-Portable-v$version.zip"
if ((Test-Path $setup) -or (Test-Path $portable)) { throw 'Choose an output directory without previous packages for this version.' }

# Reject local profiles, recordings, machine settings and generated caches before packaging.
if ($output.StartsWith($payload.TrimEnd('\')+'\',[StringComparison]::OrdinalIgnoreCase) -or $output -eq $payload) { throw 'Output must be outside the payload.' }
if ($Production) {
    if ($version -cne $sourceVersion) { throw 'Package and source versions differ.' }
    & "$PSScriptRoot/Export-PublicSource.ps1" -Destination $source -Version $version
}
& "$PSScriptRoot/Stage-MixerAudio.ps1" -Payload $payload
& "$PSScriptRoot/Stage-ControllerDrivers.ps1" -Payload $payload
$items = @(Get-ChildItem -LiteralPath $payload -Recurse -Force)
foreach ($item in $items) {
    if (($item.Attributes -band [IO.FileAttributes]::ReparsePoint) -or
        $item.Name -match '^(config\.json.*|profiles\.json|history\..*|memory\..*|routines\.json|\.env.*|Trailers|VoiceCache|\.git|log\.txt.*)$|\.(wav|mp4|webm|axmem|axiom|log|dmp|pfx|pem|key|part|bak)$') {
        throw "Private or unapproved file in payload: $($item.Name)"
    }
}
$assets=Join-Path $payload 'Intelligence\Assets'
$pins=@{
    'ggml-base.en.bin'='a03779c86df3323075f5e796cb2ce5029f00ec8869eee3fdfb897afe36c6d002'
    'ggml-small.en-q5_1.bin'='bfdff4894dcb76bbf647d56263ea2a96645423f1669176f4844a1bf8e478ad30'
    'kws\tokens.txt'='fd2ded4050a55d2b1578870ba8697d02371980217806b7558bd0a5cc60f3ba53'
    'kws\decoder-epoch-12-avg-2-chunk-16-left-64.int8.onnx'='e40ff43297abe815e8898494c17e71bba2152d9d40fa3eb803f75d0f7533329a'
    'kws\encoder-epoch-12-avg-2-chunk-16-left-64.int8.onnx'='1e721676515bcd42a186979733981213c66c80db680e1cc582dfedf3be76e678'
    'kws\joiner-epoch-12-avg-2-chunk-16-left-64.int8.onnx'='eae9da0c7e1e6c6a3f4cc42d167899c388f6c6701b94cb96320e4f55df79624c'
}
if(Test-Path "$assets\kokoro-fp16.onnx"){$pins['kokoro-fp16.onnx']='027a25b14aef7d3ae57fd09301ebefbec868e79d55213d07e4f3af442f5ba352'}
if(Test-Path "$assets\Qwen3-4B-Instruct-2507-Q4_K_M.gguf"){$pins['Qwen3-4B-Instruct-2507-Q4_K_M.gguf']='3605803b982cb64aead44f6c1b2ae36e3acdb41d8e46c8a94c6533bc4c67e597'}
foreach($name in $pins.Keys){
    if((Get-FileHash -LiteralPath (Join-Path $assets $name)).Hash -ne $pins[$name]){throw "Model mismatch: $name"}
}
foreach($name in 'voices\af_heart.npy','WinXoticGenesis.dll','ExoticAdlxBridge.dll','coreclr.dll','Intelligence\Assets\THIRD_PARTY_NOTICES.md'){
    if(!(Test-Path -LiteralPath (Join-Path $payload $name) -PathType Leaf)){throw "Missing component: $name"}
}
$options = @('/Q', "/DPayload=$payload", "/DOutput=$output")
if ($Production) {
    $sign = Join-Path $PSScriptRoot 'Sign-WinXotic.ps1'
    $known = @('WinXoticGenesis.exe','WinXoticGenesis.dll','ExoticAdlxBridge.dll')
    foreach ($name in $known) { if (!(Test-Path (Join-Path $payload $name))) { throw "Missing first-party artifact: $name" } }
    $firstParty = Get-ChildItem -LiteralPath $payload -Recurse -File | Where-Object {
        $_.Name -in $known -or ($_.Extension -in '.exe','.dll' -and $_.VersionInfo.ProductName -eq 'WinXotic Genesis')
    }
    foreach ($file in $firstParty) { & $sign Sign $file.FullName }
    # Inno calls the same signer for Installer, setup loader and uninstaller. Keep its cache build-local.
    $uninstall = (New-Item -ItemType Directory -Force (Join-Path $output 'signed-uninstaller')).FullName
    if (Get-ChildItem -LiteralPath $uninstall -Force) { throw 'Use a clean signed-uninstaller staging directory.' }
    $engine = (Get-Command pwsh -ErrorAction Stop).Source
    $options += '/DProductionSigning', "/DSignedUninstallerOutput=$uninstall",
        ('/SWinXotic=$q{0}$q -NoProfile -File $q{1}$q -Mode Sign -Path $f' -f $engine,$sign)
}
& $InnoCompiler @options (Join-Path $root 'installer/WinXotic-Genesis.iss')
if ($LASTEXITCODE -ne 0 -or !(Test-Path $setup)) { throw 'Installer compilation failed.' }
if ($Production) {
    & $sign Verify $setup
    $uninstallers = @(Get-ChildItem -LiteralPath $uninstall -Filter '*.exe' -File)
    if (!$uninstallers.Count) { throw 'Missing signed uninstaller.' }
    foreach ($file in $uninstallers) { & $sign Verify $file.FullName }
    foreach ($file in $firstParty) { & $sign Verify $file.FullName }
}
# Preserve Unicode filenames and ZIP64 support without copying the model tree.
$partial="$portable.$([guid]::NewGuid().ToString('N')).tmp"
try {
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    $archive=[IO.Compression.ZipFile]::Open($partial,[IO.Compression.ZipArchiveMode]::Create)
    try {
        foreach($item in $items){
            if($item.PSIsContainer){continue}
            $entry='WinXotic Genesis/'+$item.FullName.Substring($payload.TrimEnd('\').Length+1).Replace('\','/')
            [void][IO.Compression.ZipFileExtensions]::CreateEntryFromFile($archive,$item.FullName,$entry,[IO.Compression.CompressionLevel]::Fastest)
        }
    } finally { $archive.Dispose() }
    [IO.File]::Move($partial,$portable)
} finally { if([IO.File]::Exists($partial)){[IO.File]::Delete($partial)} }
if ($Production) {
    $checksums = foreach ($asset in @($setup,$portable,$source)) {
        $hash = (Get-FileHash -Algorithm SHA256 -LiteralPath $asset).Hash.ToLowerInvariant()
        "$hash  $(Split-Path -Leaf $asset)"
    }
    $checksums | Set-Content -Encoding ascii (Join-Path $output "SHA256SUMS.txt")
}
