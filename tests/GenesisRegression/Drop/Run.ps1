param([string]$Dotnet="dotnet")
$ErrorActionPreference='Stop'
Set-Location $PSScriptRoot


$env:DOTNET_GENERATE_ASPNET_CERTIFICATE='false'
[System.Diagnostics.Process]::GetCurrentProcess().PriorityClass='BelowNormal'
$source=(Get-Content ../../../app/Settings.Cinema.cs -Raw).Replace("`r","")
function Get-SpanText([string]$start,[string]$stop){
    $a=$source.IndexOf($start,[StringComparison]::Ordinal)
    if($a -lt 0){throw "Missing start $start"}
    $b=$source.IndexOf($stop,$a,[StringComparison]::Ordinal)
    if($b -lt $a){throw "Missing end $stop"}
    $source.Substring($a,$b-$a)
}
$code=Get-Content Template.txt -Raw
$code=$code.Replace('/*POLICY*/',(Get-SpanText 'internal static class CinemaDrop' 'public partial class SettingsForm'))
$code=$code.Replace('/*FORMS*/',(Get-SpanText 'void QueueDrop' 'void LoadFile'))
$code=$code.Replace('/*WPF*/',(Get-SpanText "bool accepted=false;`n                void OverMovie" 'media.MouseLeftButtonDown'))
$code=$code.Replace('/*CHOOSE*/',(Get-SpanText 'void ChooseMovie()' 'stop.Click +='))
$code | Set-Content Generated.cs
& $Dotnet build Drop.csproj -c Release --disable-build-servers -m:1 > build.log
if($LASTEXITCODE){Get-Content build.log -Tail 18;throw 'compile'}
& $Dotnet bin/Release/net10.0-windows/Drop.dll 2>&1|Tee-Object -FilePath results.log
if($LASTEXITCODE){throw 'tests'}
