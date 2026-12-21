$ErrorActionPreference = 'Stop'
Push-Location $PSScriptRoot
try {
    $vc = "${env:ProgramFiles(x86)}\Microsoft Visual Studio\18\BuildTools\VC\Auxiliary\Build\vcvars64.bat"
    if (!(Test-Path $vc)) { throw 'Requires Visual Studio 18 x64 Build Tools' }
    New-Item -ItemType Directory -Force obj | Out-Null
    cmd.exe /d /c "call `"$vc`" >nul && cl /nologo /LD fixture.cpp /Foobj\fixture.obj /Feobj\fixture.dll"
    if ($LASTEXITCODE) { throw 'Fixture compilation failed' }
    dotnet restore --source ./obj -p:NuGetAudit=false
    if ($LASTEXITCODE) { throw 'Offline restore failed' }
    dotnet run -c Release --no-restore -- obj/fixture.dll
    exit $LASTEXITCODE
} finally { Pop-Location }
