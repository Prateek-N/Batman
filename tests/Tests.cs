using System;
using System.Collections.Generic;
using System.Text;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Speech.Recognition;
using System.Speech.Synthesis;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace Batman
{
    internal static class Tests
    {
        static int passed, failed;
        static string scratch;
        static void Check(bool condition, string description)
        {
            if (!condition) throw new Exception(description);
        }
        static void Case(string name, Action run)
        {
            try { run(); passed++; Console.WriteLine("PASS " + name); }
            catch (Exception ex) { failed++; Console.Error.WriteLine("FAIL " + name + "\n" + ex); }
        }
        static void Throws<T>(Action run) where T : Exception
        {
            try { run(); } catch (T) { return; }
            throw new Exception("Expected " + typeof(T).Name);
        }
        [STAThread]
        public static int Main(string[] args)
        {
            scratch = Path.Combine(Path.GetTempPath(), "batman-tests-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(scratch); Storage.Root = Path.Combine(scratch, "preferences");
            try
            {
                if (args.Contains("--missing-pack"))
                {
                    Case("Missing voice pack falls back to Windows speech", VoiceTests.MissingPack);
                    return failed == 0 ? 0 : 1;
                }
                Case("Whole-phrase local routing and launch failures", Commands);
                Case("Spoken launch aliases and confidence boundaries", LaunchPhrases);
                Case("Voice log redaction, rotation, disable and clear", Diagnostics);
                Case("Wake, one greeting, single-breath tail and stale callbacks", Wake);
                Case("Sleep, full Stop, timeout and unclear speech", Lifecycle);
                Case("Stop retires a task even if its provider completes late", Cancellation);
                Case("Speech and microphone faults preserve captions and typed input", Faults);
                Case("Store and replay validated workflows", Workflow);
                Case("Parameter binding, input review and interrupted workflows", Parameters);
                if (args.Contains("--cross-volume")) Case("Verified move across two fixed drives", CrossVolume);
                Case("File review, Unicode, collisions and cancellation", FileCommands);
                Case("Recoverable file edits, recycling, restore and named stream handling", Recovery);
                Case("System access, setting review, undo and private session receipts", SystemOperations);
                Case("Reject alternate streams, relative paths and device names", Paths);
                Case("Local model preflight, image consent and final answers", Chat);
                Case("API root validation and per-user credential isolation", Credentials);
                Case("Gateway URL, bearer key, completed and truncated responses", ModelGateway);
                Case("Tray window starts in text mode and closes cleanly", Window);
                Case("Kokoro voices, processing, settings and cancellation", () => VoiceTests.Render(args.Contains("--samples")));
                if (args.Contains("--playback")) Case("Silent Windows playback, word positions and Stop", VoiceTests.Playback);
                if (args.Contains("--speech"))
                {
                    Case("Installed offline recognizer reads synthesized wake and command audio", Speech);
                    Case("Quiet speech and silence through the Windows command grammar", QuietSpeech);
                }
                if (args.Contains("--voice-desktop")) Case("Hidden bar, acoustic wake, audible WAV replies, Calculator window and spoken Stop",
                    () => VoiceDesktop.Exercise(scratch));
            }
            finally { Directory.Delete(scratch, true); }
            Console.WriteLine(passed + " passed, " + failed + " failed.");
            return failed == 0 ? 0 : 1;
        }
        static void Commands()
        {
            string target = null;
            foreach (string cmd in Desktop.Commands)
            {
                try { Check(Desktop.Execute(cmd, p => target = p) != null, cmd); }
                catch (FileNotFoundException)
                {
                    Check(cmd == "open browser" || SpokenCommands.Programs.ContainsKey(cmd.Substring(5)), "Missing built-in " + cmd);
                }
            }
            Desktop.Execute("  Open   Calculator ", p => target = p);
            Check(target == Path.Combine(Environment.SystemDirectory, "calc.exe"), "Wrong Calculator target");
            Check(Desktop.Execute("don't open calculator", p => { throw new Exception(); }) == null, "Substring matched");
            Throws<IOException>(() => Desktop.Execute("open calculator", p => { throw new IOException(); }));
        }
        static void LaunchPhrases()
        {
            Check(SpokenCommands.Canonical("Could you please open the calculator?") == "open calculator", "Polite phrase");
            Check(SpokenCommands.Canonical("Launch Google Chrome for me") == "open chrome", "Browser alias");
            Check(SpokenCommands.Canonical("open visual studio code") == "open vs code", "Editor alias");
            Check(SpokenCommands.Canonical("Start file explorer please") == "open files", "Files alias");
            foreach (var words in new[] { "don't open chrome", "never launch calculator", "open chrome then click", "open cmd.exe" })
                Check(!SpokenCommands.IsLaunch(words) && Desktop.Execute(words, p => { throw new Exception(); }) == null, words);
            Check(WindowsAudio.Threshold(false, true, "open Chrome") < 0.60f, "Launch too strict");
            Check(WindowsAudio.Threshold(false, false, "open Chrome") == 0.65f, "Dictation threshold changed");
            Check(WindowsAudio.Threshold(false, true, "click 2") == 0.65f, "Other action threshold changed");
            Check(WindowsAudio.Threshold(true, true, "hello batman open calculator") == 0.78f, "Wake threshold changed");
            var f = new Fixture();
            f.Session.Manual();
            f.Audio.Reject();
            f.Audio.Heard("please launch the calculator");
            Check(f.Requests.SequenceEqual(new[] { "open calculator" }), "Retry failed to route once");
        }
        static void Diagnostics()
        {
            var log = new VoiceLog();
            log.Clear();
            foreach (string words in new[] { "ask private-token", "open private-token", "type private-token", "hello batman private-token" })
                log.Write(VoiceLog.Command(words));
            log.Write(VoiceLog.Command("please open google chrome"));
            string records = log.Read();
            Check(!records.Contains("private-token") && records.Contains("open chrome"), "Raw dictation in log");
            log.Enabled = false;
            log.Write("hidden");
            Check(log.Read() == records, "Opt out failed");
            log.Enabled = true;
            for (int i = 0; i < 3; i++) log.Write(new string('x', 262144));
            Check(!log.Read().Contains("open chrome"), "Rotation failed");
            log.Clear();
            Check(log.Read() == "", "Clear failed");
        }
        sealed class FakeAudio : IAudio
        {
            public Action<string> Heard, Failed;
            public Action Reject, Done;
            public readonly List<string> Said = new List<string>();
            public void Reset() { Heard = null; Done = null; }
            public void Listen(bool wake, Action<string> heard, Action reject, Action<string> failed)
            { Heard = heard; Reject = reject; Failed = failed; }
            public void Speak(string text, Action finished, Action<string> failed)
            { Said.Add(text); Done = finished; Failed = failed; }
            public void Dispose() { }
        }
        sealed class Fixture
        {
            public FakeAudio Audio = new FakeAudio();
            public Session Session;
            public List<string> Requests = new List<string>();
            public string Caption;
            public Fixture()
            {
                Session = new Session(Audio, (cmd, voice, token) => { Requests.Add(cmd); return Task.FromResult(new Reply("Done")); },
                    s => {}, text => Caption = text, () => true);
            }
        }
        static void Wake()
        {
            var f = new Fixture(); f.Session.Arm();
            var staleWake = f.Audio.Heard;
            staleWake("hello batman open calculator"); staleWake("hello batman");
            Check(f.Audio.Said.SequenceEqual(new[] { Desktop.Greeting }), "Duplicate or incorrect greeting");
            var playback = f.Audio.Done; playback(); playback();
            Check(f.Requests.SequenceEqual(new[] { "open calculator" }), "Duplicated/lost command tail");
            Check(f.Audio.Said.SequenceEqual(new[] { Desktop.Greeting, "Done" }), "Duplicate reply");
            f.Audio.Done(); Check(f.Session.State == Phase.Listening, "No follow-up session");
            f.Session.Submit("open notes", false);
            Check(f.Audio.Said.Count == 2 && f.Session.State == Phase.Waiting, "Typed narration");
        }
        static void Lifecycle()
        {
            var f = new Fixture(); f.Session.Arm(); f.Audio.Heard("hello batman"); f.Audio.Done();
            f.Audio.Reject();
            Check(f.Session.State == Phase.Listening && f.Audio.Said.Count == 1, "Retry spoke over the next attempt");
            f.Audio.Reject(); Check(f.Session.State == Phase.Waiting, "Second miss");
            f.Session.Manual(); f.Session.Timeout(); Check(f.Session.State == Phase.Waiting, "Timeout");
            f.Session.Manual(); f.Audio.Heard("go to sleep"); Check(f.Session.State == Phase.Waiting, "Sleep");
            f.Audio.Heard("hello batman"); var stale = f.Audio.Done; f.Session.Stop(); stale();
            Check(f.Session.State == Phase.Off && !f.Session.Armed, "Stale greeting rearmed");
        }
        static void Cancellation()
        {
            var audio = new FakeAudio(); var pending = new TaskCompletionSource<Reply>(); string caption = "";
            CancellationToken captured = CancellationToken.None;
            var session = new Session(audio, (cmd, voice, token) => { captured = token; return pending.Task; },
                state => {}, s => caption = s, () => true);
            session.Submit("test", true); session.Stop(); pending.SetResult(new Reply("private"));
            Check(captured.IsCancellationRequested && caption == "" && audio.Said.Count == 0, "Late provider answer");
        }
        static void Faults()
        {
            var f = new Fixture(); f.Session.Arm(); f.Audio.Failed("missing microphone");
            Check(f.Session.State == Phase.Off && f.Caption.Contains("microphone"), "Mic recovery");
            f.Session.Manual(); f.Audio.Heard("test"); f.Audio.Failed("missing speaker");
            Check(f.Caption.Contains("Done") && f.Caption.Contains("speaker"), "Lost caption");
            f.Session.Submit("help", false); Check(f.Caption == "Done", "Text unavailable");
        }
        static void Workflow()
        {
            var launches = new List<string>();
            Func<string,Reply> run = s => Workflows.Run(s, false, launches.Add, CancellationToken.None).GetAwaiter().GetResult();
            Check(run("save workflow morning [\"open calculator\",\"invalid\"]").Text.Contains("1 to 8"), "Invalid batch accepted");
            run("save workflow morning [\"open calculator\",\"wait\",\"open notes\"]");
            Check(run("list workflows").Text == "morning", "Lost definition");
            Check(run("run workflow morning").Text == "Completed 3 steps." && launches.Count == 2, "Replay");
            var cts = new CancellationTokenSource();
            var task = Workflows.Run("run workflow morning", true, launches.Add, cts.Token); cts.Cancel();
            Throws<OperationCanceledException>(() => task.GetAwaiter().GetResult());
            Check(launches.Count == 3, "Dispatched after Stop");
            run("delete workflow morning"); Check(run("list workflows").Text.Contains("No saved"), "Delete");
        }
        static void Parameters()
        {
            var sent = new List<string>();
            Func<string,bool,string> input = delegate(string step, bool finding)
            {
                sent.Add(step);
                return finding ? "Changed window" : null;
            };
            Func<string,Reply> run = command => Workflows.Run(command, false, sent.Add, CancellationToken.None, input).GetAwaiter().GetResult();
            run("save workflow find-text [\"find on page\",\"type {{query}}\",\"open calculator\"]");
            run("run workflow find-text");
            run("run workflow find-text with {\"query\":\"bad\\nline\"}");
            Check(sent.Count == 0, "Bad workflow arguments dispatched an early step");
            Check(run("run workflow find-text with ferry tickets").Text.Contains("Changed window"), "Target loss ignored");
            Check(sent.SequenceEqual(new[] { "find on page", "type ferry tickets" }), "Unexpected dependent action");
            sent.Clear();
            run("save workflow message [\"type {{name}} {{other}}\"]");
            run("run workflow message with {\"name\":\"{{other}}\", \"other\":\"Bill $1!\"}");
            Check(sent.SequenceEqual(new[] { "type {{other}} Bill $1!" }), "Values must be literal");
            string file = File.ReadAllText(Path.Combine(Storage.Root, "workflows.json"));
            Check(!file.Contains("ferry tickets") && !file.Contains("Bill"), "Arguments leaked to disk");
        }
        static void CrossVolume()
        {
            string root = Path.GetFullPath("out");
            Check(Path.GetPathRoot(root) != Path.GetPathRoot(scratch), "Use a working drive different from TEMP.");
            string source = Path.Combine(scratch, "transfer.txt");
            string dest = Path.Combine(root, "test-" + Guid.NewGuid().ToString("N") + ".txt");
            string content = new string('x', 300000) + " end";
            File.WriteAllText(source, content);
            try
            {
                var result = Files.Run("move file \"" + source + "\" to \"" + dest + "\"", true,
                    details => details.Contains(source) && details.Contains(dest), CancellationToken.None).GetAwaiter().GetResult();
                Check(!File.Exists(source) && File.ReadAllText(dest) == content, result.Text);
            }
            finally { if (File.Exists(dest)) File.Delete(dest); }
        }
        static void FileCommands()
        {
            string folder = Path.Combine(scratch, "旅行"), source = Path.Combine(scratch, "note.txt");
            string dest = Path.Combine(folder, "note copy.txt");
            string make = "create folder \"" + folder + "\"";
            Func<string,bool,Reply> run = (cmd, allow) => Files.Run(cmd, true, detail => allow, CancellationToken.None).GetAwaiter().GetResult();
            Check(Files.Run(make, false, d => true, CancellationToken.None).Result.Text.Contains("Enable"), "Permission bypass");
            run(make, false); Check(!Directory.Exists(folder), "Created after decline");
            run(make, true); Check(Directory.Exists(folder), "Creation");
            File.WriteAllText(source, "tést");
            Check(run("read file \"" + source + "\"", true).Private, "File contents eligible for voice");
            string copy = "copy file \"" + source + "\" to \"" + dest + "\"";
            run(copy, false); Check(!File.Exists(dest), "Copied after decline");
            run(copy, true); Check(File.ReadAllText(dest) == "tést", "Content mismatch");
            Check(run(copy, true).Text.Contains("already exists"), "Overwrite");
            string renamed = dest + ".renamed";
            string rename = "rename file \"" + dest + "\" to \"" + renamed + "\"";
            run(rename, false); Check(File.Exists(dest), "Renamed after decline");
            run(rename, true); Check(!File.Exists(dest) && File.ReadAllText(renamed) == "tést", "Handle-bound rename");
            var cts = new CancellationTokenSource();
            Throws<OperationCanceledException>(() => Files.Run(copy, true, d => { cts.Cancel(); return true; }, cts.Token).GetAwaiter().GetResult());
            Check(!File.Exists(dest), "Cancelled copy committed");
        }
        static void Recovery()
        {
            string path = Path.Combine(scratch, "edit.txt");
            string quoted = "\"" + path + "\"";
            File.WriteAllText(path, "original", Encoding.UTF8);
            Func<string,bool,Reply> run = (verb, allow) => Files.Run(verb + " file " + quoted, true,
                prompt => allow || prompt.StartsWith("Open this file"), CancellationToken.None,
                (name, text) => text + " edited").GetAwaiter().GetResult();
            run("edit", false);
            Check(File.ReadAllText(path) == "original" && !File.Exists(path + ".batman-backup"), "Declined edit persisted");
            run("edit", true);
            Check(File.ReadAllText(path) == "original edited" && File.ReadAllText(path + ".batman-backup") == "original", "Edit or backup");
            run("recycle", false); Check(File.Exists(path), "Declined recycle persisted");
            run("recycle", true); Check(!File.Exists(path) && File.Exists(path + ".batman-recycled"), "Recoverable rename");
            File.WriteAllText(path, "collision");
            run("restore", true); Check(File.ReadAllText(path) == "collision", "Restore overwrote a different file");
            File.Delete(path);
            run("restore", true); Check(File.ReadAllText(path) == "original edited", "Restore");
            string dest = path + ".copy";
            using (var handle = LocalPath.CreateFile(path + ":extra", 0x40000000, 0, IntPtr.Zero, 1, 0x80, IntPtr.Zero))
                Check(!handle.IsInvalid, "Could not create a named stream");
            var result = Files.Run("copy file " + quoted + " to \"" + dest + "\"", true, d => true, CancellationToken.None).Result;
            Check(result.Text.Contains("additional data streams") && !File.Exists(dest), "Dropped a named stream");
        }
        static void SystemOperations()
        {
            int speed = 7;
            var system = new SystemAccess(() => speed, v => speed = v);
            Func<string,bool,bool,Reply> run = (cmd, enabled, approve) =>
                system.Run(cmd, enabled, detail => approve, null, CancellationToken.None).GetAwaiter().GetResult();
            run("set mouse speed 12", false, true);
            run("set mouse speed 12", true, false);
            run("set mouse speed 30", true, true);
            Check(speed == 7, "Denied, invalid or disabled operation ran");
            run("set mouse speed 12", true, true);
            Check(speed == 12, "Approved change");
            run("undo mouse speed", true, true);
            Check(speed == 7, "Undo failed");
            run("create folder \"" + Path.Combine(scratch, "private-folder") + "\"", true, false);
            string history = run("system history", true, false).Text;
            Check(history.Contains("Cancelled") && history.Contains("Completed") && !history.Contains("private-folder"), "Receipt disclosure");
            run("clear system history", true, false);
            Check(!run("system history", true, false).Text.Contains("Completed"), "History retained");
        }
        static void Paths()
        {
            foreach (var path in new[] { @"C:\NUL.txt", @"C:\tmp\..\file", @"C:\tmp\file:stream", @"\\server\share\x", "relative", @"C:\file." })
                Throws<IOException>(() => { using (var entry = new LocalPath(path)) { } });
        }
        sealed class ScriptedServer : HttpMessageHandler
        {
            public string Metadata = "{\"model_info\":{\"format\":\"gguf\"},\"capabilities\":[\"vision\"]}";
            public int Chats;
            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
            {
                bool chat = request.RequestUri.AbsolutePath == "/api/chat";
                Check(request.RequestUri.Host == "127.0.0.1", "Wrong destination");
                if (chat) Chats++;
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(chat ?
                    "{\"done\":true,\"message\":{\"content\":\"final text\"}}" : Metadata) });
            }
        }
        static void Chat()
        {
            var server = new ScriptedServer();
            using (var client = new LocalChat(server))
            {
                Func<string,Func<string>,Reply> ask = (model, capture) => client.Ask(model, "question", capture, CancellationToken.None).GetAwaiter().GetResult();
                Check(ask("test", () => null).Text.Contains("cancelled") && server.Chats == 0, "Image sent without consent");
                Check(ask("test", () => "synthetic-image").Text == "final text" && server.Chats == 1, "Final answer");
                server.Metadata = "{\"remote_model\":\"hosted\",\"model_info\":{\"x\":1}}";
                ask("test", null); ask("test-cloud", null); Check(server.Chats == 1, "Cloud route accepted");
            }
        }
        static void Window()
        {
            using (var window = new Bar(false))
            {
                IntPtr handle = window.Handle;
                window.Show(); Application.DoEvents();
                Check(handle != IntPtr.Zero && window.Visible, "Command bar failed to open");
                var button = window.Controls.OfType<TableLayoutPanel>().Single().Controls.OfType<FlowLayoutPanel>()
                    .SelectMany(row => row.Controls.OfType<Button>()).Single(control => control.Text == "Logs");
                button.PerformClick();
                Application.DoEvents();
                var viewer = window.OwnedForms.OfType<LogWindow>().Single();
                Check(viewer.Controls.OfType<TextBox>().Single().Text.Contains("started"), "Voice log window is empty");
                viewer.Close();
                window.FullStop(); window.Hide();
            }
            SynchronizationContext.SetSynchronizationContext(null);
        }
        sealed class FakeGateway : HttpMessageHandler
        {
            public string Finish = "stop";
            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
            {
                Check(request.RequestUri.AbsoluteUri == "https://example.com/private/v1/chat/completions", "Custom path lost");
                Check(request.Headers.Authorization.ToString() == "Bearer synthetic", "Wrong token");
                var body = new { choices = new[] { new { finish_reason = Finish, message = new { content = "open calculator" } } } };
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) {
                    Content = new StringContent(new System.Web.Script.Serialization.JavaScriptSerializer().Serialize(body))
                });
            }
        }
        static void ModelGateway()
        {
            var server = new FakeGateway();
            using (var client = new Gateway(server))
            {
                var root = Connections.Root("OpenAI-compatible", "https://example.com/private/v1");
                Func<Reply> ask = () => client.Ask(root, "test", "synthetic", "example", null, CancellationToken.None).GetAwaiter().GetResult();
                Check(ask().Text == "open calculator", "Provider text lost");
                server.Finish = "length";
                Throws<IOException>(() => ask());
            }
        }
        static void Credentials()
        {
            foreach (string root in new[] { "http://example.com", "https://u:p@example.com", "https://example.com/?token", "https://example.com/#fragment" })
                Throws<ArgumentException>(() => Connections.Root("OpenAI-compatible", root));
            Uri first = Connections.Root("OpenAI-compatible", "http://127.0.0.1:9000/v1");
            Uri second = Connections.Root("OpenAI-compatible", "http://127.0.0.1:9000/other");
            Connections.SaveKey(first, "synthetic-secret");
            Check(Connections.ReadKey(first) == "synthetic-secret" && Connections.ReadKey(second) == "", "Credential isolation");
            Check(!File.ReadAllText(Path.Combine(Storage.Root, "credentials.json")).Contains("synthetic-secret"), "Unencrypted storage");
            Connections.SaveKey(first, ""); Check(Connections.ReadKey(first) == "", "Removal");
        }
        static void QuietSpeech()
        {
            var info = WindowsAudio.EnglishRecognizer();
            string wav = Path.Combine(scratch, "quiet.wav");
            using (var synth = new SpeechSynthesizer())
            {
                synth.Volume = 15;
                synth.SetOutputToWaveFile(wav);
                synth.Speak("open calculator");
            }
            using (var engine = new SpeechRecognitionEngine(info))
            {
                engine.LoadGrammar(WindowsAudio.MakeGrammar(info.Culture, false));
                engine.LoadGrammar(new DictationGrammar { Weight = 0.2f, Name = "dictation" });
                engine.SetInputToWaveFile(wav);
                var result = engine.Recognize(TimeSpan.FromSeconds(4));
                Check(result != null && SpokenCommands.Canonical(result.Text) == "open calculator" &&
                    result.Confidence >= WindowsAudio.Threshold(false, result.Grammar.Name == "commands", result.Text),
                    "Quiet launch failed");
                var format = new System.Speech.AudioFormat.SpeechAudioFormatInfo(16000,
                    System.Speech.AudioFormat.AudioBitsPerSample.Sixteen, System.Speech.AudioFormat.AudioChannel.Mono);
                using (var silence = new MemoryStream(new byte[32000]))
                {
                    engine.SetInputToAudioStream(silence, format);
                    Check(engine.Recognize(TimeSpan.FromSeconds(2)) == null, "Silence triggered a command");
                }
            }
        }
        static void Speech()
        {
            var info = WindowsAudio.EnglishRecognizer();
            Check(info != null, "Install a Windows English recognizer for this test.");
            using (var synth = new SpeechSynthesizer())
            foreach (var text in new[] { Desktop.Wake, "open calculator", "hello batman open calculator",
                "please open google chrome", "open file explorer", "launch notepad", "open visual studio code", "open microsoft edge" })
            {
                string wav = Path.Combine(scratch, "speech.wav");
                synth.SetOutputToWaveFile(wav); synth.Speak(text); synth.SetOutputToNull();
                using (var engine = new SpeechRecognitionEngine(info))
                {
                    bool wake = text.StartsWith(Desktop.Wake); engine.LoadGrammar(WindowsAudio.MakeGrammar(info.Culture, wake));
                    engine.SetInputToWaveFile(wav);
                    var result = engine.Recognize(TimeSpan.FromSeconds(5));
                    Check(result != null && SpokenCommands.Canonical(result.Text) == SpokenCommands.Canonical(text) &&
                        result.Confidence >= WindowsAudio.Threshold(wake, true, text),
                        "Missed " + text + (result == null ? " (rejected)" : " heard " + result.Text + " " + result.Confidence));
                }
            }
        }
    }
}
