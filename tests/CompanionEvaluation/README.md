# Companion evaluation

Windows PowerShell on a supported x64 machine. This separate test rig uses the local GPU and never launches or changes WinXotic. Allow at least 40 GB free for a full run. Run while plugged in with other GPU workloads closed. Each model is cached under %LOCALAPPDATA%\WinXotic-Companion-Evaluation. Results go into a new timestamped folder. No production secrets or chat logs are needed.

```powershell
.\Run.ps1 -VerifyOnly
.\Run.ps1 -Names q4,m0,q1,m6,m1,m5,m7,m8,m3 -LlamaTermsAccepted
```

VerifyOnly lists catalog entries. Use the Llama switch only after accepting Meta's license for this evaluation. Skip m3 and omit the switch otherwise. Check every result file for the expected row count. The runner records a failed load or insufficient headroom and proceeds to the next candidate. Inspect *.err for runtime warnings. review.ps1 covers latency and context. Read transcripts before assigning qualitative scores. Do not install the benchmark server in the product.

The Ally trial used a private workspace, cached models and the same test protocol. See docs/AXIOM-COMPETITION.md. Exact invocation groups from the repository follow. Temporary process IDs in the observation log do not apply to future runs.

```powershell
$bk="$env:LOCALAPPDATA\GenesisRollback-2cd80d1\master-20261220-nav"
$d="$bk\competition"
git status -sb
git bundle verify "$bk\alpha3\source-alpha3.bundle"
git branch checkpoint/axiom-690cd2e HEAD
git rev-parse checkpoint/axiom-690cd2e
Get-Content "$bk\alpha3\packages\SHA256SUMS.txt" | ForEach-Object { $h,$f=$_ -split '  ';if((Get-FileHash "$bk\alpha3\packages\$f").Hash -ne $h){throw $f} }
& "$d\runtime\llama-server.exe" --list-devices
& "$d\bench2.ps1" -Names q4,m0,q1,m6,m1,m5 -Lengths 10,25,50
& "$d\bench2.ps1" -Names m7,m8 -Lengths 10,25,50
& "$d\restart.ps1" -Names q4,m0,q1,m6,m1,m5,m7,m8
& "$d\restart.ps1" -Names q4,m0 -Layers 0
& "$d\bench2.ps1" -Names m3
& "$d\restart.ps1" -Names m3
& "$d\review.ps1"
```

The first attempt using Get-Content for prompts attached PowerShell properties to the JSON content. The server rejected it before generation. Reran using File.ReadAllLines. Two interrupted transfers resumed with curl.exe -C - and were checksum verified before use. The portable scripts use the same prompt, model parameters, seed and turn limits with all paths under an isolated per-run directory.

Additional private workspace invocations after the first pass

```powershell
& "$d\bounded.ps1" -Names m1
& "$d\bounded.ps1" -Names m5
& "$d\helcyon.ps1" -Names m5
& "$d\resume.ps1" -Names m5 -Lengths 50
& "$d\helcyonRestart.ps1" -Names m5
& "$d\helcyonStructured.ps1" -Names m5
& "$d\labeled.ps1" -Names q4,m0,q1,m6,m7,m8,m3,m1,m5
dotnet build "$d\turnonly\Probe.csproj" -c Release -p:NuGetAudit=false --source "$HOME\.nuget\packages"
foreach($name in 'm0','m7','m1'){ & "$d\turnonly\bin\Release\net10.0\Probe.exe" "$d\$name.gguf" gemma }
```

Run.ps1 now applies the single checkpoint limit to 12B candidates and uses the ChatML override and explicit stops for m5. The historical 5120-token resume was separate. Reproduction at 4096 can fail for that model. The native executable without the gemma argument tests automatic template selection.
