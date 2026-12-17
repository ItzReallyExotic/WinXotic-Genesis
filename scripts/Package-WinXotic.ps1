param(
    [Parameter(Mandatory)][string]$Payload,
    [Parameter(Mandatory)][string]$Output,
    [Parameter(Mandatory)][string]$InnoCompiler,
    [switch]$Production
)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$payload = (Resolve-Path -LiteralPath $Payload).Path
$output = (New-Item -ItemType Directory -Path $Output -Force).FullName
$exe = Get-Item -LiteralPath (Join-Path $payload 'WinXoticGenesis.exe')
$version = $exe.VersionInfo.ProductVersion
if ($version -notmatch '^[0-9]+\.[0-9]+\.[0-9]+(?:-[A-Za-z0-9.-]+)?$') { throw 'Invalid executable version metadata.' }
$setup = Join-Path $output "WinXotic-Genesis-Setup-v$version.exe"
$portable = Join-Path $output "WinXotic-Genesis-Portable-v$version.zip"
if ((Test-Path $setup) -or (Test-Path $portable)) { throw 'Choose an output directory without previous packages for this version.' }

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
$tar = Join-Path $env:SystemRoot 'System32\tar.exe'
& $tar -a -cf $portable -C $payload .
if ($LASTEXITCODE -ne 0 -or !(Test-Path $portable)) { throw 'Portable packaging failed.' }
if ($Production) {
    git -C $root diff --exit-code HEAD
    if ($LASTEXITCODE -ne 0) { throw 'Production source has tracked changes. Package a clean commit.' }
    $source = Join-Path $output "WinXotic-Genesis-v$version-source.zip"
    git -C $root archive --format=zip "--prefix=WinXotic-Genesis-v$version/" "--output=$source" HEAD
    if ($LASTEXITCODE -ne 0) { throw 'Source archive failed.' }
    $checksums = foreach ($asset in @($setup,$portable,$source)) {
        $hash = (Get-FileHash -Algorithm SHA256 -LiteralPath $asset).Hash.ToLowerInvariant()
        "$hash  $(Split-Path -Leaf $asset)"
    }
    $checksums | Set-Content -Encoding ascii (Join-Path $output "SHA256SUMS.txt")
}
