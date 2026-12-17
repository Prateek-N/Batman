# Batman implementation status

The first build targets Windows x64. Batman has its own C# codebase. The acceptance IDs below refer to the product behavior in [the brief](clone.md). The Windows app uses .NET Framework, WinForms, System.Speech, UI Automation and Win32. The source inventory and build instructions for the reference project do not apply to Batman.

| Acceptance area | Evidence available | Remaining work |
| --- | --- | --- |
| T01 · Offline interaction | Windows 11 desktop test with synthesized input through the hidden bar, Kokoro greeting and reply, verified Calculator window and spoken Stop. Four local voice presets, silent output device and cancellation tests. Separate packaged GUI smoke test. | Fresh profile, physical microphone and audible speaker, network disconnected, restart and login trials. |
| T02–T04 · Audio quality and routing | Synthesized quiet commands, silence, launch aliases, separate confidence thresholds, silent retry, live transcript, stale callback and duplicate greeting tests. | Five-speaker study, eight-hour false-wake run, echo and latency measurements, packet capture and voice interruption during playback. |
| T05–T06 · Lifecycle and accessibility | Session tests, keyboard entry, tray, Stop, timeout, captions and login preferences. | Physical device changes, lock and suspend trials, full keyboard walkthrough, localization and display scaling. |
| T07 · Desktop targeting | Window checks, reviewed keyboard shortcuts, text entry, scroll, labels, numbered UI Automation buttons and screenshot. | Test takeover and focus changes across apps. Add pointer control, OCR, recording and region capture. |
| T08 · Commands and workflows | Built-in launch commands, parameter binding, simulated target changes, reviewed input, waits, storage, replay and cancellation. | Browser and control checks on real apps, more app aliases and multilingual phrases. |
| T09 · Models | Ollama and Chat Completions tested with simulated responses. CLI loopback test with a custom API root. | Live account checks, discovery, streaming, multi-turn context, validated model tools, Codex, Gemini, Realtime, TrustedRouter, Studio and MiniCPM. |
| T10 · Files | Temporary-tree review, create, read, copy, collision, rename, Unicode, cancellation, editing with backup, reversible rename, named streams and a verified cross-drive move between NTFS volumes. | Batch operations, native Recycle Bin integration, removable volumes and failure recovery under disk pressure. |
| T11 · OS | Reviewed App Paths launcher, settings links, in-memory receipts, simulated mouse speed changes and undo. | Scoped elevation and native OS change tests. |
| T12 · Disclosure | DPAPI credential isolation, local file reads and per-request remote approval. | End-to-end disclosure audit, child environments, log and crash inspection. |
| T13 · CLI and distribution | Local CLI, text questions through five provider routes, CLI exit codes 0, 1 and 2, Windows ZIP, portable smoke test and per-user install script. | Interrupt testing, CLI desktop approval, clean-machine install, signed packages, updates, macOS and Linux ports. |

Run `scripts/build.ps1 -Test` for the automated suite. Run `out/Batman.Tests.exe --speech` for installed speech engine checks. After extraction, `scripts/smoke-windows.ps1 -AppPath <path-to-Batman.exe>` exercises the packaged GUI. It launches Calculator and closes its test windows. Use a dedicated interactive Windows session for desktop tests.
