# Supervised Ally X acceptance · December 20

Branch repair/genesis-20261220. Started at 1b4aa4f, installed code previously 44f08b1. Earlier checkpoints and the private GenesisRollback-2cd80d1 archive retained. This supersedes earlier synthetic-only results for the trials below. Public release remains blocked.

## Real audio

The owner unmuted the Realtek endpoint. At 13:07:40 local time, wake detection to playback start was 266 ms. The owner heard “Yes” but no answer. Local recognition took 2762 ms. An unrelated fuzzy title scored 0.48 twice. The additional interval from recognition to routing completion was 6.18 seconds. Spoken responses were off. Other wake detections were followed by five-second timeouts. No private transcript or microphone recording is included.

5e51dff fixed deterministic time routing, bounded the wait for an utterance already in progress, aligned post-wake onset timing and restored normal sensitivity after the echo tail. Windows mute remained under the owner's control. The owner explicitly requested permanent spoken responses. Only intelligence_spoken_responses was changed from 0 to 1. Three separate real wake → acknowledgment → time question → correct spoken response → standby cycles succeeded, confirmed by the owner. Detection-to-playback starts were 250, 235 and 203 ms. Recognition took 2638, 1180 and 1230 ms. These figures exclude time to detect the wake phrase. This is not a 30-cycle reliability result.

b6a08dc removed unrelated game lookups and second recognition passes from ordinary conversation. Exact unique game names can launch on explicit requests. Fuzzy matches require a single-use confirmation expiring after 30 seconds. Duplicate names require selection. Questions about changing a setting should receive help. The prior test expecting an actual controller mode change for “How do I switch to mouse mode?” was corrected, with a separate direct command test. Negations and competing requests have regression cases. These patterns cannot guarantee perfect interpretation of arbitrary speech.

## Automated and device checks

Isolated tests passed 255 router, 33 fake-host service, 15 authorization, 14 segmentation and 38 matcher cases. Service tests now use disposable storage rather than copying, clearing and restoring live history and settings. The installed local Qwen3 4B file loaded in an isolated Vulkan process in 11852 ms. Synthetic prompt generations took 3180 and 1234 ms. Suspend, cancellation and unload succeeded. No paid service used.

The owner reported no failure during combined touchscreen, controller, Side Hub and fullscreen testing. One opening took 4636 ms including 4327 ms inside Show. Another took 860 ms. Fullscreen visibility took 203 and 1734 ms. These are separate observations and do not prove a performance improvement. Investigate cold window creation further.

## Installation and recovery

Both updates used Build-Exotic.ps1 and local cached dependencies. Only WinXoticGenesis.dll was replaced in the existing installation. Before each replacement, the program was in standby, its scheduled tray task was stopped, the independent agent received the shutdown request and files were saved. The original backup remains intact. See [recovery procedure](GENESIS-LOCAL.md). To restore the previous DLL alone use before-b6a08dc (5e51dff) or before-5e51dff (44f08b1) within the same backup root after stopping both processes. Retain newer settings and user data. Verify file hashes before restarting the agent and startup tasks.

|Application|SHA-256 of WinXoticGenesis.dll|
|---|---|
|5e51dff|1DCBA4FCCAA8C83CDD0DAEBC7F6BD9CF158E7AAAF93FA618B455387FF4DDB101|
|b6a08dc|40F2D69BBEAF9E2F748895EE69B63200CBB2D263A0EDFD79EB193356CECF51FA|
|ddbffd1|5F0D630978CEBF614EC8BDF15B369AE07F8555134528A716861442C524FFEC2F|
|b877283|6F1C6455914E72D23F547B4867ACF94FA07BB2957705C96D5340E546AC812FB5|

## Subsequent supervised failures and changes

On b6a08dc a live acknowledgment started in 703 ms but recognition did not complete. The agent remained in Thinking from 13:24:37 to 13:25:18 before cancellation. A new wake followed after standby. No successful interruption is inferred. The user requested opt-in continuous conversation, while ordinary requests remain one-shot.

ce8d163 adds explicit spoken activation after the wake gate. It requires a successfully played confirmation, preserves per-turn authorization, handles interruption, session closure and suspend, and bounds the initial recognition wait independently of the native task. Raw audio remains local. Five more fake-host checks cover phrase recognition, default behavior and seeded session teardown. They do not simulate real speech.

ddbffd1 adds concurrent previews in visible Recent tiles, hover audio, offscreen removal and asynchronous loading of the cropped brand art. Six real fixture clips advanced simultaneously while muted. Moving one tile out of view evicted its player. Hide, show and close passed. All six fullscreen fixture selections still advanced, with audio and four muted moving shelf players. User reported noticeable fullscreen and Library lag. One installed Library request took 8531 ms including a 1734 ms route display. Content initialization logged 172 ms for 916 titles. The cause of the remaining delay is not established.

