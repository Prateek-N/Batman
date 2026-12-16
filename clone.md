# Hello Batman desktop assistant

Product requirements for recreating Opensky with hands-free activation, spoken answers and access to the owner's computer. Windows x64 is the first delivery target. macOS and Linux remain in the compatibility plan.

**Reference build.** Opensky 0.8.0, commit `ad15aeb6d880192950ecc2b3bcbe711de8717669`. This document specifies a future implementation. The existing checkout supplies the reference behavior, tests and fixtures. The file index at the end covers the entire tracked tree at that commit.

For an implementation pass, start with the [voice interaction](#2-activation-hearing-and-speaking), [system-access requests](#5-full-system-access-on-the-owners-machine), [acceptance tests](#11-acceptance-and-measurement) and [source index](#13-source-and-test-coverage-index).

## 1. The experience to build

The owner is working in another app. Batman is running in the tray and the owner has enabled hands-free listening.

| Who | What happens |
| --- | --- |
| Owner | Says **“hello batman”** without clicking or using a shortcut. |
| Batman | Shows its listening indicator and says **“hello what i can do for you today”** exactly once. Use these exact English words, including their order. Speak the greeting locally even when the internet is disconnected. |
| Owner | Says “open calculator.” |
| Batman | Opens Calculator through the local desktop driver. Once the launch succeeds, acknowledges it aloud and shows the same result in the bar. A failed launch produces a failure message. |
| Owner | Asks “what does the message on my screen mean?” |
| Batman | Uses the configured vision model if available, displays its answer and reads the final answer aloud. The sharing indicator shows which provider can see the screen. |
| Owner | Says “go to sleep.” |
| Batman | Ends the conversation and screen sharing. The tray shows **Waiting for hello batman** again. **Stop listening** turns the microphone off completely. |

The owner should be able to do everyday work without switching to a chatbot, use built-in commands without an account, tell when a cloud service is involved, and take control back in one action. A typed command, the shortcut and the tray remain first-class entry points. A person who uses text exclusively can complete setup and use the original app that way.

### Scope and delivery decisions

| Area | Product decision |
| --- | --- |
| Existing behavior | Retain the command grammar, settings, desktop UI, model choices, CLI, platform-specific capabilities, package formats, workflows, test fixtures and documentation described below. The reference tests are executable compatibility criteria. |
| New behavior | Deliver an offline wake detector, local speech output, voice session controls and owner-authorized system operations. The original app has microphone input and text replies. Its demo voice files synthesize sample user commands. They are useful test inputs. |
| Meaning of full access | Cover the owner’s interactive desktop, installed applications, accessible files and system settings. Add a defined path for a specific task that requires administrator rights. Desktop approval preferences, OS access grants and cloud data sharing are three independent decisions. |
| Defaults chosen for this design | English wake phrase and greeting, Windows first, system-installed offline voice first, spoken replies on for voice sessions, typed replies silent by default. Timing targets and inactivity limits below are proposed acceptance criteria. |
| First release milestone | A Windows user installs once, enables hands-free mode, disconnects from the internet and completes the Calculator interaction above. Full product parity also requires the subsequent platform and release gates in section 12. |

## 2. Activation, hearing and speaking

### A1. First run and settings

Offer **Enable “hello batman”**, **Use text only** and **Try the voice**. Explain that waiting for the phrase uses the microphone locally. Show the input device, output device, installed voice, volume, speech rate and current language. Play a sample on demand. Test the wake phrase with a visible success signal. Check the local command recognizer separately from the wake detector and speaker. Make the offline command recognizer available through onboarding and show any required model download and size before starting it.

Keep **Start at login**, **Listen for hello batman at login**, the upstream **Listen automatically on launch** for a manual voice session, and active screen sharing distinguishable. Starting at login alone opens quietly in the tray. With wake-at-login expressly enabled, arm only local wake detection after sign-in and unlock. When wake mode is on, it takes precedence over automatic provider listening. Preferences must explain this precedence. Opening Settings pauses the mic and sharing. Closing it may re-arm the previously enabled wake detector, but starting a provider session requires a new user turn.

### A2. Voice state and ownership

| State shown to the owner | Resources and permitted transition |
| --- | --- |
| Off | Mic closed, speaker queue empty, provider streams stopped. Shortcut and typed commands still work. Clicking Enable or activating the configured login preference can enter Waiting. |
| Waiting for hello batman | Only the local detector receives a short rolling audio buffer in memory. No screen capture, remote connection for listening, transcription history or saved recording. A recognized phrase opens one session. |
| Greeting | Show the bar without taking the target app’s focus. Emit the exact greeting once and give it one playback ID. Debounce repeated detections. If the user says “hello batman, open calculator” in one breath, retain only the command tail locally and process it once after greeting. |
| Listening for a command | Show a live mic indicator. End the turn on a speech pause. Discard empty or discarded partial transcripts. Give one retry cue for unclear speech. A second miss or 15 seconds of silence ends the turn and returns to Waiting when armed. |
| Working or reviewing | Route the completed request through the same dispatcher as typed input. Retain the intended app as target. Display progress and a separate approval panel when required. Silence, the wake phrase, TTS playback and a conversational “yes” cannot approve that panel. |
| Speaking | Display the complete answer and speak one final response per turn. Stream partial text visually. Superseded turns, progress fragments, tool calls and provisional transcripts must never enter the speaker queue. Return to Listening after a reply in an active voice session. |
| Sleeping, stopped or interrupted | “Go to sleep” ends the session and returns to local Waiting if enabled. “Stop listening,” tray Stop, the bar Stop and session cancellation with Esc release the mic, end sharing, stop playback and cancel queued actions. Explicit re-arm is required after a full Stop. Quit exits the process and unregisters shortcuts. |

Use one microphone owner and a monotonically increasing session identifier for wake detection, speech recognition, provider callbacks, pending reviews and playback. Ignore any event that belongs to an older turn. Suppress recognition of the assistant’s own output. During playback, support the owner's **stop** interruption through a local detector with echo suppression. If the output device cannot support reliable interruption by voice, show the hardware-independent Stop button and keyboard shortcut and resume normal command recognition after playback. During listening or work, “stop” cancels the turn. Full Stop takes priority over any user preference to continue listening.

On lock, suspend or user switch, release capture and cancel work. Unlock may re-arm local detection according to the saved preference. It must begin with a fresh session. Device unplug, permission revocation, output failure or recognizer failure leaves a usable text bar and an actionable device status. Never play a queued private answer after a user switch. Expose separate mic, screen-sharing and speaking indicators with text labels and accessible names.

### A3. Implementation contract for voice

- **Wake detection.** Use an offline keyword detector that supports the exact phrase. Package or explicitly provision its licensed model. Feed mono audio locally, allow device selection and threshold calibration, and discard pre-wake frames after the rolling window. Match “hello batman” acoustically. The existing optional “Hey Opensky” text prefix only normalizes a command after speech capture has started.
- **Command recognition.** Reuse the PCM audio worklet, endpoint detection and local Whisper route. Package or guide installation of an offline recognizer for the no-account path. A live provider may receive audio only after activation, under the selected connection and its sharing settings. Hold cloud capture closed during the fixed greeting. Expose provider errors and a local retry.
- **Speech output.** Use an offline installed voice through a replaceable OS speech adapter. On Windows the proposed first adapter uses Windows speech synthesis. Enumerate voices, provide preview, speak, cancel and completion/error callbacks. Prefer the selected language for answers and retain the fixed English greeting. If a voice is missing, display the reply and show how to select or install a voice. Never silently switch to a cloud voice.
- **Single reply source.** Use the finalized display text for playback, or a short local success message for a completed command. Read an error as an error, a cancelled action as cancelled and an uncertain result as uncertain. Keep captions available when muted. Exclude passwords, secret form values and raw tool payloads from automatic narration. For Gemini use the completed output transcript as the single narration source. For MiniCPM speak the final caption while keeping its existing question-answer-only capability.

## 3. Desktop surfaces and settings

| ID | Surface | Required behavior |
| --- | --- | --- |
| UI1 | Command bar | Floating, draggable, always on top. Start at the top center of the work area. Reference compact size is 360 × 62 logical pixels. Settings expands to 480 wide, height capped at 670 and the available work area. Restore the drag anchor after closing Settings and recover on display removal. Show provider/model, input, mic/submit, Stop, Settings, dismissible output and Whisper refresh/help. Preserve scroll position while a reply grows. |
| UI2 | Show/hide and exit | Ctrl+Space toggles where registered, Alt+Space is the fallback, and the tray shows the effective route. During a task Esc stops, a second Esc within one second hides the bar where supported. Tray actions show, stop, check updates and quit. A second normal launch shows the existing instance. Preserve the stop-only launch switch and OS-specific launcher support. |
| UI3 | Onboarding and Connection | Support Skip, local-only commands, live screen help, ChatGPT and offline setup routes. Detect sign-in, keys and local services, list suitable models, accept custom model IDs where supported, show text/voice/live capability, processing speed, language and destination. Support sign-in, key entry/removal, rescan, Save and text-only operation. Late discovery results must not change a later selection. |
| UI4 | Permissions | Desktop input, screen capture and mic each have status, test/request, recovery instructions and a manual OS settings route when applicable. Test sharing must end when the test finishes. Add separate wake, file access and administrative task status. |
| UI5 | Preferences | Shortcut display, start at login, pointer tolerance, slower movement, update check and daily opt-in, sharing control names, action approval, custom instructions, command reference and Quit. Add separate wake, speech and system-access settings. Controls must be keyboard accessible and state changes readable without relying on color. |
| UI6 | Overlay and approval | Click-through transparent overlay for labels, boxes, lines and numbered badges. Bound labels to the display. Remove temporary marks. The independent review window shows action, target/app and preview where applicable, an Allow once control, Cancel and the currently available keyboard approval shortcut. Close, timer expiry and stale targets cancel the request. |
| UI7 | Language | UI follows OS preferences and ships English, Korean, Simplified Chinese and Traditional Chinese with English fallback. Respect explicit Chinese script and region fallback. The independent command/reply language picker supports Automatic. Preserve each phrasebook entry, aliases, script handling and literal text. The translated guides cover 74 languages. Preserve their distinction from available UI and speech-model languages. |

## 4. Desktop command contract

Check exact whole-phrase local matches, reserved number/workflow requests and local named-control lookups before escalating a typed request. An unmatched request uses the configured provider if appropriate. A missing provider brings up setup. Keep case, punctuation and whitespace meaningful for literal typing. “Don’t click” must never match “click.” Explicitly documented spoken prefixes and translated shortcuts remain valid. The command tables, phrasebook and parser in the index define every supported spelling. Examples below are release fixtures.

| ID | Command family | Behavior and examples |
| --- | --- | --- |
| CMD1 | Open | Known apps and aliases, plus Desktop, Downloads, Documents, Pictures and Videos. Examples include `open my downloads folder`, `open browser`, `open calculator`, `open notes`, Chrome, Files, Settings, Calendar, Mail, Camera, Music, Spotify and Slack where installed. Preserve platform differences. Windows adds Edge, Word, Excel, VS Code, WhatsApp and Teams, with installed-path/package checks and a clear missing-app result. |
| CMD2 | Mouse and movement | Move, click, double-click, right-click, scroll under pointer and switch apps. Default scroll 600 units, small scroll 200, absolute limit 3000. “A little more” repeats the last successful local scroll direction within 15 seconds. Stop or an intervening command clears it. Support page up/down, top/bottom and directional arrows. |
| CMD3 | Browser and editor | New, next, previous, last, numbered or reopened tab, back/forward, address bar, find on page, zoom in/out/reset. Type literal Unicode text, copy/select, bold/italic/underline, move or extend selection by word or line, and send validated shortcuts such as `press primary+a`. Primary maps to the OS convention. The active application determines the effect. |
| CMD4 | Screen and overlay | `label Look here` displays temporary text. Draw boxes/lines when requested through the desktop tool. `screenshot` copies the primary screen to the clipboard. Copy a bounded region through the tool. `record 3` saves a silent WebM in Movies/Videos, valid duration 1–15 seconds. Exclude assistant UI from observations where supported. Release every capture track on Stop, error and completion. |
| CMD5 | Find controls | “Point to the Search button” first tries a unique visible accessible control in the active window. A permitted vision request can help when lookup fails. Local OCR can refine an English label on an observed image. A pointing request may draw a marker only. Use native invocation on a supported, verified button and leave the pointer in place when possible. |
| CMD6 | Numbered controls | `show numbers` labels up to 48 eligible controls for 20 seconds. `click 2`, spoken numbers and supported Chinese equivalents select from that snapshot. `hide numbers` clears it. Skip sensitive, ambiguous and overlapping targets. Preview, require one approval, revalidate, consume selection. A stale selection must never fall through to a model or a guessed click. |
| CMD7 | Saved workflows | Save, list, run and delete named sequences. Names up to 48 characters and 1–8 steps. Typed save/delete, typed or locally transcribed replay. Persist definitions locally in `workflows.json`. Accept positional single input or named JSON inputs. Bind values literally. Support wait (400 ms), wait for a unique control (about four seconds), expect, named click and the supported local commands. Recheck window/target at each step. On failure skip the rest and report completed work. |

To verify a saved workflow, submit each line separately with a browser as the target.

```text
save workflow find-text ["find on page","type {{query}}"]
run workflow find-text with ferry tickets
list workflows
delete workflow find-text
```

### Desktop tool and execution rules

The baseline model tool is `desktop`. Its complete action vocabulary is `open`, `move`, `click`, `double_click`, `right_click`, `scroll`, `press`, `type`, `label`, `box`, `line`, `copy_region`, `record` and `wait`. Accept 1–8 ordered steps including waits. Positions use 0–1000 on each axis, rectangles must fit, scroll and recording use the above limits, and the reference text limit is 5,000 characters. Reject the entire invalid batch before its first side effect. Dispatched keystrokes and mouse events affect the actual focused application.

Maintain one input owner. Check cancellation, active window, cursor movement, key/button state, display geometry and the target immediately before input and after waits. Preserve Windows Unicode entry, extended navigation keys and release of held approval/submit keys. Compare the affected screen region after a click. If the result is uncertain, pause and discard dependent actions. Do not report that a save, transfer or purchase succeeded merely because pixels changed. Cap repeated model rounds and detect repeated steps. A replacement command cannot be interrupted by a late failure from an older request.

## 5. Full system access on the owner's machine

The original desktop tool operates the UI and opens a known list of apps and folders. The following are **additional requirements** for this owner's version. The user-facing **Full system access** control enables the local operations below for the signed-in owner. Show the effective scope, any OS-denied capability and a single way to revoke it. The baseline app remains usable when this control is off.

| ID | Owner request | Observable result and boundary |
| --- | --- | --- |
| SYS1 | “Find the invoice PDF in my Downloads.” | Search readable files/folders by name and metadata, list or open a match, and ask which item when several match. An explicit request to read a selected text file can return its content locally. Keep file contents on device unless the owner selects a provider-assisted read and approves the destination and data. |
| SYS2 | “Create a folder on my D drive and move these three files into it.” | Create, copy, move, rename, edit and recycle selected user-accessible items across available volumes. Preview exact sources, destinations, count, overwrites and destructive effects. Handle locked items, permission errors, disk-full, collisions and partial completion per item. Use recoverable deletion by default. An irreversible delete needs separate explicit confirmation. |
| SYS3 | “Open my installed photo editor.” | Resolve installed app identities locally beyond the upstream list. Disambiguate same-name apps, show the resolved publisher/path where available, launch one selected app, switch to its window and control it. Report missing or protected apps. Treat a displayed app name or document path as data. |
| SYS4 | “Open sound settings so I can change speakers.” | Open the relevant OS settings page or apply a supported, explicitly described setting through a typed OS operation. Preview state-changing changes and show the observed result. If a setting has no adapter, open the page for the owner to finish. |
| SYS5 | “This task needs administrator permission.” | Show the specific local operation, target and reason. Invoke the normal OS elevation/authorization flow for that operation. On deny, report which part remains. Discard the grant when the operation ends. The user interacts with credential prompts directly in the OS. |
| SYS6 | “Stop” during a file operation or permission prompt | Invalidate the request, stop future dispatch, report items already completed, and offer a supported undo/recycle restore when available. A stalled or repeated provider response cannot replay a write, delete or elevated step. |

Implement a local capability broker with typed inputs, canonical paths, stable file identities where available, operation IDs, cancellation and explicit outcomes. Revalidate identities and destinations after review, including aliases, symlinks, junctions and removable drives. For cross-volume moves, verify the completed copy before deleting the source. Use platform APIs and approved operation handlers. Model text, webpage content, OCR, filenames and voice transcripts must never become arbitrary shell commands. The owner’s OS permissions determine the effective limit. Locked sessions, protected credential prompts and other users’ private sessions require direct OS interaction. No always-elevated background service is needed for this design.

Keep broad system permission separate from approval for a specific operation. The upstream “Never ask” preference applies to eligible baseline model actions only. Numbered controls and sensitive workflow steps retain upstream mandatory review. Overwrite, bulk move/delete, remote file disclosure, and elevation use the dedicated SYS review with the real targets displayed. Revoking access immediately cancels pending broker operations. Provide local receipts showing action, outcome and time, omit private content, allow clearing history and retain receipts only for the current session by default.

**Example of an access decision.** The owner asks Batman to create a folder on a drive. If the destination is writable and unambiguous, create it and verify it exists. If the same operation needs elevation, show the resolved destination and open the OS authorization prompt. If authorization is declined, say “I couldn’t create the folder” and leave the target untouched. The wake phrase only starts a conversation. Anyone or a recording within earshot could say it, so it provides no proof of identity or permission to elevate.

## 6. Models, voice routes and conversation

Keep each reference connection selectable. The connection screen identifies who receives microphone audio, text, file content and screen images before the owner enables sharing. Preserve model discovery, capability filtering, configured model IDs and documented environment overrides. Defaults at the pinned commit are in [providers.js](app/providers.js). A future catalog change should produce a useful selection or error. A failed request must never silently change provider, billing account or processing location.

| Connection | Contract to reproduce |
| --- | --- |
| Built-in commands | Exact typed commands run locally without an account, API key or model. Local Whisper enables spoken shortcuts on supported routes. Existing live streams continue until explicitly ended. Batman's offline wake/greeting path must work independently of all providers. |
| ChatGPT through Codex | Detect a signed-in Codex CLI and supported models/speed tiers. Reuse the local Codex process, temporary conversation and desktop tool. Support voice clips on audio models or opt-in local Whisper. Recognized local navigation can skip the screenshot/model request. Use unchanged-screen feedback, settled-frame checks, cancellation and bounded model rounds. |
| Google Gemini Live | Direct WebSocket, live mic and primary-screen updates while sharing, including silence. Keep input/output transcripts, tool results, interruption and session resumption. Typed turns can send a single ordered image/text request. Never act on a screen change or unsolicited greeting. |
| Gemini Live through OpenRouter | Preserve the distinct router protocol, key, model IDs, tool events, transcripts, quota errors and sharing disclosure. Both OpenRouter routes use the one OpenRouter key. |
| OpenAI API Realtime | Stream mic audio, send selected screen frames as speech begins/changes and process validated tool calls. The reference requests text output. Use the shared local speaker for Batman's final answer. |
| OpenRouter API | Text or voice clips according to model capability, screenshot turns, public capability-filtered catalog and account key. Enforce the distinction between a model accepting images, accepting audio and returning native actions. |
| TrustedRouter API | Public catalog, separate credential, text/images/tool support, optional local Whisper. The gateway and routed provider receive model-bound data. |
| Vercel AI Gateway | Public model catalog, provider/model IDs and its own credential. Optional local Whisper. Support streamed completions and finish a streamed tool call once. |
| DeepSeek API | Separate key, image-capable model discovery, thinking disabled by default on this route, streaming responses and optional local Whisper. |
| OpenAI-compatible API | Custom model, optional key, base URL with path and Chat Completions interface, native tool calls, optional local Whisper. Remote servers use HTTPS, loopback may use HTTP. Reject embedded credentials, query strings, fragments and redirects. Bind saved/environment keys to the exact configured root and clear previous grants when the root changes. Supports local deployments including Rapid-MLX through this interface. |
| Ollama | Probe the server and verify installed model metadata and vision capability before sending an image. Support local screen questions, bounded structured desktop plans, pointing, and Whisper. Reject remote/cloud aliases on the local route. |
| MonstarX Studio | Detect the loaded local vision model, validate server metadata, refresh on model change and accept Whisper for local voice. Respect the route’s actual model capabilities. |
| MiniCPM Live | Experimental local stream of one-second audio chunks and screen images, including silence. Stream captions. It can answer questions about changes on screen. Its model replies have no desktop action channel. User-entered built-ins still work. |

**Transport and availability.** Use bounded HTTP/WebSocket requests with cancellation and cleanup. Retain protocol-specific handling for empty results, malformed streams, truncated JSON, non-success finish reasons, revoked credentials, unavailable models, quota and timeouts. Text returned in place of a tool call remains display text. Use only validated structured calls for gateways. Preserve the local model adapter's validated structured-answer format. On explicit conversational follow-ups use recent exchanges where supported. Visual questions require a current observation. Retain language selection and custom instructions without giving either authority to approve actions.

**Local services.** Default IPv4 loopback ports are 11434 for Ollama, 8080 for Studio, 8178 for Whisper and 9060 for MiniCPM. Retain the four `OPENSKY_*_PORT` overrides, ready checks and local setup/refresh links. Whisper uses a local inference request with a WAV clip. Preserve language mapping, exact fast commands, provisional transcripts and discarding an early transcript if the user resumes speaking. Endpoint timing and input sample rates vary by route. The bar already captures mono PCM in 20 ms blocks and detects a stalled input track. Maintain device teardown and cancellation before a replacement session starts.

## 7. OS and command-line compatibility

| Platform | Desktop support and limitations to preserve |
| --- | --- |
| Windows x64 | Native pointer/keyboard input, Unicode, display scale and foreground-window checks. UI Automation finds visible controls and verifies native button identity. Resolve standard installed apps and packaged IDs. Default pointer tolerance is Standard. The normal desktop driver cannot drive elevated windows. SYS5 offers an operation-specific elevation path for the rebuild. |
| macOS Apple Silicon | Native input and Accessibility controls, app/folder launching, microphone, Accessibility and Screen Recording permissions with Settings/restart guidance. Preserve primary-display coordinate handling, parked bar behavior, login item, signed ZIP and notarized DMG distribution. |
| Linux X11 | Desktop input through xdotool and local helpers. AT-SPI named-control access and numbering require the supported normal scaling and Python D-Bus/Xlib setup. Preserve real focus checks, clipboard selection behavior and dependency diagnosis. |
| Hyprland / Omarchy | Single active display. Keep XWayland positioning, compositor coordinates, grim capture, wtype keys and wlrctl clicks/scroll. Install floating rules and launcher/stop bindings. Keep screenshot/pointer targeting. Native numbering is unavailable. |
| GNOME Wayland | Use the desktop portal for display selection and remote interaction. Track the chosen display, confirm pointer positions, match the recording source, handle revocation and restore tokens, and release on Stop or idle. Preserve clipboard-and-restore fallback for Unicode unavailable on the current layout. User clipboard changes take precedence. Support desktop shortcut setup. |
| niri / Sway | Explicit experimental single-display mode. Allow local scroll, screenshot, open and label. Disable model calls, keyboard automation, workflows, numbering and voice including wake detection in this mode. Exit cleanly on ambiguous session detection. |

**CLI1.** Ship the Electron-free text entry point for an existing graphical session. Support a request argument, one line per request on stdin, `--provider`, `--model`, `--slow`, `--json` and help. Keep the five CLI provider IDs (`openrouter`, `vercel`, `custom`, `ollama`, `chatgpt`), standalone built-ins and environment-based credential lookup. Write final answers to stdout, progress/errors to stderr, and structured status/action/mark/done/error events in JSON mode. Exit codes are 0 success, 1 failed/declined, 2 usage/configuration and 130 interruption.

**CLI2.** Bind review to a real controlling terminal with a fresh four-digit approval code. Restore and verify screen/focus before delivery. The Windows CLI has no supported approval terminal. Model typing/keys require readable focus, available in the reference CLI on X11 and Hyprland. Reject unavailable operations before dispatch. On X11 disclose whole-root capture across displays. Report marks as events. CLI does not record/copy screen regions, replay workflows, select numbered targets or start a voice session. Ctrl+C cancels the current request and a second interrupt can exit. Keep wake/speech and SYS broker authorization in the desktop app for this release. See [CLI examples and platform details](docs/cli.md).

## 8. Approvals, privacy and stored data

Default desktop review covers model clicks, typing, most shortcuts, recording and copying a screen region. Model navigation keys, scrolling, moving and opening known apps may run directly. Keep **Ask for sensitive actions**, **Ask for clicks only** and **Never ask**, with the exceptions in sections 4–5. The review shows the actual proposed input, verifies the target again just before dispatch and expires after 24 seconds in the reference. Switching provider or changing custom root restores default review. Changing provider can also disable automatic listening. A physical takeover pauses pending input even when prompts are reduced.

Preserve the reference model instructions to describe the effect and await explicit confirmation before sending, purchasing, deleting, publishing or committing. Enforce high-impact SYS decisions in local code independently of what the model says. The baseline desktop route excludes credential entry, running terminal commands and changing security settings. The review keyboard shortcut is Ctrl+Shift+Enter on Windows/Linux or Cmd+Shift+Enter on Mac when registered, and exists only while the review panel is visible.

Support Sensitive, Standard and Controller pointer tolerance. Retain the platform defaults, per-action movement checks, bounded slow drift while awaiting a model and hard stop on deliberate movement. Preserve input lock and release checks around keyboard-based approval. A press in the bar or audio played by the assistant must be incapable of confirming a review. A stale control ID, an unrelated animation, an empty screenshot or an uncertain native invocation must never trigger a second click.

| Data | Storage, recipient and lifetime |
| --- | --- |
| Wake frames and voice playback | Local volatile buffers. Discard wake audio continuously and release pending speech on Stop. No pre-activation audio or greeting goes to a provider. Store voice/device preferences only. |
| Mic and shared screen | Disclose route, active period and affected screen. Local Whisper keeps command audio on the machine. A cloud clip/stream follows the selected route. End streams on Stop, Settings, lock and cancellation. The selected local MiniCPM server can create temporary media on disk. |
| Credentials | Main process only. Use Electron safeStorage and an available encrypted OS backend. Refuse plaintext key saving on unsupported Linux storage. Strip provider key variables from helper/launched-app environments. Keep per-provider credentials isolated and remove on request. |
| Settings and workflows | Per-user settings, custom instructions and workflow templates are local. Keep secrets out of plaintext preferences. Preserve compatible legacy values and defaults. Workflow inputs, private control IDs and raw screen/audio do not belong in saved templates. |
| Screen control hints | Sharing is opt-in. Limit outbound hints to filtered role, label and normalized center for eligible visible controls. Keep native IDs, window handles, field values and titles local. Treat all screen text as untrusted data. |
| Captures, files and history | Screenshots replace clipboard contents. Recordings go to a user-visible file. Label capture and external sharing separately. File inventory stays local, and file reads transmitted to a cloud service require the dedicated disclosure step. Clear transient sessions on account switch. |
| Application updates | Check the configured public release feed manually or on an opted-in daily schedule. Ask before downloading and again before restart. Verify digests and available package signatures. The rebuilt app needs its own release identity, feed and signing credentials before production updates are enabled. |

## 9. Architecture and integration points

| Component | Responsibility and interface |
| --- | --- |
| Electron main process | Own lifecycle, preferences, credentials, shortcuts, tray, provider clients, capability decisions and cancellation. Route typed and recognized commands into the same dispatcher. Use isolated renderers, sandbox, restrictive content policy and narrow direction-specific IPC. |
| Bar, overlay and review renderers | Bar owns input, settings, status and captions. Overlay renders marks without accepting clicks. Review uses its own preload and a one-time request tied to the reviewed action. Neither the model nor the bar may synthesize approval. |
| Audio supervisor (new) | `arm`, `disarm`, `wakeDetected`, `utteranceReady`, `speakFinal`, `cancel`. Attach session/turn IDs. Own microphone and speaker lifetime across all providers. Feed the wake worker while idle and the selected speech route after activation. Return {state, reason, device} for the UI. |
| Dispatcher | Match local command, numbers, workflow, authorized system operation, then model request as applicable. Reserve malformed local command families. Prepare and validate the full batch before executing. Return a final answer, action result, approval request, cancellation or explicit error. |
| Desktop executor | OS-specific observation/input drivers, focus and takeover guard, target verification, OCR worker pool, capture lifecycle, overlay and clipboard restoration. Keep native handles in the local process. Model clients receive only allowed observations and results. |
| System operation broker (new) | Resolve semantic intents to typed SYS operations and canonical targets. Preview, re-check, dispatch and produce per-item outcomes. Isolate an OS-authorized privileged helper to the single approved operation. Reuse the same Stop controller and review ownership as the desktop executor. |
| Provider clients and speech output | Keep keys and vendor protocols behind adapters. Each adapter declares input, output, streaming, screen and tool support. Forward finalized text to the common local speaker once per active voice turn. Deliver UI status independently of speech. |
| Packaging | Maintain separate source and installed app paths, native libraries, optional per-OS helpers and signed release verification. Bundle redistributable wake assets and license notices or provision assets before onboarding declares offline readiness. |

**Data path for a first command.** Microphone → local wake detector → local greeting → command audio → local transcription → command matcher → authorized OS driver → verified result → bar and local speaker. For a screen question, the dispatcher substitutes the selected vision client after the command matcher. For a file operation, it substitutes the local broker. In all three cases losing the session invalidates every downstream callback.

## 10. Build, distribution and project materials

Use the reference Node 24/npm build, dependency lock, CommonJS modules, Electron, platform-native input, bundled OCR data and WebSocket transport as the reproducible starting point. Document each new speech engine, model size, offline availability, hardware/OS requirement and redistribution license in the clone. Retain MIT attribution for reused source and the existing credits for assets and third-party materials. Keep private signing material outside the source tree.

| Area | Deliverable |
| --- | --- |
| Build and CI | From a reviewed checkout run `node scripts/check-lockfile.js`, `npm ci --ignore-scripts`, `npm run check`, `npm run smoke` and `npm run pack -- --publish never`. Preserve the repository dependency audit, locked package source/integrity checks, platform matrix, simulated certificates and packaged-byte verification. Use Xvfb for Linux graphical smoke tests. |
| Packages | Windows x64 signed NSIS installer and ZIP including native module/DLL verification. macOS arm64 signed/notarized DMG and ZIP. Linux x64 AppImage and tar.gz, including the portal helper and Omarchy binding. Preserve platform update support, manual release-page fallback for archives/source and checksums for distributed artifacts. |
| User documentation | Recreate setup, commands, provider choice, local services, live voice, latency, privacy, costs, CLI, Linux/compositor setup, translations and troubleshooting. Add a wake/voice walkthrough, permission-revocation/Stop guide and examples for full access. Keep supported, experimental and proposed features labeled in the published docs. |
| Demo and benchmark material | Preserve synthetic desktop scenes, shopping/recipe and desktop demo assets, voice fixtures, scoring/replay, example screenshots, captions, cost calculator, timing/pointing results and how to reproduce them. Keep the site, interactive explainer, preview generation, wallpaper gallery and attribution. Add a reproducible “hello batman” demonstration with a transcript. |
| Project operations | Retain contribution guidance, governance, roadmap, security reporting, agent/contributor rules, ownership, issue/PR templates, dependency updates and read-only CI. Feature parity is measured against the pinned build. Roadmap proposals and open issue reports are evidence for regression testing, not proof a fix has shipped. |

## 11. Acceptance and measurement

Run desktop tests in a disposable user profile with synthetic screens, sample files and fake providers. Run the wake/greeting tests with a real microphone and speaker as well as looped audio. Publish the Windows version, CPU, microphone, output device, room/noise condition, model versions, sample counts, median and p95. The following numbers are proposed targets for the rebuild, not existing Opensky measurements.

| Test | Pass condition |
| --- | --- |
| T01. Offline first interaction | Fresh Windows profile, local assets provisioned, network disconnected. Enable hands-free mode, hide bar, say the exact wake phrase, hear the exact greeting once, say “open calculator,” observe one launch and one spoken outcome. Repeat after restart with the configured login setting. |
| T02. Wake quality | At least 95 of 100 intentional wakes detected in the quiet desk test with at least five speakers. Report headset and laptop-mic results separately. In eight hours of ordinary non-trigger speech/media, at most one unintended activation. Report noisy-room results separately. |
| T03. Latency and interruption | On the recorded reference PC, p95 from end of wake phrase to first audible greeting ≤1 second over 100 warm trials. Report cold start separately. Local Stop silences output within 300 ms p95. No queued desktop step may begin after cancellation is observed. |
| T04. Audio routing and echo | Verify no off-device mic/screen traffic during Waiting, including when a live provider is selected. Replay the greeting and a reply containing “hello batman” through the test speakers 100 times. No self-wake, self-approval, duplicate action or extra TTS. Test a single-breath wake+command, interruption mid-reply and two rapid activations. |
| T05. Lifecycle | Exercise Off, login, wake-at-login, manual launch, quiet timeout, hide/show, Settings, sleep, lock, unlock, device removal and provider failure. Verify expected mic/screen/speaker ownership at each transition. Stop while a connection is opening, recover and complete a new request. |
| T06. Accessibility and control | With mic unavailable, finish onboarding, type, number controls, review/cancel and Stop using the keyboard. With output unavailable, complete the same request with captions. Verify Chinese script choice, non-Latin typing, visible status and preserved input focus. |
| T07. Desktop targeting | Change window, change display scale, move the target during review, introduce an unrelated animation and simulate controller drift. Verify no wrong-window input, no duplicate click and clear reporting of uncertain results. Run the native platform control tests and graphical smoke fixtures. |
| T08. Workflows and local commands | Exercise every parser/phrase fixture and workflow management command. Replay a parameterized workflow, switch away from the checked window, then verify subsequent steps never execute. Verify reserved malformed commands and exact fast paths do not go to a provider. |
| T09. Provider routes | For each row in section 6, exercise configured/missing credentials, valid request, unsupported modality, structured result, cancellation and recoverable failure as applicable. Count outbound hosts, images and audio chunks. Verify no fallback billing, secret leakage, action from partial JSON or duplicate speech. |
| T10. Full-access files | In a disposable tree, search, create, edit, copy, rename, move and recycle. Test spaces, Unicode, ambiguous names, cross-volume transfer, overwrite denial, partial failure, path changed after review, mid-task Stop and undo where supported. A declined action changes zero items. |
| T11. Full-access OS | Launch a newly installed app beyond the built-in list. Open a settings page, perform a supported change, deny an elevation prompt and complete an approved scoped operation. Verify revocation blocks the next operation and the helper exits. Confirm which requests require a person at the OS prompt. |
| T12. Data and disclosure | Inspect saved preferences, workflows, logs, crash output, child environments and temporary media with synthetic secrets. Verify local data rules and host allowlists. Test file disclosure consent independently from control-name sharing and model action approval. |
| T13. CLI and release | Exercise all CLI exit codes, terminal approval/cancellation, JSON events and unsupported-operation errors. Install and launch each advertised archive/installer; test update accept, decline, digest mismatch and manual fallback. Validate packaged native files, wake assets and offline speech on a clean machine. |

## 12. Work sequence and definition of done

1. **Establish baseline.** Freeze the reference commit, run its offline suite and synthetic desktop smoke tests, then record behavior and known platform gaps. Use the source index below when assigning owners. Each test-file link carries its individual named cases into the parity checklist.
2. **Ship the Windows voice loop.** Implement A1–A3, integrate tray/Settings/Stop, and pass T01–T06 with a real speaker and mic and an offline local command. This is the first owner-usable build.
3. **Deliver owner system access.** Implement SYS1–SYS6 with scoped permissions, previews and verifiable outcomes. Pass T10–T12 before calling the product full-access.
4. **Restore the full Opensky surface.** Complete UI1–UI7, CMD1–CMD7, the desktop tool, all section 6 adapters, upstream approval modes and CLI1–CLI2. Run reference regressions together with T07–T09. Apply platform exceptions in section 7.
5. **Release.** Pass native and packaged verification on each advertised platform; finish documentation, sample data, licenses, migration notes and evidence for T01–T13. Mark each requirement as passed, blocked with its reason, or unavailable on a documented platform. An item with no evidence remains open. Windows voice completion alone does not establish cross-platform parity.

## 13. Source and test coverage index

Each file below belongs to the pinned reference tree. Follow its link for the exact aliases, native implementation, test cases, build configuration or asset. Grouping conveys the rebuild responsibility. Files outside the application, including release metadata, translated guides, demo inputs and benchmark records, are included so they can be accounted for during handoff.

**Inventory total:** 390 tracked files, including all 68 application files and 63 test files and fixtures. The index uses relative links so it works from this checkout.

### UI1–UI6 · desktop lifecycle, launcher, windows, settings and IPC

- [bar-bounds.js](app/bar-bounds.js) · [bar.html](app/bar.html) · [bar.js](app/bar.js) · [login.js](app/login.js) · [main.js](app/main.js)
- [permissions.js](app/permissions.js) · [preload.js](app/preload.js) · [setup-guide.js](app/setup-guide.js) · [setup.js](app/setup.js) · [style.css](app/style.css)
- [visibility.js](app/visibility.js)

### UI7 · languages and exact phrases

- [i18n.js](app/i18n.js) · [languages.js](app/languages.js) · [phrases.json](app/phrases.json)

### A3 and section 6 · audio capture, transcription and conversational follow-ups

- [audio.js](app/audio.js) · [conversation.js](app/conversation.js) · [local-services.js](app/local-services.js) · [speech.js](app/speech.js)

### Section 6 · provider selection, model clients, protocols and local vision

- [chat-completions.js](app/chat-completions.js) · [chat-stream.js](app/chat-stream.js) · [codex.js](app/codex.js) · [deepseek.js](app/deepseek.js) · [gateway-url.js](app/gateway-url.js)
- [gemini-wire.js](app/gemini-wire.js) · [gemini.js](app/gemini.js) · [local-vision.js](app/local-vision.js) · [minicpm.js](app/minicpm.js) · [openrouter.js](app/openrouter.js)
- [providers.js](app/providers.js) · [realtime.js](app/realtime.js) · [trustedrouter.js](app/trustedrouter.js) · [vercel.js](app/vercel.js)

### CMD1–CMD7 · grammar, workflow storage and replay

- [commands.js](app/commands.js) · [shortcuts.js](app/shortcuts.js) · [workflows.js](app/workflows.js)

### CMD4–CMD6 · screen marks, OCR and label layout

- [label-worker.js](app/label-worker.js) · [label.css](app/label.css) · [label.js](app/label.js) · [overlay.html](app/overlay.html) · [overlay.js](app/overlay.js)
- [pointing.js](app/pointing.js)

### CMD5–CMD6 and section 8 · accessible controls, targeting and one-time review

- [guard.js](app/controls/guard.js) · [linux.js](app/controls/linux.js) · [mac.js](app/controls/mac.js) · [map.js](app/controls/map.js) · [numbers.js](app/controls/numbers.js)
- [platform.js](app/controls/platform.js) · [review-preload.js](app/controls/review-preload.js) · [review.css](app/controls/review.css) · [review.html](app/controls/review.html) · [review.js](app/controls/review.js)
- [windows.js](app/controls/windows.js) · [worker.js](app/controls/worker.js)

### Sections 4 and 7 · OS input, desktop detection and clipboard

- [gnome-portal.py](app/gnome-portal.py) · [gnome.js](app/gnome.js) · [input-guard.js](app/input-guard.js) · [linux.js](app/linux.js) · [native.js](app/native.js)
- [paste.js](app/paste.js) · [wayland.js](app/wayland.js) · [windows-apps.js](app/windows-apps.js)

### CLI1–CLI2 · terminal interface, capture, approval and target binding

- [approve.js](app/headless/approve.js) · [capture.js](app/headless/capture.js) · [cli.js](app/headless/cli.js) · [open.js](app/headless/open.js) · [runner.js](app/headless/runner.js)
- [target.js](app/headless/target.js) · [opensky-cli.js](bin/opensky-cli.js)

### Section 8 · updates

- [updates.js](app/updates.js)

### T01–T06 · UI, setup, login, localization and audio regression fixtures

- [bar-bounds.test.js](test/bar-bounds.test.js) · [bar-preview.test.js](test/bar-preview.test.js) · [early-transcription.test.js](test/early-transcription.test.js) · [i18n.test.js](test/i18n.test.js) · [languages.test.js](test/languages.test.js)
- [login.test.js](test/login.test.js) · [onboarding.test.js](test/onboarding.test.js) · [preload.test.js](test/preload.test.js) · [window-lifecycle.test.js](test/window-lifecycle.test.js)

### T07–T08 · command, workflow, focus, native control and clipboard tests

- [control-guard.test.js](test/control-guard.test.js) · [blue.jpg](test/fixtures/blue.jpg) · [circle-blue.jpg](test/fixtures/circle-blue.jpg) · [circle-green.jpg](test/fixtures/circle-green.jpg) · [circle-red.jpg](test/fixtures/circle-red.jpg)
- [red.jpg](test/fixtures/red.jpg) · [gnome-pointer.py](test/gnome-pointer.py) · [gnome.test.js](test/gnome.test.js) · [input-guard.test.js](test/input-guard.test.js) · [keyboard-approval.test.js](test/keyboard-approval.test.js)
- [linux-controls.test.js](test/linux-controls.test.js) · [linux.test.js](test/linux.test.js) · [mac-controls.test.js](test/mac-controls.test.js) · [numbers.test.js](test/numbers.test.js) · [paste.test.js](test/paste.test.js)
- [pointing-pool.test.js](test/pointing-pool.test.js) · [shortcuts.test.js](test/shortcuts.test.js) · [typed-command.test.js](test/typed-command.test.js) · [wayland.test.js](test/wayland.test.js) · [windows-apps.test.js](test/windows-apps.test.js)
- [windows-controls.test.js](test/windows-controls.test.js) · [windows-extended-keys.test.js](test/windows-extended-keys.test.js) · [workflows.test.js](test/workflows.test.js)

### T09 and T12 · provider, conversation, streaming and credential tests

- [chat-completions.test.js](test/chat-completions.test.js) · [chat-stream.test.js](test/chat-stream.test.js) · [codex-environment.test.js](test/codex-environment.test.js) · [codex-protocol.test.js](test/codex-protocol.test.js) · [conversation.test.js](test/conversation.test.js)
- [core.test.js](test/core.test.js) · [custom-gateway.test.js](test/custom-gateway.test.js) · [deepseek.test.js](test/deepseek.test.js) · [gemini.test.js](test/gemini.test.js) · [local-services.test.js](test/local-services.test.js)
- [local-vision.test.js](test/local-vision.test.js) · [local.test.js](test/local.test.js) · [minicpm.test.js](test/minicpm.test.js) · [ollama.test.js](test/ollama.test.js) · [provider-environment.test.js](test/provider-environment.test.js)
- [realtime.test.js](test/realtime.test.js) · [subscription.test.js](test/subscription.test.js) · [trustedrouter.test.js](test/trustedrouter.test.js) · [vercel.test.js](test/vercel.test.js)

### T13 · headless mode and release regression tests

- [headless-approve.test.js](test/headless-approve.test.js) · [headless-capture.test.js](test/headless-capture.test.js) · [headless-cli.test.js](test/headless-cli.test.js) · [headless-runner.test.js](test/headless-runner.test.js) · [lockfile.test.js](test/lockfile.test.js)
- [updates.test.js](test/updates.test.js) · [verify-sources.test.js](test/verify-sources.test.js) · [verify-windows.ps1](test/verify-windows.ps1)

### Sections 10–11 · demo, timing and cost regression tests

- [benchmarks.test.js](test/benchmarks.test.js) · [costs.test.js](test/costs.test.js) · [demo.test.js](test/demo.test.js) · [desktop-demo.test.js](test/desktop-demo.test.js)

### Sections 10–12 · build, dependency, smoke and package verification tools

- [check-dependencies.js](scripts/check-dependencies.js) · [check-lockfile.js](scripts/check-lockfile.js) · [smoke-controls.js](scripts/smoke-controls.js) · [smoke-wayland.js](scripts/smoke-wayland.js) · [smoke-workflows.js](scripts/smoke-workflows.js)
- [smoke.js](scripts/smoke.js) · [start.js](scripts/start.js) · [test-windows-launch.ps1](scripts/test-windows-launch.ps1) · [verify-mac.sh](scripts/verify-mac.sh) · [verify-package.js](scripts/verify-package.js)
- [verify-sources.js](scripts/verify-sources.js) · [verify-windows.ps1](scripts/verify-windows.ps1)

### Sections 6, 7 and 11 · voice, language, local-provider and live test tools

- [check-chatgpt.js](scripts/check-chatgpt.js) · [check-gemini.js](scripts/check-gemini.js) · [check-gnome.js](scripts/check-gnome.js) · [check-languages.js](scripts/check-languages.js) · [check-local.js](scripts/check-local.js)
- [check-scroll.js](scripts/check-scroll.js) · [synthetic-speech.js](scripts/synthetic-speech.js)

### Sections 10–11 · demo production, assets, measurements and publication tools

- [assets.js](scripts/assets.js) · [costs.js](scripts/costs.js) · [demo-previews.js](scripts/demo-previews.js) · [figures.js](scripts/figures.js) · [pointing.js](scripts/pointing.js)
- [post.js](scripts/post.js) · [results.js](scripts/results.js) · [screenshots.js](scripts/screenshots.js) · [shopping-gif.js](scripts/shopping-gif.js)

### Sections 3, 7 and 10 · app assets and platform packaging

- [icon.png](assets/icon.png) · [icon.svg](assets/icon.svg) · [tray.png](assets/tray.png) · [entitlements.mac.plist](packaging/entitlements.mac.plist) · [opensky.lua](packaging/omarchy/opensky.lua)

### Section 10 · reference demos, synthetic scenes, sample runs and scoring

- [README.md](demo/README.md) · [cut.json](demo/cut.json) · [finish.py](demo/finish.py) · [report.cjs](demo/report.cjs) · [run.cjs](demo/run.cjs)
- [scene.css](demo/scene.css) · [scene.html](demo/scene.html) · [scene.js](demo/scene.js) · [score.py](demo/score.py) · [voice.py](demo/voice.py)

### Section 10 · recorded desktop demo and production sources

- [README.md](demo/desktop/README.md) · [build.sh](demo/desktop/build.sh) · [cut.html](demo/desktop/cut.html) · [cut.json](demo/desktop/cut.json) · [music.py](demo/desktop/music.py)
- [render.cjs](demo/desktop/render.cjs) · [run.json](demo/desktop/run.json) · [studio.py](demo/desktop/studio.py) · [voice.py](demo/desktop/voice.py) · [wallpapers.cpp](demo/desktop/wallpapers.cpp)

### Section 11 · demo result records

- [astra-fast.json](demo/results/astra-fast.json) · [cues.json](demo/results/cues.json) · [gemini-3.8-live.json](demo/results/gemini-3.8-live.json) · [gemini-4-live.json](demo/results/gemini-4-live.json) · [openrouter.json](demo/results/openrouter.json)
- [qwen-local.json](demo/results/qwen-local.json)

### Sections 10–11 · benchmark data, screenshots and reproducibility guides

- [README.md](docs/benchmarks/README.md) · [gemini.jsonl](docs/benchmarks/gemini.jsonl) · [gemma3-4b.jsonl](docs/benchmarks/gemma3-4b.jsonl) · [minicpm-saver-repeat.jsonl](docs/benchmarks/minicpm-saver-repeat.jsonl) · [minicpm-saver.jsonl](docs/benchmarks/minicpm-saver.jsonl)
- [minicpm-start.jsonl](docs/benchmarks/minicpm-start.jsonl) · [minicpm-warm.jsonl](docs/benchmarks/minicpm-warm.jsonl) · [overlay.jsonl](docs/benchmarks/overlay.jsonl) · [qwen-2b-480.jsonl](docs/benchmarks/qwen-2b-480.jsonl) · [qwen-2b-640.jsonl](docs/benchmarks/qwen-2b-640.jsonl)
- [qwen-4b-480.jsonl](docs/benchmarks/qwen-4b-480.jsonl) · [qwen-4b-640.jsonl](docs/benchmarks/qwen-4b-640.jsonl) · [qwen3-vl-2b.jsonl](docs/benchmarks/qwen3-vl-2b.jsonl) · [qwen3-vl-4b-repeat.jsonl](docs/benchmarks/qwen3-vl-4b-repeat.jsonl) · [qwen3-vl-4b.jsonl](docs/benchmarks/qwen3-vl-4b.jsonl)
- [qwen3-vl-8b.jsonl](docs/benchmarks/qwen3-vl-8b.jsonl) · [command.png](docs/benchmarks/screenshots/command.png) · [connect.png](docs/benchmarks/screenshots/connect.png) · [gemini.png](docs/benchmarks/screenshots/gemini.png) · [listening.png](docs/benchmarks/screenshots/listening.png)
- [openrouter.png](docs/benchmarks/screenshots/openrouter.png) · [permissions.png](docs/benchmarks/screenshots/permissions.png) · [preferences.png](docs/benchmarks/screenshots/preferences.png) · [scroll-chatgpt.jsonl](docs/benchmarks/scroll-chatgpt.jsonl) · [scroll-local.jsonl](docs/benchmarks/scroll-local.jsonl)
- [studio-qwen4-saver.jsonl](docs/benchmarks/studio-qwen4-saver.jsonl) · [studio-qwen4.jsonl](docs/benchmarks/studio-qwen4.jsonl) · [whisper-languages.json](docs/benchmarks/whisper-languages.json) · [whisper-repeat.jsonl](docs/benchmarks/whisper-repeat.jsonl) · [whisper.jsonl](docs/benchmarks/whisper.jsonl)
- [whisper.md](docs/benchmarks/whisper.md)

### UI7 and section 10 · localized installation and usage guides

- [README.md](docs/languages/README.md) · [af.md](docs/languages/af.md) · [ak.md](docs/languages/ak.md) · [am.md](docs/languages/am.md) · [ar.md](docs/languages/ar.md)
- [az.md](docs/languages/az.md) · [bg.md](docs/languages/bg.md) · [bn.md](docs/languages/bn.md) · [ca.md](docs/languages/ca.md) · [cs.md](docs/languages/cs.md)
- [da.md](docs/languages/da.md) · [de.md](docs/languages/de.md) · [el.md](docs/languages/el.md) · [es.md](docs/languages/es.md) · [et.md](docs/languages/et.md)
- [fa.md](docs/languages/fa.md) · [fi.md](docs/languages/fi.md) · [fil.md](docs/languages/fil.md) · [fr.md](docs/languages/fr.md) · [gu.md](docs/languages/gu.md)
- [ha.md](docs/languages/ha.md) · [he.md](docs/languages/he.md) · [hi.md](docs/languages/hi.md) · [hr.md](docs/languages/hr.md) · [hu.md](docs/languages/hu.md)
- [id.md](docs/languages/id.md) · [ig.md](docs/languages/ig.md) · [it.md](docs/languages/it.md) · [ja.md](docs/languages/ja.md) · [kk.md](docs/languages/kk.md)
- [kn.md](docs/languages/kn.md) · [ko.md](docs/languages/ko.md) · [ln.md](docs/languages/ln.md) · [lt.md](docs/languages/lt.md) · [lv.md](docs/languages/lv.md)
- [mg.md](docs/languages/mg.md) · [ml.md](docs/languages/ml.md) · [mr.md](docs/languages/mr.md) · [ms.md](docs/languages/ms.md) · [nb.md](docs/languages/nb.md)
- [ne.md](docs/languages/ne.md) · [nl.md](docs/languages/nl.md) · [ny.md](docs/languages/ny.md) · [om.md](docs/languages/om.md) · [pa.md](docs/languages/pa.md)
- [pl.md](docs/languages/pl.md) · [pt-BR.md](docs/languages/pt-BR.md) · [pt.md](docs/languages/pt.md) · [ro.md](docs/languages/ro.md) · [ru.md](docs/languages/ru.md)
- [rw.md](docs/languages/rw.md) · [sk.md](docs/languages/sk.md) · [sl.md](docs/languages/sl.md) · [sn.md](docs/languages/sn.md) · [so.md](docs/languages/so.md)
- [sr-Latn.md](docs/languages/sr-Latn.md) · [sr.md](docs/languages/sr.md) · [st.md](docs/languages/st.md) · [sv.md](docs/languages/sv.md) · [sw.md](docs/languages/sw.md)
- [ta.md](docs/languages/ta.md) · [te.md](docs/languages/te.md) · [th.md](docs/languages/th.md) · [tr.md](docs/languages/tr.md) · [uk.md](docs/languages/uk.md)
- [ur.md](docs/languages/ur.md) · [uz.md](docs/languages/uz.md) · [vi.md](docs/languages/vi.md) · [wo.md](docs/languages/wo.md) · [xh.md](docs/languages/xh.md)
- [yo.md](docs/languages/yo.md) · [yue.md](docs/languages/yue.md) · [zh-Hant.md](docs/languages/zh-Hant.md) · [zh.md](docs/languages/zh.md) · [zu.md](docs/languages/zu.md)

### UI1–UI6 · reference UI screenshots

- [approval.png](docs/screenshots/approval.png) · [choose.png](docs/screenshots/choose.png) · [command.png](docs/screenshots/command.png) · [connect.png](docs/screenshots/connect.png) · [custom.png](docs/screenshots/custom.png)
- [gemini.png](docs/screenshots/gemini.png) · [languages.png](docs/screenshots/languages.png) · [listening.png](docs/screenshots/listening.png) · [minicpm.png](docs/screenshots/minicpm.png) · [openrouter-neon.png](docs/screenshots/openrouter-neon.png)
- [openrouter.png](docs/screenshots/openrouter.png) · [permissions.png](docs/screenshots/permissions.png) · [preferences.png](docs/screenshots/preferences.png) · [studio.png](docs/screenshots/studio.png) · [suggestion.png](docs/screenshots/suggestion.png)
- [vercel.png](docs/screenshots/vercel.png)

### Section 10 · captioned demo media and previews

- [local.mp4](docs/demo/local.mp4) · [local.vtt](docs/demo/local.vtt) · [opensky.gif](docs/demo/opensky.gif) · [opensky.mp4](docs/demo/opensky.mp4) · [opensky.vtt](docs/demo/opensky.vtt)
- [poster.jpg](docs/demo/poster.jpg) · [replay.jpg](docs/demo/replay.jpg) · [replay.mp4](docs/demo/replay.mp4) · [replay.vtt](docs/demo/replay.vtt) · [shopping-preview.jpg](docs/demo/shopping-preview.jpg)
- [shopping.jpg](docs/demo/shopping.jpg) · [shopping.mp4](docs/demo/shopping.mp4) · [shopping.vtt](docs/demo/shopping.vtt) · [stargazing-preview.jpg](docs/demo/stargazing-preview.jpg) · [stargazing.jpg](docs/demo/stargazing.jpg)
- [stargazing.mp4](docs/demo/stargazing.mp4) · [stargazing.vtt](docs/demo/stargazing.vtt)

### Section 10 · interactive engineering article and diagrams

- [README.md](docs/inside-opensky/README.md) · [checkbox.svg](docs/inside-opensky/checkbox.svg) · [cover.png](docs/inside-opensky/cover.png) · [explorer.js](docs/inside-opensky/explorer.js) · [index.html](docs/inside-opensky/index.html)
- [live.svg](docs/inside-opensky/live.svg) · [pointing.svg](docs/inside-opensky/pointing.svg) · [post.css](docs/inside-opensky/post.css) · [routes.svg](docs/inside-opensky/routes.svg)

### Section 10 · wallpaper gallery and assets

- [Daybreak.jpg](docs/wallpapers/Daybreak.jpg) · [Eclipse.jpg](docs/wallpapers/Eclipse.jpg) · [Orbit.jpg](docs/wallpapers/Orbit.jpg) · [Tidal.jpg](docs/wallpapers/Tidal.jpg) · [icon.svg](docs/wallpapers/icon.svg)
- [index.html](docs/wallpapers/index.html)

### Sections 4, 6, 7 and 11 · command, setup, cost and performance manuals

- [cli.md](docs/cli.md) · [commands.md](docs/commands.md) · [costs.md](docs/costs.md) · [fast-voice.md](docs/fast-voice.md) · [latency.md](docs/latency.md)
- [linux.md](docs/linux.md) · [local.md](docs/local.md)

### Section 10 · public site, visual assets and indexing

- [.nojekyll](docs/.nojekyll) · [banner.png](docs/banner.png) · [banner.svg](docs/banner.svg) · [icon.svg](docs/icon.svg) · [index.html](docs/index.html)
- [llms.txt](docs/llms.txt) · [site.css](docs/site.css) · [sitemap.xml](docs/sitemap.xml) · [skyline.svg](docs/skyline.svg) · [social.png](docs/social.png)
- [social.svg](docs/social.svg) · [voice-paths.svg](docs/voice-paths.svg)

### Section 10 · project ownership, issue intake, CI and release workflows

- [CODEOWNERS](.github/CODEOWNERS) · [bug.yml](.github/ISSUE_TEMPLATE/bug.yml) · [config.yml](.github/ISSUE_TEMPLATE/config.yml) · [proposal.yml](.github/ISSUE_TEMPLATE/proposal.yml) · [PULL_REQUEST_TEMPLATE.md](.github/PULL_REQUEST_TEMPLATE.md)
- [copilot-instructions.md](.github/copilot-instructions.md) · [dependabot.yml](.github/dependabot.yml) · [ci.yml](.github/workflows/ci.yml) · [linux-downloads.yml](.github/workflows/linux-downloads.yml) · [verify-downloads.yml](.github/workflows/verify-downloads.yml)

### Sections 1 and 10 · manifests, repository configuration and stewardship

- [.editorconfig](.editorconfig) · [.gitattributes](.gitattributes) · [.gitignore](.gitignore) · [.npmrc](.npmrc) · [.prettierignore](.prettierignore)
- [AGENTS.md](AGENTS.md) · [CLAUDE.md](CLAUDE.md) · [CONTRIBUTING.md](CONTRIBUTING.md) · [GEMINI.md](GEMINI.md) · [GOVERNANCE.md](GOVERNANCE.md)
- [LICENSE](LICENSE) · [README.md](README.md) · [ROADMAP.md](ROADMAP.md) · [SECURITY.md](SECURITY.md) · [package-lock.json](package-lock.json)
- [package.json](package.json)

