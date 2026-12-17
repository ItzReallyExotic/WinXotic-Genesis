# WinXotic local trailer acceptance, December 15, 2026

Branch omega/offline-trailers. Use git log -1 -- docs/OFFLINE-TRAILERS-EVIDENCE.md to find this evidence revision.

## WX-11 upstream and executable audit, December 15

|Reference|Verified scope|WinXotic disposition|
|---|---|---|
|[Extra Metadata Loader wiki](https://github.com/darklinkpower/PlayniteExtensionsCollection/wiki/Extra-Metadata-Loader) and [extension collection](https://github.com/darklinkpower/PlayniteExtensionsCollection)|The collection lists MIT licensing.|Reference for metadata and media organization. WinXotic keeps its own GameLibrary and catalog. No extension installed or code imported during this review.|
|[FullReel](https://github.com/aHuddini/FullReel)|The repository lists MIT licensing and describes controller-friendly browsing, online video playback and integration with Extra Metadata Loader.|Compare discovery, game associations and fullscreen controls. Source licensing gives no permission for third-party videos.|
|[yt-dlp licensing](https://github.com/yt-dlp/yt-dlp#licensing)|The upstream project distinguishes its source license from combined PyInstaller bundles, including the Windows executable, under GPLv3 or later.|WinXotic can invoke a separate yt-dlp.exe. No executable was downloaded or redistributed here. Recheck the exact asset, corresponding source and notices before redistribution.|
|[FFmpeg licensing](https://ffmpeg.org/legal.html)|Build options affect the license. On this desktop both PATH executables reported 9.1-full_build-www.gyan.dev and their own -L output reported GPL version 3 or later.|Use the installed CLI pair. The optional Gyan essentials release is a separate artifact and still needs its own review before distribution.|
|[YouTube API Services developer policies](https://developers.google.com/youtube/terms/developer-policies)|The policies restrict storing audiovisual content and offline playback in API clients.|Search and public metadata are separate from offline acquisition. API and direct video service endpoints are denied. A local user confirmation cannot establish provider authorization. Keep videos online unless the exact source, use and method are independently authorized.|
|[Steamworks trailer documentation](https://partner.steamgames.com/doc/store/trailer)|Steam describes six-second looping microtrailers for store previews.|A design reference for the configurable local micro clip. This page grants no general download or editing approval. Steam provider acceptance remains open.|

### Local boundaries and repeatable checks

The reviewed Build-Exotic.ps1, scripts/Package-WinXotic.ps1 and app/GHelper.csproj have no explicit FFmpeg or yt-dlp bundling entries. This is source inspection only. Inspect every final artifact, applicable notices and corresponding source obligations before releasing it. Review any bundled Deno runtime and transitive components separately. No package was produced or published.

The queue and raw acquisition boundary use the source fingerprint and destination slot. Review Source in the media queue keeps older unapproved jobs blocked until confirmed. The previously saved boolean alone cannot grant permission. A local record can be edited by a user with access to their own settings. The 29 permission checks exercised isolated confirmations, cancellation, restart, attempted misuse and bulk fallback. No provider or third-party video was contacted during testing.

Run only with trusted existing executable paths and restored local test projects.

```powershell
ffmpeg.exe -hide_banner -version
ffprobe.exe -hide_banner -version
ffmpeg.exe -L
ffprobe.exe -L
dotnet run --no-restore -c Release --project tests/MediaTools -- (Get-Command ffmpeg.exe).Source (Get-Command ffprobe.exe).Source
dotnet run --no-restore -c Release --project tests/OfflineTrailers -- --permissions
```

The MediaTools harness passed 14 checks. One final run took 86.83 ms to probe the installed pair and 0.16 ms for an immediate cached lookup. Reversing their paths failed validation as expected. Cache reuse depends on path, modification time and file length. Those attributes and tool banners are capability checks and cannot prove provenance or integrity. Deno and yt-dlp used synthetic version banners. Automatic installation decisions used simulated settings and performed no downloads.

## WX-11, WX-16 and WX-17 interruption checks

Run `dotnet run --no-restore -c Release --project tests/OfflineTrailers -- --interruption`. The first run detected a split write between full trailer assignment and job removal. The repaired run passed 11 checks. An isolated configuration adapter passed the production queue and catalog snapshot to SettingsStore.Commit. Holding the temporary primary file exclusively prevented replacement. Its old pending request survived and no temporary file remained. On retry the disk snapshot included the assigned full path, omitted its finished request and preserved an unrelated pending item. The micro assignment likewise preserved the existing full slot. A subsequent file read recovered both paths, a clean queue and a backup file. No process was forced to terminate.

The same test kept a missing game pending until reimport, blocked a revoked bulk assignment after a delayed synthetic transfer and verified that export rows exclude game names, source addresses and raw exception text. Provider requests were simulated. A cached file already acquired before revocation is retained for user review. Revocation blocks assignment and does not imply secure deletion.

## Historical fixture evidence

The fixture links the production GameLibrary, offline resolver, queue, import and trim implementation, and Windows player. It creates disposable synthetic clips with local FFmpeg. A temporary file-backed AppConfig adapter isolates profiles and simulates write failure. Transport, provider lookup and health collection use doubles. No third-party media was downloaded or displayed. The offscreen player checks decoder state and lifecycle. It does not establish visual smoothness, audible levels or handheld UX.

|Scope|Checks and outcome|Still needed|
|---|---|---|
|WX-10 and WX-12|01-14, 20-31. Independent slots, offline selection, reload and failed writes passed.|Actual installed profile and cold restart. Temporary store reload only exercised deserialization.|
|WX-11|Transport fixtures only.|Provider permissions, release and tool license review remain separate.|
|WX-13|32-41. Selected half of synthetic clip yielded 45 white frames. Restore and invalid segment guards passed.|Controller preview and visual accuracy on device.|
|WX-14|15-19. Only a disposable, approved, unused clip was cleared. Changed, unknown, assigned and rollback assets survived.|Physical target storage and cross-volume migration.|
|WX-15|59-69. One real Windows decoder, fallback, synchronous release, manual preview and handoff state passed.|Physical audio, latency and repeated game launches.|
|WX-16|42-48. Ordering, approval boundaries, timeouts, non-replacement and user cancellation passed.|Live authorized service compatibility.|
|WX-17|49-58 and four separate replay checks. Duplicate dispatch, retry and stale selection checks passed.|Installed app crash and reboot recovery.|

## Commands and exit status

All three commands exited 0 using pre-restored test projects. The independent ROM discovery suite passed 25 checks. Replay passed four checks on a separate process launch with synthetic persisted queue data.

~~~powershell
dotnet run --no-restore -c Release --project tests/OfflineTrailers -- --player
dotnet run --no-restore -c Release --project tests/OfflineTrailers -- --replay
dotnet run --no-restore -c Release --project tests/RomDiscovery
~~~

## Player run assertion lines

~~~text
PASS 01 online link cannot satisfy offline selection
PASS 02 full assigned by queue on configured storage, online link independent
PASS 03 full provenance bound to input
PASS 04 micro download leaves full alone
PASS 05 micro mode
PASS 06 micro then full
PASS 07 static mode suppresses autoplay only
PASS 08 both decode with local FFmpeg
PASS 09 persisted both assignments and unrelated settings
PASS 10 clear in-memory state via isolated store switch
PASS 11 fresh library deserialization preserves full and micro presentation
PASS 12 empty file cannot mask other offline slot
PASS 13 one recovery slot per playback attempt
PASS 14 empty assignment refused
PASS 15 storage review distinguishes unknown media
PASS 16 cancel preserves approved cache
PASS 17 clear only confirmed unreferenced managed clip
PASS 18 hidden games, newly assigned clips and rollback files retained
PASS 19 unknown, newer and unreviewed media untouched
PASS 20 offline verification never consults web providers
PASS 21 micro-only manual fallback, no media deletion
PASS 22 existing micro avoids full download
PASS 23 online-only full flagged missing offline
PASS 24 stale full replacement rejected
PASS 25 independent slot merge and missing micro fallback
PASS 26 failed commit preserves previous slot
PASS 27 corrupt media rejected
PASS 28 overlength micro rejected before assignment
PASS 29 cancellation keeps source and assignment
PASS 30 replacement preserves old file and saved link
PASS 31 manual micro import preserves full provenance
PASS 32 restore full with original source identity
PASS 33 exact selected second half, 45 white frames
PASS 34 both restore points persisted
PASS 35 wrong restore slot rejected
PASS 36 micro restore preserves full and online link
PASS 37 invalid segment refused Segment { Start = 2, Duration = 1.5 }
PASS 38 invalid segment refused Segment { Start = NaN, Duration = 1 }
PASS 39 invalid segment refused Segment { Start = 0, Duration = 31 }
PASS 40 invalid segment refused Segment { Start = -1, Duration = 1 }
PASS 41 invalid segment refused Segment { Start = 0, Duration = 0 }
PASS 42 stale queued replacement rejected
PASS 43 authorized source first and Steam fallback on synthetic transport error
PASS 44 valid assignment protected from automatic replacement
PASS 45 approved fallback after metadata-timeout
PASS 46 approved fallback after metadata-invalid
PASS 47 approved fallback after download-timeout
PASS 48 user cancellation stops fallback, assignment and retry
PASS 49 identical jobs share one failure
PASS 50 duplicate submission preserves terminal retry state
PASS 51 explicit retry reopens only requested failure
PASS 52 full and micro jobs remain independent
PASS 53 cancel selected micro only
PASS 54 retry selected full job through queue control
PASS 55 selected retry dispatched once
PASS 56 stale selection cannot cancel replacement row
PASS 57 stale selection cannot cancel identical resubmission
PASS 58 cancel clears persisted jobs and retry records
PASS 59 autoplay disabled
PASS 60 disappearing full clip recovers from assigned micro
PASS 61 stop action remains active during failure recovery
PASS 62 hiding surface releases decoder synchronously
PASS 63 Windows decoder active mode 0
PASS 64 decoder released and artwork restored
PASS 65 Windows decoder active mode 1
PASS 66 decoder released and artwork restored
PASS 67 one active decoder after micro-to-full transition
PASS 68 stop action remains active after micro-to-full handoff
PASS 69 hidden surface stops decoder
~~~