On ddbffd1 the owner again heard only the acknowledgment (219 ms from wake). The turn returned to standby after 30 seconds. A thread was waiting on page-in and agent reads were around 2.5 MB/s during one sample. The speech factory was unloaded after its short idle period. Disk delay is a suspect, not a proven sole cause. The 277-second mixed sample ended at the deliberate upgrade, with 56 samples per process, no unresponsive flags, 14.61 W whole-device average discharge and tray CPU at 31.3% of one core. High CPU persisted after hiding the hub. This requires further checks.

b877283 preloads only an installed local recognizer without transcribing standby audio. Hands-free mode allows a five-minute idle retention window instead of 20 seconds, with shorter retention after a game launch or mic shutdown. More memory is held while warm. The installed factory prepared in 316 ms. A synthetic time question completed in 1313 ms on base and 5432 ms on the accurate model. The update also explicitly detaches Recent players when closing the hub. Six playback fixtures passed again. To roll back one application revision, use before-b877283 for ddbffd1, or before-ddbffd1 for b6a08dc. No dependency or installer changes.


## Live follow-up and checkpoint 5fd461d

On b877283 one attempt returned only a time answer, another expired after five seconds. At 13:36:51 wake acknowledgment took 187 ms. An explicit conversation opened at 13:36:58. Two turns completed recognition in 1215 and 1223 ms. The second took about 10.3 seconds more before model output. Priority stop at 13:37:34 returned to standby within about 0.34 seconds. This proves one continuous exchange. Intermittent missed activation and long answers remain open.

In a mixed 605.7-second battery sample (121 polls), the agent and tray averaged 0.167 and 0.028 logical CPU cores respectively. System discharge averaged 12.88 W. Capacity fell from 14768 to 12528 mWh. There were no failed responsiveness polls. Agent private bytes rose from 275 MB to 3855 MB, tray handles from 604 to 2458. Neither establishes a leak or stability. Sampled during normal work, not a controlled idle comparison.

5fd461d reduced inference context, added clock paraphrases and corrected self-cancellation during Axiom launches. Explicit learning is off by default and enabled here at the owner's request. Narrow name, favorite and preference patterns are stored in Windows account-protected memory. History is separate, limited to 200 messages and migrated to DPAPI history.dat. Forgetting a fact and clearing chat history remain separate controls. A private pre-upgrade backup contains the old plaintext history. Do not distribute it. No raw audio captured for memory. The model can still misunderstand speech. Never speak credentials.

Controller changes cover overlap resolution, dominant-axis turns and exiting search or slider focus. Recent tiles can swap from legacy silent clips to full video on focus. Installed DLL SHA256 791C0409C2C0B53B67E25898A2091ADE57F4DDF35D691DF7B2FB9EE188088AC0. Tray 14948, agent 6560 in standby at 13:49:31. The owner heard Sonic Heroes, but no sound on Crypt Custodian or Dark Souls III. All three micro files contain H.264 only. All three full files have AAC with measurable levels over the opening six seconds.

Automated at 5fd461d, 41 gamepad checks, 45 isolated service checks, 240 managed checks, 255 router, 15 guard, 38 matcher, 14 segmenter, diagnostics, audio analyzer, 54 trailer routes, 32 offline migration checks and six playback fixtures passed. These fixtures asserted player flags, not physical speaker output. Release and Atmosphere remain gated.


## Installed checkpoint 4e2cdaf

Explicit title enter in addition to motion and controller focus. Shelf logs record only input type, tile index, track and mute flags. Installed DLL SHA256 30D526CEFFAC594A6EA63101F56A03A75F60E6BD008460D7C75231813423AF41. No change to the executable host, drivers or dependencies. Axiom reported standby at 13:54:13. Both managed processes responded.

Before installation, the real Crypt Custodian, Dark Souls III and Sonic Heroes clips were copied into a disposable library. Output session peak readings in that order were 0.9713, 0.9206, 0.9713. All three advanced with audio present. This isolates the player and bypasses real input events. Six recent previews, visibility cleanup and six fullscreen selections passed. The Windows output endpoint was unmuted at 88 percent during the live trial.

For rollback, close Genesis surfaces, stop only the installed Genesis startup and axiom-agent tasks, verify no Genesis process is still using this installation and save current settings and encrypted data separately. In LocalAppData/GenesisRollback-2cd80d1/before-4e2cdaf the verified WinXoticGenesis.dll restores 5fd461d. Copy it over the matching DLL under LocalAppData/Programs/WinXotic Genesis. Keep current config and encrypted data unless specifically restoring a snapshot. Before-5fd461d holds the b877283 DLL, flushed.json and pre-migration history.json. Older code cannot read history.dat. Preserve newer data separately before reverting formats. Restart the same agent and startup tasks and check exactly one of each process plus standby. Keep all local archives private.

On 4e2cdaf the owner heard only Dark Souls III. Diagnostics between 13:57 and 13:58 counted 120 cover focus acquisitions and nine directional acquisitions. Many released in 1–2 ms. Only tile 0 held focus long enough to log audio at 75 percent, taking 0.60–0.65 seconds to open. No per-session live meter values were captured by the initial session enumeration. This differs from the isolated media test. The next repair ignores synthetic WPF move/leave when coordinates are unchanged and only samples while the shelf is active. The meter refreshes the Windows session list.

