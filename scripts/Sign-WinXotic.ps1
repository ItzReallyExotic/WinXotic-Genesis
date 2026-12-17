param(
    [Parameter(Mandatory)][ValidateSet('Sign', 'Verify')][string]$Mode,
    [Parameter(Mandatory)][string]$Path
)
$ErrorActionPreference = 'Stop'
$target = (Resolve-Path -LiteralPath $Path).Path
$signTool = $env:WINXOTIC_SIGNTOOL
if (!$signTool) {
    $signTool = (Get-ChildItem "${env:ProgramFiles(x86)}\Windows Kits\10\bin\*\x64\signtool.exe" -ErrorAction SilentlyContinue |
        Sort-Object { [version]$_.Directory.Parent.Name } -Descending | Select-Object -First 1).FullName
}
if (!$signTool -or !(Test-Path -LiteralPath $signTool)) { throw 'Install Windows SDK SignTool or set WINXOTIC_SIGNTOOL.' }
if ([string]::IsNullOrWhiteSpace($env:WINXOTIC_PUBLISHER_SUBJECT) -or [string]::IsNullOrWhiteSpace($env:WINXOTIC_PUBLISHER_ISSUER)) {
    throw 'Signing requires the approved certificate subject and issuer.'
}
if ($Mode -eq 'Sign') {
    $existing = Get-AuthenticodeSignature -FilePath $target
    if ($existing.Status -eq 'NotSigned') {
        $timestamp = $env:WINXOTIC_TIMESTAMP_URL
        if (!$timestamp) { $timestamp = 'http://timestamp.acs.microsoft.com' }
        $options = @('sign','/fd','SHA256','/tr',$timestamp,'/td','SHA256')
        switch ($env:WINXOTIC_SIGNING_PROVIDER) {
            'Azure' {
                if (!$env:WINXOTIC_SIGNING_DLIB -or !$env:WINXOTIC_SIGNING_METADATA) { throw 'Azure Artifact Signing dlib and metadata file are required.' }
                $options += @('/dlib',$env:WINXOTIC_SIGNING_DLIB,'/dmdf',$env:WINXOTIC_SIGNING_METADATA)
            }
            'CertificateStore' {
                if ($env:WINXOTIC_SIGNING_THUMBPRINT -notmatch '^[A-Fa-f0-9]{40}$') { throw 'Set the Windows certificate store thumbprint.' }
                $options += @('/s','My','/sha1',$env:WINXOTIC_SIGNING_THUMBPRINT)
            }
            default { throw 'Configure a trusted signing provider: Azure or CertificateStore.' }
        }
        & $signTool @options $target
        if ($LASTEXITCODE -ne 0) { throw "SignTool signing failed for $target." }
    }
}
$sig = Get-AuthenticodeSignature -FilePath $target
if ($sig.Status -ne 'Valid' -or !$sig.TimeStamperCertificate -or
    $sig.SignerCertificate.Subject -cne $env:WINXOTIC_PUBLISHER_SUBJECT -or
    $sig.SignerCertificate.Issuer -cne $env:WINXOTIC_PUBLISHER_ISSUER) {
    throw "Unsigned, untrusted, untimestamped or unexpected publisher: $target ($($sig.Status))."
}
& $signTool verify /pa /all /tw /v $target
if ($LASTEXITCODE -ne 0) { throw "SignTool verification failed for $target." }
