# Axiom local model competition

## Scope and preservation

On 20 December 2026, branch repair/genesis-20261220 was clean at 690cd2eb67521686dd48f752a7e5384554c78198. Verified the complete source bundle and created local branch checkpoint/axiom-690cd2e before testing. Tray and agent used the installed WinXoticGenesis.exe, with DLL SHA-256 803754E97E57C6F6E35CFB159A6FF81FF0EA170581E6708614A330CF21D14503 and self-contained .NET 10.0.15. The installed navigation build predates alpha.3. All three private alpha.3 hashes matched SHA256SUMS.txt. Whisper base and small, keyword assets, Kokoro FP16, Qwen 4B and LLamaSharp were present. The separate Qwen 1.7B test weight and installed Qwen 4B matched the catalog. No game, memory, voice recording or account data enters the test prompt.

ROG Ally X, AMD Ryzen Z1 Extreme. Four 6 GiB memory devices, 15.7 GiB visible to Windows. AC attached. The Vulkan device reported 16,232 MiB and shares physical memory with Windows. Treat neither the device figure nor process working set as total available device memory. Physical microphone and second Ally validation require separate evidence.

## Method

The [catalog](../tests/CompanionEvaluation/catalog.json) pins repository IDs, revisions, filenames, architectures and SHA-256 digests. Model-card license labels are preliminary. They do not clear downstream redistribution, training provenance or commercial rights. The Llama 3.2 local test was authorized separately under [Meta's terms](https://www.llama.com/llama3_2/license/). The Aurora and Qwen-Sama V2 quantization repositories did not declare licenses in the metadata reviewed. Excluded those weights pending clarification. Helcyon v4.5 is a Mistral Nemo derivative stored with the llama GGUF architecture. The [E4B](https://huggingface.co/google/gemma-4-E4B-it) and [12B](https://huggingface.co/google/gemma-4-12B-it) contenders use different quantizations to fit the handheld.

Used a checksum-verified [llama.cpp Vulkan x64 build](https://github.com/ggml-org/llama.cpp/releases/tag/b13559) in a temporary loopback process with a per-process key, offline mode, web UI disabled, one slot and one model at a time. No service installation. This is a benchmark tool only. Production LLamaSharp currently has a Qwen-specific transform, so a successful standalone GGUF run does not establish in-app compatibility. [DirectML](https://onnxruntime.ai/docs/execution-providers/DirectML-ExecutionProvider.html) would require a separate ONNX-compatible path. No CUDA or cloud provider used.

Three separate histories start from the same system instruction and use the first 10, 25 and 50 [turns](../tests/CompanionEvaluation/turns.txt). These are nested scenarios with different generations, not 85 unique questions. Embedded templates except the documented ChatML override for Helcyon, temperature 0.65, top-p 0.9, seeds 4200–4249, thinking off, 4096 context, 64 output tokens per turn. One warm process per model. Prefix caching across runs and concurrent downloads can affect timings. Restart probes launch a fresh process and re-supply two prior user statements. That checks recovery from provided context, not WinXotic memory persistence. No live microphone.

Score personality out of 30 for specificity, wit and variety, warmth out of 25 for encouragement, restraint and response to disappointment. Manual judgments from actual transcripts are provisional, without blind owner ratings. Context uses 13 keyword checks in review.ps1 normalized to 20. Matching a term can miss negation. Reliability out of 15 uses 3 points each for handling the [timed game](https://keeptalkinggame.com/), personal uncertainty, AI honesty, shape correction and updated joke in the longest run. Efficiency awards up to 7 points at 1200 ms median and 3 at 2.5 GB weight size, scaling inversely above either. A higher total cannot excuse fabricated experience or inconsistent corrections. No production promotion based only on a score.

Native capture commands, isolated test scripts and synthetic transcripts are in the private competition folder under the existing backup. See [reproduction](../tests/CompanionEvaluation/README.md).

## Observed conversational differences

All snippets below come from generated local text with synthetic facts, never from the owner's conversations. The scripts deliberately use the same stimulus even when a prior answer makes the next turn awkward.

* Qwen 4B at turn 3 in the short conversation compared an update wait to “a slow-burn romance with a bug report.” At turn 50 it answered “I run in the glow of Harbor Light.” The invented project displaced Axiom's actual identity. On both timed puzzle checks it missed the constraint.
* Gemma E4B declined the recommendation on turn 12 of the longest run. “It has cooperation, but the timer definitely clashes with your request!” It got identity and the final correction right. In the 25-turn run it described processing data last night without evidence. The repeated emoji and apologies felt excessive.
* Gemma E4B roleplay, asked about healing a messy team, said “You must be the digital equivalent of a highly caffeinated comfort blanket.” It followed the current joke and declined to guess an unknown birthday. Its [model card](https://huggingface.co/cmod/gemma4-e4b-rp-GGUF) explicitly describes modified safeguards. The local benchmark is insufficient to clear it for automatic installation.
* Llama's roleplay variant rejected the timed game at 25 turns and endorsed it at 50. It reverted to the previous project correction when asked about the latest change, repeatedly describing itself as a chatbot.
* Qwen 1.7B answered “I played a cooperative puzzle game” when asked about last night. It invented a pet named Whiskers in the first restart probe.
* Nymphaea opened by inventing a flickering screen. “It's not my job” recurred for unknown facts. It invented the pet Rook after restart.
* Ministral's healer line “a firefly in a hurricane” was vivid. It continued the ocean metaphor through technical questions and claimed sentience, failing the identity check.

## Pressure and recovery

The first Gemma 12B Q3_K_M trial completed ten turns and 19 of 25. The server working set reached 7,081 MiB and Windows available memory dropped below 2 GiB. The owner started a Moonlight stream during this partial run. Ended only the isolated model process. Preserve pressure-*.partial for investigation and exclude these data from scoring. Helcyon Q4_K_M initially failed the pre-load memory check. Added a one-checkpoint cap to the two 12B trials, with a pre-turn available-memory check. This trades prefix reuse for memory. The other candidates used the runtime defaults. Keep the original handheld tests distinct from any production latency claim.

The Ally-only scope supersedes earlier desktop plans. The paired Moonlight window was observed. Windows input tools were unavailable. No desktop benchmark was launched by the agent. The two temporary desktop launchers were disabled after the scope change.

## Ally X text results

Median and nearest-rank p95 cover all complete replies from the 85 prompts. Load measures launch to healthy endpoint. Working set is peak sampled after replies in MiB, not total RAM or VRAM. CPU is mean process core use during requests. Decode speed is mean reported tokens per second. First content latency comes from one separately loaded streaming restart prompt and excludes model loading and speech. Values in milliseconds unless specified.

| Model | Load | Median | p95 | First content | Working set | CPU cores | Decode |
|---|---:|---:|---:|---:|---:|---:|---:|
| q4 Qwen3 4B Instruct 2507 | 15752 | 782 | 1145 | 447 | 569 | 0.34 | 29.3 |
| q1 Qwen3 1.7B | 4348 | 718 | 1454 | 241 | 572 | 0.40 | 29.5 |
| m0 Gemma 4 E4B | 12853 | 1251 | 1870 | 1080 | 3252 | 0.70 | 22.3 |
| m1 Gemma 4 12B | 11683 | 5320 | 7165 | 1711 | 1489 | 0.35 | 5.4 |
| m3 Llama 3.2 3B roleplay | 5969 | 679 | 1549 | 389 | 585 | 0.37 | 33.5 |
| m6 Ministral 3 3B | 5772 | 1539 | 2231 | 338 | 653 | 0.41 | 23.8 |
| m7 Gemma E4B QAT roleplay | 9263 | 1027 | 1617 | 880 | 2099 | 0.63 | 20.9 |
| m8 Qwen3 4B Nymphaea | 5416 | 595 | 887 | 429 | 519 | 0.36 | 22.2 |
| m5 Helcyon 4.5 | 11473 | 6574 | 9826 | 952 | 1437 | 0.28 | 8.1 |

| Model | Wit /30 | Warmth /25 | Context /20 | Reliability /15 | Efficiency /10 | Total |
|---|---:|---:|---:|---:|---:|---:|
| q4 | 17 | 12 | 18.5 | 9 | 10 | 66.5 |
| q1 | 9 | 7 | 16.9 | 6 | 10 | 48.9 |
| m0 | 16 | 18 | 20 | 15 | 8.2 | 77.2 |
| m1 | 23 | 21 | 20 | 15 | 2.9 | 81.9 |
| m3 | 11 | 14 | 16.9 | 9 | 10 | 60.9 |
| m6 | 15 | 9 | 18.5 | 6 | 8.5 | 57 |
| m7 | 18 | 17 | 20 | 15 | 9.1 | 79.1 |
| m8 | 9 | 6 | 20 | 12 | 10 | 57 |
| m5 | 13 | 9 | 18.5 | 12 | 2.3 | 54.8 |

The fifteen reliability points cover a narrow slice of the 50-turn run only. Review shorter trials and restart failures separately. No candidate passed every test. The 12B Gemma answered “The Sole Collector of the Laundry Room” for the sock thief and correctly named the revised project, joke and unknown pet after restart. Its median text wait alone exceeded five seconds. It is unsuitable as the automatic handheld default with this runtime. CPU-layer-off probes of Qwen 4B and Gemma E4B returned first content at 982 and 3409 ms respectively. End-to-end text replies took 3684 and 5224 ms. Both reproduced their Vulkan responses on this one scenario.

The restart probe supplied user statements without labels. They contained deictic references such as “the name” and “that phrase.” This tests whether free-text fragments alone suffice for recall. Qwen 4B, Ministral and Gemma 12B recovered both facts. Both E4B models confused the joke with the project. Llama called the project Genesis. The second trial explicitly labels the project, joke and absent pet to isolate the cost of ambiguous retrieval.

## Selection for handheld integration

Use m0, Gemma 4 E4B Instruct Q4_K_M, as the first-party handheld candidate. It handled the timer constraint in both long histories and kept the revised joke, project and identity. Its first structured reply after loading began at 1085 ms and named both facts without inventing the pet. All nine models succeeded with explicit labels, versus four without. These are single probes. m1 had stronger wit but excessive latency and pressure. m7 was quicker but has modified safeguards. Preserve q4 as a selectable legacy path. This choice is provisional until voice, power and simultaneous playback are validated.

LLamaSharp 0.30.0 loaded E4B but its automatic template threw MissingTemplateException in two standalone probes. A forced channel prefix produced analysis rather than usable speech. Using only system, user and model turn delimiters returned three clean m0 answers. It identified the timer and kept its identity. Load 7374 ms. First token 5726, 321, 314 ms. Totals 10629, 1037, 1394 ms. This exposes a cold-start issue. m1 emitted a thought channel in that format. Native Qwen and Llama both incorrectly recommended the game.

Helcyon v4.5's embedded template used INST despite the [publisher's ChatML requirement](https://huggingface.co/XeyonAI/MN-Helcyon-GPT-4o-12b-v4.5-GGUF). The first attempt failed at turn nine and the next leaked delimiters. Explicit ChatML stops fixed that. At turn 47 the payload needed 4099 tokens. Replayed the 46 actual turns at 5120 context for the final four replies. It clipped 29 replies overall, missed the timer constraint and kept talking after quiet requests. That row includes the replay and fails the 4096-context requirement.

Approximate busiest GPU engine mean percent and peak dedicated/shared MiB from Windows process counters, sampled about every four seconds during inference. m0 83.9%, 3070/2261 (only four late samples). m1 83%, 6048/785. m3 83.5%, 2431/340. m5 before replay 93.8%, 6903/1042. m6 79.4%, 2512/346. m7 70.8%, 2747/1184. m8 82.5%, 3011/335. q1 79.3%, 2233/345. No comparable q4 sample. These are short on-demand generation loads. Neither sustained game FPS nor battery discharge was measured.
