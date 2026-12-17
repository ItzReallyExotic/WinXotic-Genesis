# Ally X live media verification

Snapshot at 2026-12-08 16:26:52 -06:00. Tested on an ASUS ROG Ally X RC72LA. Installed build 3.1.1-dev.18.

| Measure | Count |
| --- | ---: |
| Games in the existing catalog | 916 |
| Linked local full trailers with files present | 49 |
| Linked local micro trailers with files present | 49 |
| Linked YouTube videos | 3 |
| Queued entries with no recorded issue yet | 822 |
| Queued entries with a recorded issue or retry | 45 |

The existing preview-slot startup task and native ADLX bridge were retained. Dev.17 started the existing catalog's first pass, validated the 49 already-linked full trailers, and generated a micro trailer for each. Dev.18 resumed the persistent queue in the same startup slot. Rollback binaries and the pre-deployment config were backed up in the workspace under Ally-before-dev17 and Ally-before-dev18 directories. Those backups may contain private configuration and should stay local. The installed files match the local self-contained build. This was a local deployment through the existing preview task, with no new signed installer or public release.

FFprobe 9.1 and FFmpeg 9.1 verified all 49 newly linked micro files as H.264 at 360 pixels high and decoded a frame from each. Managed yt-dlp 2026.12.06 returned public search results without credentials for Advance Wars on the Ally. Independently, WinXotic used its credential-free public video availability check before persisting online associations. Online-only entries come with a pending micro status because a generated micro trailer needs a permitted local source. Entries without confident results stay in the queue with an explanation.

The isolated WinForms smoke test used the shipped assembly and exercised drag-over and drop callbacks for the locked sidebar and both movement directions. It verified the insertion marker and immediate configuration persistence, without changing the live layout. It also imported a compatible H.264 MP4 and converted a deliberately incompatible FFV1 MKV into a validated MP4. The first test invocation had a thread-apartment issue that produced a .NET dialog for MediaSidebarSmoke.exe. The isolated test was closed and passed after correction. Physical mouse, touchscreen, and controller interaction and long-session rendering performance have yet to be tested.

The queue is still resolving provider results. This snapshot describes the observed catalog and does not count unresolved searches or online links as downloaded videos.
