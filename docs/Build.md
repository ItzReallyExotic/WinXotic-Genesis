# Build on Windows x64

Use the .NET 10 SDK, Visual Studio C++ desktop tools, Git, CMake and Inno Setup 6. Build the native bridge with the AMD ADLX SDK. See Build-Exotic.ps1 for its directory and generator checks.

```powershell
./Build-Exotic.ps1 -AdlxSdkRoot C:\SDK\ADLX -PublishOutput "$PWD\build\payload"
./mixer/Build.ps1 -Dist "$PWD\build\Mixer"
```

Before packaging Genesis, supply the three model files checked by scripts/Package-WinXotic.ps1 in the published Intelligence/Assets directory. Use the models identified by app/Intelligence/ModelProvisioner.cs and check the pinned digests. Do not stage personal configuration, credentials or downloaded game media.

```powershell
./scripts/Package-WinXotic.ps1 -Payload "$PWD\build\payload" -Output "$PWD\build\release" -InnoCompiler "$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe"
```

The setup scripts check the driver package hashes. The standalone mixer uses the shared implementation from app. For device checks use tests/MixerBuses with --devices on an idle configured machine. Use separate local recording tracks to verify audio delivery.
