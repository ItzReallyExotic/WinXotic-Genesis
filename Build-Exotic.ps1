param(
    [string]$AdlxSdkRoot,
    [string]$NativeGenerator,
    [string]$PublishOutput,
    [string]$PublisherSubject,
    [string]$PublisherIssuer,
    [switch]$ManagedValidationOnly
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$adlx = Join-Path $root 'third_party\ADLX'
if ($AdlxSdkRoot) {
    $adlx = (Resolve-Path -LiteralPath $AdlxSdkRoot).Path
}
$cmake = Get-Command cmake -ErrorAction SilentlyContinue
$git = Get-Command git -ErrorAction SilentlyContinue
$dotnet = Get-Command dotnet -ErrorAction SilentlyContinue

if ($ManagedValidationOnly) {
    if ($PublishOutput -or $PublisherIssuer -or $PublisherSubject -or $AdlxSdkRoot -or $NativeGenerator) {
        throw 'Managed validation cannot publish or configure the native bridge.'
    }
    if (-not $dotnet) { throw '.NET 10 SDK is required.' }
    # Compile managed sources against a previous restore without producing a deployable app.
    $project = Join-Path $root 'app\GHelper.csproj'
    dotnet build $project --no-restore -c Release -p:Platform=x64 -p:UseAppHost=false --output (Join-Path $root 'app\bin\managed-validation')
    if ($LASTEXITCODE -ne 0) { throw 'Managed validation failed.' }
    Write-Host 'Managed validation only. No native bridge, launch or release checks.'
    return
}

if (-not $cmake) { throw 'CMake is required. Install CMake and the Visual Studio C++ desktop build tools, then run this script again.' }
if (-not $git) { throw 'Git for Windows is required to retrieve AMD ADLX. Install Git for Windows, then run this script again.' }
if (-not $dotnet) { throw '.NET SDK is required. Install the .NET 10 SDK, then run this script again.' }

$sdks = dotnet --list-sdks
if (-not ($sdks | Select-String '^10\.')) { throw '.NET 10 SDK was not found. Install the .NET 10 SDK, then run this script again.' }

if (-not (Test-Path (Join-Path $adlx 'SDK\Include\ADLX.h'))) {
    if ($AdlxSdkRoot -or (Test-Path -LiteralPath $adlx)) {
        throw "The ADLX SDK header was not found under $adlx. Specify a complete SDK checkout with -AdlxSdkRoot."
    }
    $thirdParty = Split-Path -Parent $adlx
    New-Item -ItemType Directory -Force -Path $thirdParty | Out-Null
    git clone --depth 1 --branch v2.0 https://github.com/GPUOpen-LibrariesAndSDKs/ADLX.git $adlx
    if ($LASTEXITCODE -ne 0) { throw 'Could not download AMD ADLX SDK.' }
}

# AMD ADLX v2.0, 1ca2dd42f1df8cbd045489b7a20013a07692a446. Check exported SDKs too.
& "$root/scripts/Verify-Adlx.ps1" -Root $adlx
$nativeBuild = Join-Path $root 'native\build'
$configure = @('-A', 'x64', '-S', (Join-Path $root 'native\ExoticAdlxBridge'), '-B', $nativeBuild, "-DADLX_SDK_ROOT=$adlx")
if ($NativeGenerator) { $configure += @('-G', $NativeGenerator) }
cmake @configure
if ($LASTEXITCODE -ne 0) { throw 'CMake configuration failed. Check that the Visual Studio C++ build tools are installed.' }
cmake --build $nativeBuild --config Release
if ($LASTEXITCODE -ne 0) { throw 'The AMD ADLX bridge did not compile.' }

$project = Join-Path $root 'app\GHelper.csproj'
dotnet build $project -c Release -p:Platform=x64
if ($LASTEXITCODE -ne 0) { throw 'WinXotic did not compile.' }

$bridge = Join-Path $nativeBuild 'Release\ExoticAdlxBridge.dll'
if (-not (Test-Path $bridge)) { throw "The bridge DLL was not produced at $bridge" }

$output = dotnet msbuild $project -nologo -p:Configuration=Release -p:Platform=x64 -getProperty:TargetDir
if ($LASTEXITCODE -ne 0 -or -not $output) { throw 'Could not locate the managed build output.' }
$exe = Join-Path $output 'WinXoticGenesis.exe'
if (-not (Test-Path -LiteralPath $exe -PathType Leaf)) { throw "Build succeeded but WinXoticGenesis.exe was not found at $exe." }
Copy-Item $bridge (Join-Path $output 'ExoticAdlxBridge.dll') -Force
Write-Host "Build complete. Launch: $exe" -ForegroundColor Green

if ($PublishOutput) {
    $publishOptions = @()
    if ($PublisherSubject -or $PublisherIssuer) {
        if (!$PublisherSubject -or !$PublisherIssuer) { throw 'Specify both update publisher identity fields.' }
        # Use environment-backed MSBuild properties to keep certificate DN punctuation intact.
        $env:WinXoticPublisherSubject = $PublisherSubject
        $env:WinXoticPublisherIssuer = $PublisherIssuer
    }
    dotnet publish $project -c Release -r win-x64 --self-contained true -p:Platform=x64 --output $PublishOutput
    if ($LASTEXITCODE -ne 0) { throw 'WinXotic publish failed.' }
    Copy-Item $bridge,(Join-Path $root 'LICENSE'),(Join-Path $root 'NOTICE.md'),(Join-Path $root 'README.md') -Destination $PublishOutput -Force
}