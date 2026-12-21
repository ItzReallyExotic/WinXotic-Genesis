# Standalone Windows PowerShell process. Never restore, launch WinXotic or invoke hardware APIs.
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
Set-Location (Split-Path -Parent $PSScriptRoot)
$scratch = Join-Path (Get-Location) 'app/obj/omega-offline'
$env:DOTNET_CLI_HOME = $scratch
$env:DOTNET_NOLOGO = '1'
$env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'
$env:DOTNET_SKIP_FIRST_TIME_EXPERIENCE = '1'
$env:DOTNET_CLI_WORKLOAD_UPDATE_NOTIFY_DISABLE = 'true'
$env:NUGET_CERT_REVOCATION_MODE = 'offline'
$env:NUGET_PACKAGES = Join-Path $scratch 'packages'
$suites = @(
    @('RomDiscovery', 25, ''),
    @('ScalingTarget', 12, ''),
    @('FullscreenRoute', 57, ''),
    @('Streaming', 47, ''),
    @('PowerControls', 23, ''),
    @('OfflineTrailers', 4, '--replay'),
    @('HudReadings', 21, '--check'),
    @('SaveSync', 24, ''),
    @('ZeroRegression', 27, '')
)
$total = 0
$name = 'prerequisites'
try {
    foreach ($suite in $suites) {
        $name, $expected, $option = $suite
        $parameters = @('run','--no-restore','-c','Release','--project',"tests/$name")
        if ($option) { $parameters += @('--', $option) }
        $output = @(dotnet @parameters 2>&1)
        $count = @($output -cmatch '^PASS ').Count
        if ($LASTEXITCODE -ne 0 -or $count -lt $expected -or ($output -cmatch '^FAIL ')) {
            Write-Output "FAIL $name checks=$count minimum=$expected"
            exit 1
        }
        $total += $count
        Write-Output "PASS $name checks=$count"
    }
    Write-Output "PASS WinXotic suites=$($suites.Count) checks=$total"
    exit 0
}
catch {
    Write-Output "FAIL $name execution error"
    exit 1
}
