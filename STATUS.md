# Batman implementation status

The first build targets Windows x64. Batman has its own C# codebase. The acceptance IDs below refer to the product behavior in [the brief](clone.md). The Windows app uses .NET Framework, WinForms, System.Speech, UI Automation and Win32. The source inventory and build instructions for the reference project do not apply to Batman.

| Acceptance area | Evidence available | Remaining work |
| --- | --- | --- |
| T01 · Offline interaction | Synthesized English wake, command and combined WAVs. Packaged command bar launches Calculator on Windows 11. | Fresh profile, physical microphone and speaker, network disconnected, restart and login trials. |
| T02–T04 · Audio quality and routing | Stale callback, duplicate greeting, interruption and command-tail tests. | Five-speaker study, eight-hour false-wake run, echo and latency measurements, packet capture and voice interruption during playback. |
| T05–T06 · Lifecycle and accessibility | Session tests, keyboard entry, tray, Stop, timeout, captions and login preferences. | Physical device changes, lock and suspend trials, full keyboard walkthrough, localization and display scaling. |
| T07 · Desktop targeting | Window checks, reviewed keyboard shortcuts, text entry, scroll, labels, numbered UI Automation buttons and screenshot. | Test takeover and focus changes across apps. Add pointer control, OCR, recording and region capture. |
| T08 · Commands and workflows | Built-in launch commands, time, date, waits, storage, replay, cancellation and validation. | Parameterized workflows, control checks, more app aliases and multilingual phrases. |
| T09 · Models | Local Ollama request tests with simulated responses. Chat Completions for OpenRouter, Vercel, DeepSeek and custom roots. | Live account checks, discovery, streaming, multi-turn context, validated model tools, Codex, Gemini, Realtime, TrustedRouter, Studio and MiniCPM. |
| T10 · Files | Temporary-tree review, create, read, copy, collision, rename, Unicode and cancellation tests. | Cross-volume trials, batch operations, edits, recycle and undo, removable volumes and recovery from partial failures. |
| T11 · OS | Reviewed App Paths launcher and built-in settings links. | Scoped elevation, reversible settings changes, receipts and native OS tests. |
| T12 · Disclosure | DPAPI credential isolation, local file reads and per-request remote approval. | End-to-end disclosure audit, child environments, log and crash inspection. |
| T13 · CLI and distribution | Local CLI, Windows ZIP, portable smoke test and per-user install script. | CLI providers and approval, clean-machine install, signed packages, updates, macOS and Linux ports. |

Run `scripts/build.ps1 -Test` for the automated suite. Run `out/Batman.Tests.exe --speech` for installed speech engine checks. After extraction, `scripts/smoke-windows.ps1 -AppPath <path-to-Batman.exe>` exercises the packaged GUI. It launches Calculator and closes its test windows. Use a dedicated interactive Windows session for desktop tests.
