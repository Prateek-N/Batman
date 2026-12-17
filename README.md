# Batman

Batman is a Windows x64 desktop assistant built from scratch in C#. The command bar, tray app, voice session, command dispatcher, file operations and model clients live in this repository. Windows supplies desktop input, accessibility and speech recognition. The bundled Kokoro model speaks English replies offline.

## Run Batman

On Windows 10 or 11 x64 with .NET Framework 4.8, open **Windows PowerShell** in the checkout.

```powershell
.\scripts\build.ps1 -Test
.\out\Batman.exe
```

The first build uses the Windows .NET Framework compiler, `curl.exe` and `tar.exe`. It downloads about 141 MB from GitHub Releases and NuGet. [The voice setup script](scripts/voice.ps1) checks SHA-256 hashes and reuses local files in `out` on later builds. Model files and binaries stay out of Git.

You can also extract the **Batman-windows-x64** build artifact from GitHub Actions. Keep the DLLs and `kokoro` folder beside `Batman.exe`. The included `install.ps1` installs the app, voice pack and a Start menu shortcut for the current user. This is an unsigned development build.

### First conversation

1. Type `open calculator` and press Enter to try the local command path.
2. Choose **Enable hello batman**. Use an installed English Windows desktop speech recognizer, an offline voice, and the default Windows microphone and output device.
3. Say **hello batman**. Batman speaks **hello what i can do for you today** once.
4. Say **open calculator**. Batman asks Windows to launch Calculator, looks for a visible Calculator window in your session and speaks the result. You can also say **hello batman open calculator** in one breath.
5. Say **go to sleep** to return to the wake phrase. **Stop listening**, the **Stop** button, or tray **Stop** ends capture. During playback use Stop or Esc. The microphone is closed during speech output.

Choose **Use text only** to type without microphone capture. **Try the voice** plays the greeting locally. **Listen** starts a command session directly. The command window times out after 15 seconds. **Settings** controls the installed voice, rate, volume, spoken replies, local system access and provider. Starting in the tray at login has a separate opt-in for the microphone. Closing the bar hides it. Open it from the tray or use the registered shortcut shown there. Choose **Quit** from the tray to exit.

### Choose a voice

Open **Settings → Offline voice**, pick a voice and click **Try the voice**. Adjust volume and speech rate, then choose **Save**. Changes apply only to Batman. A saved Windows voice stays selected after an upgrade.

| Voice | Sound |
| --- | --- |
| Kokoro · Batman | Default for new profiles. Fenrir lowered two semitones with a slower delivery, bass boost and soft saturation. This is an original effect with no actor recordings or voice cloning. |
| Kokoro · Adam, Fenrir or Michael | Each model voice without the Batman effects. |
| Windows default voice or an installed voice | Uses Windows desktop speech synthesis. |

Kokoro runs on the CPU without Python, a server or an API key. The first preview can take several seconds. Enabling the wake phrase prepares the fixed greeting in memory. Other speech is generated as needed and discarded after playback. Kokoro word highlighting uses estimated timing. **Stop preview** cancels a sample, and **Stop** or **Esc** cancels an assistant reply. An in-progress inference may finish in the background after Stop. Its audio is discarded.

Check **Logs** for the selected voice and time to first audio. If the voice pack is missing, Batman logs the failure and tries Windows speech. Re-extract the complete ZIP or rerun the build to repair missing files. See [voice sources and licenses](VOICE-NOTICES.md).

## Troubleshoot voice commands

Select **Listen** to test a command directly. Watch the input name and level meter while you speak. The blue line shows partial words, then the final transcript and recognition score. Batman highlights each word of its own reply during playback. If recognition fails, the bar gives one silent retry and ends the turn after the second miss.

