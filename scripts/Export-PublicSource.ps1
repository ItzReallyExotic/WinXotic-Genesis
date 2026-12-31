# Only reviewed blobs, from one commit. Never stage a copy of the private tree.
param([Parameter(Mandatory)][string]$Destination,[Parameter(Mandatory)][string]$Version)
$ErrorActionPreference='Stop'
$root=Split-Path -Parent $PSScriptRoot
if ($Version -notmatch '^\d+\.\d+\.\d+(?:-[A-Za-z0-9.-]+)?$') { throw 'Invalid source version.' }
if (Test-Path -LiteralPath $Destination) { throw 'Source archive already exists.' }
git -C $root diff --quiet HEAD --
if ($LASTEXITCODE) { throw 'Source packaging requires a clean tracked tree.' }
$commit=git -C $root rev-parse --verify HEAD
if ($LASTEXITCODE) { throw 'No source commit.' }
$inputs=@('.gitattributes','.gitignore','Build-Exotic.ps1','LICENSE','NOTICE.md','SUPPORT.md','app','community-themes','crowdin.yml','docs/Build.md','docs/README.md','docs/Verification.md','docs/images','docs/winxotic-banner.jpg','installer','mixer','native','scripts','tests','upstream-components.json')
$lock='PublicSource.lock'
$listing=@(git -C $root -c core.quotePath=false ls-tree -r $commit -- @inputs)
if ($LASTEXITCODE) { throw 'Cannot inventory release inputs.' }
$reviewed=@(git -C $root show "${commit}:$lock")
if ($LASTEXITCODE -or !$listing.Count -or ($listing -join "`n") -cne ($reviewed -join "`n")) {
    throw 'Source inputs changed. Review the public file list and blob IDs before updating PublicSource.lock.'
}
$listing+=@(git -C $root ls-tree $commit -- $lock)
if ($LASTEXITCODE) { throw 'Missing release inventory.' }
$expected=[Collections.Generic.Dictionary[string,string]]::new([StringComparer]::Ordinal)
$names=[Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
foreach ($line in $listing) {
    if ($line -cnotmatch '^100(?:644|755) blob ([0-9a-f]{40})\t([^\x00-\x1f\\:"]+)$') { throw 'Non-regular or ambiguous source entry.' }
    $path=$Matches[2]
    $id=$Matches[1]
    if (!$names.Add($path) -or $path -match '(^|/)(\.\.?|\.git(hub)?|\.env.*|\.ssh|\.aws|\.vs|bin|obj|profiles?\.json|config\.json.*|memory\..*|history\..*|routines\.json|voicecache|trailers|AGENTS\.md|HANDOFF\.md|TRACKER\.md)(/|$)|\.(pfx|p12|pem|key|log|dmp|bak|mp4|wav|webm|axmem|axiom|part|user)$') {
        throw "Unsafe source path: $path"
    }
    $expected.Add($path,$id)
}
$expected.Add('README.md',$expected['installer/Genesis-README.md'])
$prefix="WinXotic-Genesis-v$Version/"
$tmp="$Destination.$([guid]::NewGuid().ToString('N')).tmp"
try {
    git -C $root -c core.autocrlf=false archive --format=zip "--prefix=$prefix" "--output=$tmp" $commit -- @inputs $lock
    if ($LASTEXITCODE) { throw 'Source archive failed.' }
    $zip=[IO.Compression.ZipFile]::Open($tmp,'Update')
    try {
        $guide=$zip.GetEntry($prefix+'installer/Genesis-README.md')
        $readme=$zip.CreateEntry($prefix+'README.md')
        $readme.LastWriteTime=$guide.LastWriteTime
        $from=$guide.Open()
        try { $to=$readme.Open(); try { $from.CopyTo($to) } finally { $to.Dispose() } } finally { $from.Dispose() }
    } finally { $zip.Dispose() }

    # Recompute Git blob identities from decompressed bytes, including the public guide alias.
    $zip=[IO.Compression.ZipFile]::OpenRead($tmp)
    try {
        foreach ($entry in $zip.Entries) {
            if (!$entry.FullName.StartsWith($prefix,[StringComparison]::Ordinal)) { throw 'Unexpected source prefix.' }
            $path=$entry.FullName.Substring($prefix.Length)
            if (!$entry.Name) {
                if ($entry.Length -or ($path -and !$names.Where({$_.StartsWith($path,[StringComparison]::Ordinal)},'First').Count)) { throw 'Unexpected directory.' }
                continue
            }
            if (!$expected.ContainsKey($path)) { throw "Unexpected or duplicate file: $path" }
            $hash=[Security.Cryptography.IncrementalHash]::CreateHash([Security.Cryptography.HashAlgorithmName]::SHA1)
            $stream=$entry.Open()
            try {
                $hash.AppendData([Text.Encoding]::ASCII.GetBytes("blob $($entry.Length)`0"))
                $buffer=[byte[]]::new(65536)
                while (($n=$stream.Read($buffer,0,$buffer.Length)) -gt 0) { $hash.AppendData($buffer,0,$n) }
                if ([Convert]::ToHexString($hash.GetHashAndReset()) -ne $expected[$path]) { throw "Source bytes changed: $path" }
            } finally { $stream.Dispose(); $hash.Dispose() }
            [void]$expected.Remove($path)
        }
        if ($expected.Count) { throw "Missing $($expected.Count) approved files." }
    } finally { $zip.Dispose() }
    [IO.File]::Move($tmp,$Destination)
    Write-Host "Verified $($listing.Count+1) files from $commit"
} finally { if ([IO.File]::Exists($tmp)) { [IO.File]::Delete($tmp) } }