A regression test caught profile saving being intercepted by broad explicit memory handling (46/47). Excluding the settings phrases restored it (47/47). The first attempt to retest failed to build while the meter executable was active. It was rerun after exit. Additional coverage includes direct topic storage, forgetting a name, recognition of polite conversation activation, and 24 directional steps that assert actual WPF focus and selection during playback. Windows application events 1000, 1001, 1002, 1026 had no matching WinXoticGenesis or IntelligenceSystem records from 13:06 to 13:57. No System 4101 was found. This does not close the AMD or hang investigation.


## ec5a94b · owner-confirmed Side Hub audio

Installed locally using the same tasks after backup in before-ec5a94b (restores 4e2cdaf). Verified SHA256 BD013D572C89D2B81C03A949FE002AA6355FBC141A33059F4897545054F96402. Agent 9244 reached standby at 13:59:59.621. Tray 16948. The owner confirmed Dark Souls III, Crypt Custodian and Sonic Heroes all had sound and muted correctly on the D-pad and pointer trial. Logs show six distinct directional tiles. The refreshed render-session meter measured nonzero output on all six with observed peaks up to 0.7882. The last nonzero sample was in the 14:00:27 second and nine players closed at 14:00:27.854. No system mute or volume was changed. Earlier provider attribution was unsupported. All three used silent micro clips with paired full audio. The release loop arose at the input boundary.

Automated rerun on this source passed 47/47 isolated service cases, 24 fullscreen control steps, six muted previews, audio handoff, leaving, offscreen eviction, hide and six fullscreen playback cases. GamepadDirection injection verifies actual WPF keyboard focus across these paths, not every physical controller or sidebar.

## Microphone trial at 14:00

Owner confirmed the explicit conversation, saving a temporary favorite, recall and time follow-up without a second wake. Keyword match 14:00:58.319, acknowledgment started 219 ms later. Recognition confirmed at 14:01:01.333 after 1534 ms. The first actual Speaking visual sample was 14:01:07.767, about 6.4 seconds after command recognition. Conversation open 14:01:10.772. Three follow-up turns completed, with measured Thinking to Speaking visual-state gaps about 2.54, 2.90 and 2.49 s. Priority stop returned to standby at 14:01:38.633, about 310 ms after Interrupted. Sampling interval around 300 ms. This path did not need model inference. The startup pause predates the first follow-up.

3abe412 extends the existing local wake cache helper to synthesize the fixed conversation notice using the selected voice and rate. The cache contains no personal speech or arbitrary replies. Live activation still requires a successful playback. The isolated service checks passed 49/49 including creating and reusing the encrypted notice. Virtual mute and hands-free exclusion, 20 capture shutdown cycles, acknowledgment cancellation and simulated unavailable output passed. The deliberately invalid output fixture logged an MmException at 14:03:01. The installed agent remained at standby through that fixture.

During the installed physical UI trial Home built in 16 ms, ConsoleHome appeared in 312 ms, fullscreen route showed in 593 ms and Library open logged 969 ms. Content ready logged 63 ms for 916 games. This is a warm sample under different conditions from the earlier 8531 ms and does not establish a reproducible speedup.

## Pause at 14:07 local time · resume here

Installed and running ec5a94b, local tag genesis-ally-working-ec5a94b. Owner verified Recent speaker behavior and a three-turn voice session. At pause, the Home game wheel still trapped the controller. The Library-only focus fixture did not exercise that Home path. The installed agent and tray were responding and both installed tasks had enabled logon triggers with battery startup permitted. Reboot not exercised. The final mixed sample lasted 398.8 seconds on charger, 73 samples, no failed responsiveness polls, agent 0.236 and tray 0.099 mean logical CPU cores. Both temporary diagnostic samplers stopped. No other task or process was stopped at checkpoint.

Rollback copy under %LOCALAPPDATA%\GenesisRollback-2cd80d1\working-ec5a94b contains install (all 764 file hashes matched the active install) and settings (config.json, history.dat, memory.dat, profiles.json). Restore the install only with the scoped tasks stopped as described above. Restore settings only by explicit choice after backing up newer data. No push or package. No paid dependencies.

Source is ahead of installation. 3abe412 built and passed isolated checks but has not run on-device as the active agent. a8acd75 adds unbuilt Home and Library changes. Resume by testing Home boundary transitions, including the two-column controls that moved back and forth indefinitely and the wheel edges that swallowed directions. Validate the new voice notice, recall the owner's temporary test color after restart, then forget the test fact with permission. Preserve confirmed mouse and controller audio. Still open are 30 real voice cycles, model behavior, AMD and hangs, sleep, Bluetooth, game return, handheld navigation and touch, extended soak, power, streaming, complete matrix and release gates. Atmosphere remains blocked. [Command record](GENESIS-SUPERVISED-COMMANDS.md).
