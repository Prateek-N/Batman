# Batman

Batman is a Windows x64 desktop assistant built from scratch in C#. The command bar, tray app, voice session, command dispatcher, file operations and model clients live in this repository. Windows supplies desktop input, accessibility, speech recognition and speech synthesis.

## Run Batman

On Windows 10 or 11 x64 with .NET Framework 4.8, open **Windows PowerShell** in the checkout.

```powershell
.\scripts\build.ps1 -Test
.\out\Batman.exe
```

The build uses the Windows .NET Framework compiler and assemblies. You can also extract the **Batman-windows-x64** build artifact from GitHub Actions. Run `Batman.exe` for portable use. The included `install.ps1` installs the binaries and a Start menu shortcut for the current user. This is an unsigned development build.

### First conversation

1. Type `open calculator` and press Enter to try the local command path.
2. Choose **Enable hello batman**. Use an installed English Windows desktop speech recognizer, an offline voice, and the default Windows microphone and output device.
3. Say **hello batman**. Batman speaks **hello what i can do for you today** once.
4. Say **open calculator**. Batman asks Windows to launch Calculator and speaks the launch result. The same phrase also works as **hello batman open calculator**.
5. Say **go to sleep** to return to the wake phrase. **Stop listening**, the **Stop** button, or tray **Stop** ends capture. During playback use Stop or Esc. The microphone is closed during speech output.

**Listen** starts a command session directly. Voice commands time out after 15 seconds of silence. **Settings** controls the installed voice, rate, volume, spoken replies, file access, provider, start at login, and wake at login. The last two settings are independent. Closing the bar hides it. Open it from the tray or use the registered shortcut shown there. Choose **Quit** from the tray to exit.

## Commands

| Request | Result |
| --- | --- |
| `open calculator`, `open notes`, `open downloads`, `open sound settings` | Launch a built-in Windows target. |
| `open installed app chrome` | Resolve a registered desktop executable from Windows App Paths and review its full path before launch. Requires local system access. |
| `show numbers`, `click 2`, `hide numbers` | Number eligible buttons in the last active application. Review and invoke a current button once. Numbers expire after 20 seconds. |
| `point to the Search button`, `label Look here` | Mark a unique accessible button or show a temporary label at the pointer. |
| `page down`, `new tab`, `find on page`, `scroll down`, `press primary+a` | Review the requested input. Batman restores and checks the target before dispatch. |
| `type A literal sentence` | Enter single-line Unicode text in a focused Notepad or Word document after review. |
| `screenshot` | Copy the primary screen to the clipboard after approval. |
| `find in downloads "invoice"` | List up to 50 matching immediate children of Downloads. |
| `read file "C:\Work\notes.txt"` | Display a local text file up to 64 KB after review. File contents stay out of narration. |
| `create folder "C:\Work\Drafts"` | Review and create a new folder inside an existing parent. |
| `copy file "C:\Work\notes.txt" to "D:\Archive\notes.txt"` | Review exact paths, stage the copy, verify its SHA-256 digest and publish to a new destination. |
| `move file "C:\Work\a.txt" to "D:\Archive\a.txt"` | Move a file. Across fixed drives the source is retired after the verified copy commits. |
| `rename file "C:\Work\a.txt" to "C:\Work\b.txt"` | Rename an existing file to an unused path. |
| `save workflow morning ["open notes","wait","open calculator"]` | Save 1–8 built-in launch, clock, help or wait steps locally. Use `run workflow morning`, `list workflows` and `delete workflow morning`. |
| `ask What is a leap year?`, `screen What does this message mean?` | Request one model answer, optionally with one primary-screen image. Select a provider and model in Settings first. |

File operations use fixed local drives, verify directory components, reject reparse points and reserve the source file across review. Existing destinations are preserved. Settings and workflow definitions live in `%LOCALAPPDATA%\BatmanAssistant`. Stored API keys use Windows per-user DPAPI and are bound to the configured API root. The app starts with its microphone off unless the user has enabled wake at login and Windows launched it at sign-in.

### Model connections

- **Local Ollama** uses the installed model ID in Settings. The client checks local model metadata at `127.0.0.1:11434` and checks vision capability before requesting an image. [Ollama chat API](https://docs.ollama.com/api/chat)
- **OpenRouter**, **Vercel AI Gateway**, **DeepSeek** and **OpenAI-compatible** use single-turn Chat Completions. Enter a model ID and key in Settings. Custom roots accept HTTPS or HTTP on a loopback IP. Batman shows the destination, model and data for approval before each request. API keys can be replaced or removed in Settings. [OpenRouter API](https://openrouter.ai/docs/api/reference/overview) · [Vercel AI Gateway](https://vercel.com/docs/ai-gateway/sdks-and-apis/openai-chat-completions) · [DeepSeek API](https://api-docs.deepseek.com/)

Provider answers are display text. Voice sessions can read the final answer locally. The user controls each screen capture. Neither wake audio nor command audio is sent to a model.

## Command line and packaging

```powershell
.\out\batman-cli.exe --help
.\out\batman-cli.exe --json "what time is it"
'what day is it', 'open calculator' | .\out\batman-cli.exe
.\out\Batman.exe --stop
.\scripts\package.ps1
```

The CLI supports the fixed local app, folder, settings, time and date commands. The package command builds and tests the executables, creates a portable ZIP in `out`, and writes its SHA-256 checksum. GitHub Actions builds the same archive on Windows.

## Verification and project scope

```powershell
.\scripts\build.ps1 -Test
.\out\Batman.Tests.exe --speech
```

The base suite uses temporary files, synthetic credentials, fake model replies and a real command-bar window. The optional speech check uses Windows synthesis to create WAV files and the installed English recognizer to decode them. It exercises the standalone wake phrase, command and combined phrase without opening a microphone.

[Implementation status](STATUS.md) tracks the outstanding requirements and verification. [clone.md](clone.md) is the original product brief. Its reference-project file inventory is historical context. Batman builds exclusively from the source under `src`.
