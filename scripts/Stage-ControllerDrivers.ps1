param([Parameter(Mandatory)][string]$Payload)
$ErrorActionPreference='Stop'
$stage=(New-Item -ItemType Directory -Force -Path (Join-Path $Payload 'ControllerSetup')).FullName
$cache=$env:WINXOTIC_CONTROLLER_CACHE
if(!$cache){
    $review=Join-Path $PSScriptRoot '..\..\controller-review'
    if(Test-Path -LiteralPath $review -PathType Container){$cache=$review}
}
$drivers=@(
    @{
        Repo='ViGEmBus'; Tag='v1.22.0'; Name='ViGEmBus_1.22.0_x64_x86_arm64.exe'
        Hash='89220A7865076B342892F98865F3499FB7C4CFD673159E89D352C360FD014C6A'
    }
    @{
        Repo='HidHide'; Tag='v1.5.230.0'; Name='HidHide_1.5.230_x64.exe'
        Hash='F4BBBCB82E6258641B887C74BC81C4C5F66E4AA811808DFC304347687B7605F6'
    }
)
foreach($driver in $drivers){
    $name=$driver.Name
    $target=Join-Path $stage $name
    if($cache){
        Copy-Item -LiteralPath (Join-Path $cache $name) -Destination $target -Force
    }else{
        $url="https://github.com/nefarius/$($driver.Repo)/releases/download/$($driver.Tag)/$name"
        Invoke-WebRequest -Uri $url -OutFile $target -TimeoutSec 180
    }
    if((Get-FileHash -LiteralPath $target -Algorithm SHA256).Hash -ne $driver.Hash){
        throw "Controller package SHA-256 mismatch: $name"
    }
    $sig=Get-AuthenticodeSignature -LiteralPath $target
    if($sig.Status -ne 'Valid' -or $sig.SignerCertificate.Subject -notmatch '^CN=Nefarius Software Solutions e\.U\.,' -or
       $sig.SignerCertificate.Thumbprint -ne '1F431092EC96A80B41AB5317F53AC02EA6F9B89B'){
        throw "Controller package publisher mismatch: $name"
    }
    $license="$($driver.Repo)-LICENSE.txt"
    Copy-Item -LiteralPath "$PSScriptRoot\..\installer\$license" -Destination (Join-Path $stage $license) -Force
}