| What you see | What to check |
| --- | --- |
| The meter stays flat | Open **Settings → Windows sound devices**. Select your preferred input, check its mute switch and choose **Listen** again. |
| **Rejected** or **No match** | Windows declined the audio. Try a short phrase after the bar says Listening. |
| **Uncertain** | The score fell below Batman’s threshold. A fixed launch phrase needs 45%, ordinary dictation and other commands need 65%, and wake detection needs 78%. |
| Correct words but no app | Open **Logs** to see whether the command matched, Windows accepted the launch, or lookup failed. Try typing the same command to isolate the launcher. |

**Logs** opens live, timestamped diagnostics for the recognizer, microphone peaks, retries, command routing, launch results and speech output. Choose **Copy logs**, **Open folder** or **Clear logs** there. Turn off **Save local diagnostics** to stop logging. The current log is `%LOCALAPPDATA%\BatmanAssistant\voice.log`. One previous file is kept when it reaches 256 KiB. Logs include recognized built-in command names. Audio, free-form transcripts, file contents and model replies stay out of these logs.

## Commands

| Request | Result |
| --- | --- |
| `open calculator`, `open notes`, `open downloads`, `open sound settings` | Launch a built-in Windows target. |
| `please open Google Chrome`, `launch Edge`, `start VS Code`, `open Word`, `open Excel`, `open browser` | Resolve a registered app or the default browser. |
| `open ChatGPT`, `open Claude`, `open Cursor`, `open Clock`, `open Teams` | Launch a known Windows application ID when installed. |
| `open YouTube`, `open Google` | Open the corresponding website in the default browser. |
| `open installed app chrome` | Resolve a registered desktop executable from Windows App Paths and review its full path before launch. Requires local system access. |
| `show numbers`, `click 2`, `hide numbers` | Number eligible buttons in the last active application. Review and invoke a current button once. Numbers expire after 20 seconds. |
| `point to the Search button`, `label Look here` | Mark a unique accessible button or show a temporary label at the pointer. |
| `page down`, `new tab`, `find on page`, `scroll down`, `press primary+a` | Review the requested input. Batman restores and checks the target before dispatch. |
| `type A literal sentence` | Enter single-line Unicode text in a focused Notepad or Word document after review. |
| `screenshot` | Copy the primary screen to the clipboard after approval. |
| `find in downloads "invoice"` | List up to 50 matching immediate children of Downloads. |
| `read file "C:\Work\notes.txt"` | Display a local text file up to 64 KB after review. File contents stay out of narration. |
| `edit file "C:\Work\notes.txt"` | Open the local editor for a UTF-8 .txt file up to 64 KB. Review the new contents before saving. The original is saved beside it with a `.batman-backup` suffix. Move an existing backup before the next edit. |
| `recycle file "C:\Work\notes.txt"`, `restore file "C:\Work\notes.txt"` | Batman uses a reversible rename in the same folder. Recycle adds `.batman-recycled` to the filename. Restore takes the original path and refuses collisions. |
| `mouse speed`, `set mouse speed 10`, `undo mouse speed` | Read the Windows pointer speed, review a change from 1 to 20 or undo the latest change if the setting still matches. |
| `system history`, `clear system history` | Show or clear up to 100 local receipts with time, action and outcome. Locking the desktop clears the receipts and setting undo state. |
| `create folder "C:\Work\Drafts"` | Review and create a new folder inside an existing parent. |
| `copy file "C:\Work\notes.txt" to "D:\Archive\notes.txt"` | Review exact paths, stage the copy, verify its SHA-256 digest and publish to a new destination. |
| `move file "C:\Work\a.txt" to "D:\Archive\a.txt"` | Move a file. Across fixed drives the source is retired after the verified copy commits. |
| `rename file "C:\Work\a.txt" to "C:\Work\b.txt"` | Rename an existing file to an unused path. |
| `save workflow morning ["open notes","wait","open calculator"]` | Save 1–8 local steps. Use `run workflow morning`, `list workflows` and `delete workflow morning`. |
| `save workflow find-text ["find on page","type {{query}}"]` | Run with `run workflow find-text with ferry tickets` or `run workflow find-text with {"query":"ferry tickets"}`. Batman reviews each input and checks the active window. Browser typing requires an English Find field in Chrome, Edge or Firefox. |
| `ask What is a leap year?`, `screen What does this message mean?` | Request one model answer, optionally with one primary-screen image. Select a provider and model in Settings first. |

