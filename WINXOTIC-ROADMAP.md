# WinXotic roadmap

1. **Hardware and workload validation** — High priority, moderate effort, no production overhead. Verify recovery, input behavior, real power and game tracking on both Ally units before promoting v3.1.0.
2. **Trust and recovery for unattended updates** — High priority, medium effort. Establish trusted publisher signing and reproducible artifacts, then add idle restart, installer/portable recovery and retained update history.
3. **PlayStation native session controls** — Medium-to-high effort. Prototype a versioned same-user IPC interface around real upstream engine state. Cover wake, microphone, touchpad, Home, rest mode and live telemetry. Maintain upstream notices and corresponding source.
4. **Save discovery and multi-device safety** — Medium-to-high effort. Match curated manifests to confirmed game identifiers and keep folder scope narrow. Test actual conflicts and offline recovery with disposable saves.
5. **Signed host display integration** — High effort and Windows host maintenance. Evaluate supported Sunshine display management with a signed driver and a separate recovery path after network loss.
6. **Session power intelligence** — Medium-to-high effort. Add battery summaries to existing tracked sessions and arbitrate power ownership before developing Adaptive TDP. Validate native FPS under frame generation before automatic adjustments.
7. **Theme catalog refinement** — Low-to-medium effort. Add versioned installed-theme metadata, categories, compatibility and optional lazily fetched previews using the existing validated JSON and cache.
