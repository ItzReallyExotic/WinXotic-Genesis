# WinXotic engineering rules for agents

Permanent rules for developers and AI agents. Read before any change.

## Project boundary

- WinXotic is a Windows desktop application for a handheld PC. Keep it a single WPF application; do not add a plugin host or a server.
- Hardware access goes through ASUS ACPI, the Windows APIs and the `ExoticAdlxBridge` native bridge. Do not read or write another vendor's values.
- Do not bundle, install or modify Moonlight, Sunshine, Chiaki-ng, Lossless Scaling, Syncthing or an emulator. The user keeps those.
- The private repository `ItzReallyExotic/WinXotic` holds the source. The public repository `ItzReallyExotic/WinXotic-Release` holds release notes and assets only. Never push internal development state to the public one.

## Protected inference and spending

- The application uses no AI model. Never add a Codex, OpenAI or paid provider client.
- Never spend money: no paid tier, no subscription, no store purchase, no signing certificate bought on the project's behalf.
- If a task seems to need a model or a purchase, stop and ask the founder.

## Documentation duty

Keep these current in the same change: `README.md`, `TRACKER.md`, `HANDOFF.md`, `CHANGELOG.md`, `ARCHITECTURE.md`, `BUILD.md`, `RECOVERY.md`, `SECURITY.md`, `DEPENDENCIES.md`, `TESTING.md`, `ROADMAP.md`.
`WINXOTIC-COMPLETION-REGISTER.md` is the audit record. Mark a row `PASS` only after you executed it on the device. Never copy a status you did not observe.

## Build and release rules

- Build only with `Build-Exotic.ps1`. It fails early with a clear message when a tool is missing.
- Package only with `scripts/Package-WinXotic.ps1`. It refuses to overwrite an existing version.
- A release needs: a clean build, both assets, a SHA-256 file, a validation report that states what was executed, and an exact source commit.
- Publish a pre-release while a device audit is incomplete.
- Never force-push. Never rewrite history. Never delete an unfinished branch.

## Quality standards

- Zero build errors. A warning that was there before is acceptable; a new one is not.
- A hardware row that cannot be read reports unsupported; it never guesses a value.
- Every claim in the release note must point at an executed check.

## Backup requirements

- Commit and push source after a verified build. A local copy is not a remote backup.
- Keep the tags `v<version>` on the exact release commit.

## Continuity

- `HANDOFF.md` states the stopping point, the active branch, the commit SHA, the open defects and the next three steps.
- A new agent must not need a previous conversation.