Enable **Local system access** in Settings for files, registered apps and pointer settings. Use **Allow once** or Ctrl+Shift+Enter in the focused review dialog. Reviews expire after 24 seconds. File operations use fixed local drives, reject reparse points and reserve the source across review. Copies and cross-drive moves skip files with additional NTFS streams. [Windows mouse speed settings](https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-systemparametersinfow)

Settings and workflow definitions live in `%LOCALAPPDATA%\BatmanAssistant`. Runtime workflow values stay in memory. Stored API keys use Windows per-user DPAPI and are bound to the configured API root. The app starts with its microphone off unless the user has enabled wake at login and Windows launched it at sign-in.

### Model connections

- **Local Ollama** uses the installed model ID in Settings. The client checks local model metadata at `127.0.0.1:11434` and checks vision capability before requesting an image. [Ollama chat API](https://docs.ollama.com/api/chat)
- **OpenRouter**, **Vercel AI Gateway**, **DeepSeek** and **OpenAI-compatible** use single-turn Chat Completions. Enter a model ID and key in Settings. Custom roots accept HTTPS or HTTP on a loopback IP. Batman shows the destination, model and data for approval before each request. API keys can be replaced or removed in Settings. [OpenRouter API](https://openrouter.ai/docs/api/reference/overview) · [Vercel AI Gateway](https://vercel.com/docs/ai-gateway/sdks-and-apis/openai-chat-completions) · [DeepSeek API](https://api-docs.deepseek.com/)

Provider answers are display text. Voice sessions can read the final answer locally. The user controls each screen capture. Neither wake audio nor command audio is sent to a model.

## Command line and packaging

```powershell
.\out\batman-cli.exe --help
.\out\batman-cli.exe --json "what time is it"
.\out\batman-cli.exe --provider ollama --model llama3.2 "ask What is a leap year?"
'what day is it', 'open calculator' | .\out\batman-cli.exe
.\out\Batman.exe --stop
.\scripts\package.ps1
```

The CLI runs built-in commands locally. Only explicit `ask` requests send text to the provider and model selected on the command line. The provider options are `ollama`, `openrouter` (`OPENROUTER_API_KEY`), `vercel` (`AI_GATEWAY_API_KEY`), `deepseek` (`DEEPSEEK_API_KEY`) and `custom` (`BATMAN_CUSTOM_ROOT`). For a custom key, set `BATMAN_CUSTOM_KEY` and bind `BATMAN_CUSTOM_KEY_ROOT` to the complete API root including its trailing slash.

The package command builds and tests the executables, creates a portable ZIP in `out`, and writes its SHA-256 checksum. GitHub Actions builds the same archive on Windows.

## Verification and project scope

```powershell
.\scripts\build.ps1 -Test
.\out\Batman.Tests.exe --speech
.\out\Batman.Tests.exe --speech --voice-desktop
```

The base suite uses temporary files, synthetic credentials, fake model replies, real Kokoro synthesis and a real command-bar window. Add `--samples` to the test executable to export the four greeting WAVs beside it. Use `--playback` to test silent audio, highlights and cancellation on a connected output device. The optional speech check uses Windows synthesis to create WAV files and the installed English recognizer to decode them. The desktop voice test uses synthesized input, writes two temporary Kokoro speech outputs, launches Calculator and issues a spoken Stop. Use `--cross-volume` when the repository and TEMP are on different fixed drives.

[Implementation status](STATUS.md) tracks the outstanding requirements and verification. [clone.md](clone.md) is the original product brief. Its reference-project file inventory is historical context. Batman builds exclusively from the source under `src`.
