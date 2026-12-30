param([Parameter(Mandatory)][string]$Root)
$ErrorActionPreference='Stop'
$sdk=(Resolve-Path -LiteralPath (Join-Path $Root 'SDK')).Path
$expected=@{}
foreach($row in Get-Content -LiteralPath "$PSScriptRoot/ADLX.sha256"){
    $hash,$relative=$row -split '  ',2
    $expected.Add($relative,$hash)
}
$sha=[Security.Cryptography.SHA256]::Create()
try{
    foreach($file in Get-ChildItem -LiteralPath $sdk -File -Recurse -Force){
        $key=$file.FullName.Substring($sdk.Length+1).Replace('\','/')
        $text=[IO.File]::ReadAllText($file.FullName,[Text.UTF8Encoding]::new($false,$true)).Replace("`r`n","`n")
        $digest=[BitConverter]::ToString($sha.ComputeHash([Text.Encoding]::UTF8.GetBytes($text))).Replace('-','')
        if($expected[$key] -ne $digest){throw "Unreviewed ADLX input $key"}
        $expected.Remove($key)
    }
    if($expected.Count){throw "Missing ADLX inputs $($expected.Keys -join ', ')"}
}finally{$sha.Dispose()}
