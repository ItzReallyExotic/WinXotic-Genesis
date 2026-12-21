[CmdletBinding()]
param([string[]]$Names=@('q4','m0','q1','m6','m1','m5','m7','m8'),[switch]$LlamaTermsAccepted,[switch]$VerifyOnly)
$ErrorActionPreference='Stop'
$root=Join-Path $env:LOCALAPPDATA 'WinXotic-Companion-Evaluation'
$catalog=Get-Content "$PSScriptRoot\catalog.json" -Raw | ConvertFrom-Json
if($Names -contains 'm3' -and !$LlamaTermsAccepted){throw 'Llama 3.2 terms require owner acceptance'}
foreach($id in $Names){if($id -notin $catalog.name){throw "Unknown candidate $id"}}
if($VerifyOnly){$catalog | Select-Object name,license,arch;return}
New-Item -ItemType Directory -Force $root|Out-Null
$session=Join-Path $root ([DateTime]::UtcNow.ToString('yyyyMMdd-HHmmss'))
New-Item -ItemType Directory $session|Out-Null
foreach($file in 'bench.ps1','restart.ps1','turns.txt','review.ps1'){Copy-Item "$PSScriptRoot\$file" $session}
function Get-VerifiedFile($url,$hash,$path){
 if(!(Test-Path $path)){
    curl.exe -fLsS --retry 2 -C - $url -o "$path.partial"
    if($LASTEXITCODE -or (Get-FileHash "$path.partial").Hash -ne $hash){throw "Transfer failed for $path"}
    Rename-Item "$path.partial" (Split-Path $path -Leaf)
 }elseif((Get-FileHash $path).Hash -ne $hash){throw "Hash mismatch for $path"}
}
Get-VerifiedFile 'https://github.com/ggml-org/llama.cpp/releases/download/b13559/llama-b13559-bin-win-vulkan-x64.zip' '4d21c498e36e6ae685ad5a42deffb3b1824957e4fce7b522069fa341ee137031' "$root\b13559.zip"
New-Item -ItemType Directory "$session\runtime"|Out-Null
tar.exe -xf "$root\b13559.zip" -C "$session\runtime"
if($LASTEXITCODE){throw 'Runtime extraction failed'}
Get-CimInstance Win32_Processor | Select-Object Name | Out-File "$session\hardware.txt"
Get-CimInstance Win32_VideoController | Select-Object Name,DriverVersion | Out-File "$session\hardware.txt" -Append
Get-CimInstance Win32_OperatingSystem | Select-Object TotalVisibleMemorySize,FreePhysicalMemory | Out-File "$session\hardware.txt" -Append
& "$session\runtime\llama-server.exe" --list-devices

foreach($id in $Names){
 Write-Host "Downloading or checking $id"
 $entry=$catalog|Where-Object name -eq $id
 Get-VerifiedFile $entry.url $entry.hash "$root\$id.gguf"
 New-Item -ItemType HardLink -Path "$session\$id.gguf" -Target "$root\$id.gguf"|Out-Null
 Write-Host "Testing $id"
 & "$session\bench.ps1" -Names $id -Bounded:($id -in @("m1","m5"))
 if((Get-Content "$session\$id-99-50.jsonl" -ErrorAction SilentlyContinue).Count -eq 50){& "$session\restart.ps1" -Names $id; & "$session\restart.ps1" -Names $id -Structured}

}
& "$session\review.ps1"
Write-Output "Results $session"
