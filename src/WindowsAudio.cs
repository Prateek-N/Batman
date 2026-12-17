using System;
using System.Globalization;
using System.Linq;
using System.Speech.Recognition;
using System.Speech.Synthesis;
using System.Windows.Forms;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;

namespace Batman
{
    internal class WindowsAudio : IAudio
    {
        readonly Control owner;
        readonly Preferences settings;
        SpeechRecognitionEngine mic;
        SpeechSynthesizer speaker;
        CancellationTokenSource narration;
        public VoiceLog Log;
        public Action<string> Transcript;
        public Action<int> Level;
        public Action SpeechStarted;
        public Action<int,int> SpokenWord;
        int peak;
        bool capturingCommand;
        [DllImport("winmm.dll")]
        static extern int waveInMessage(IntPtr mapper, uint message, out uint device, out uint flags);
        [DllImport("winmm.dll", CharSet = CharSet.Unicode)]
        static extern int waveInGetDevCaps(UIntPtr device, out InputCaps caps, int size);
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct InputCaps
        {
            public ushort Manufacturer, Product;
            public uint Version;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string Name;
            public uint Formats;
            public ushort Channels, Reserved;
        }
        public static string DefaultInput()
        {
            const uint preferredInput = 0x2000 + 21;
            uint id, flags;
            InputCaps caps;
            if (waveInMessage(new IntPtr(-1), preferredInput, out id, out flags) != 0 || id == uint.MaxValue ||
                waveInGetDevCaps(new UIntPtr(id), out caps, Marshal.SizeOf(typeof(InputCaps))) != 0)
                return "Windows default input";
            return caps.Name.Length == 31 ? caps.Name.TrimEnd() + "…" : caps.Name;
        }
        public WindowsAudio(Control owner, Preferences settings) { this.owner = owner; this.settings = settings; }
        protected virtual void ConnectInput(SpeechRecognitionEngine engine, bool wakeOnly)
        {
            engine.SetInputToDefaultAudioDevice();
        }
        protected virtual void ConnectOutput(SpeechSynthesizer synth, string text)
        {
            synth.SetOutputToDefaultAudioDevice();
        }
        static GrammarBuilder Options(CultureInfo culture, params string[] phrases)
        {
            return new GrammarBuilder(new Choices(phrases)) { Culture = culture };
        }
        internal static Grammar MakeGrammar(CultureInfo culture, bool wakeOnly)
        {
            var commands = Desktop.Commands.Where(c => !c.StartsWith("open ")).Concat(Input.Phrases).Concat(new[] { "stop", "stop listening", "go to sleep",
                "show numbers", "hide numbers", "scroll up", "scroll down", "screenshot", "what does the message on my screen mean" }).ToArray();
            var launch = new GrammarBuilder { Culture = culture };
            launch.Append(Options(culture, SpokenCommands.Polite), 0, 1);
            launch.Append(Options(culture, SpokenCommands.Openers));
            launch.Append(Options(culture, "the"), 0, 1);
            launch.Append(Options(culture, SpokenCommands.Names));
            launch.Append(Options(culture, "please", "for me"), 0, 1);
            var command = new GrammarBuilder(new Choices(launch, Options(culture, commands))) { Culture = culture };
            var grammar = new GrammarBuilder { Culture = culture };
            if (wakeOnly)
            {
                grammar.Append(Desktop.Wake);
                grammar.Append(command, 0, 1);
            }
            else grammar.Append(command);
            return new Grammar(grammar) { Name = wakeOnly ? "wake" : "commands" };
        }
        internal static RecognizerInfo EnglishRecognizer()
        {
            return SpeechRecognitionEngine.InstalledRecognizers().FirstOrDefault(
                r => r.Culture.TwoLetterISOLanguageName == "en");
        }
        void Post(Action action)
        {
            if (!owner.IsHandleCreated || owner.IsDisposed) return;
            try { owner.BeginInvoke(action); } catch (InvalidOperationException) { }
        }
        internal static float Threshold(bool wake, bool fixedGrammar, string words)
        {
            if (wake) return 0.78f;
            return fixedGrammar && SpokenCommands.IsLaunch(words) ? 0.45f : 0.65f;
        }
        void Trace(string text) { if (Log != null) Log.Write(text); }
        void Caption(string text) { if (Transcript != null) Transcript(text); }
        public void Listen(bool wakeOnly, Action<string> heard, Action rejected, Action<string> failed)
        {
            var info = EnglishRecognizer();
            if (info == null) throw new InvalidOperationException("Install English speech recognition in Windows language settings, or type a command.");
            var engine = new SpeechRecognitionEngine(info);
            mic = engine;
            peak = 0;
            capturingCommand = !wakeOnly;
            engine.LoadGrammar(MakeGrammar(info.Culture, wakeOnly));
            if (!wakeOnly)
            {
                try { engine.LoadGrammar(new DictationGrammar { Weight = 0.2f, Name = "dictation" }); }
                catch (InvalidOperationException ex) { Trace("Dictation unavailable · " + VoiceLog.Error(ex)); }
                var meter = Stopwatch.StartNew();
                int intervalPeak = 0;
                engine.AudioLevelUpdated += delegate(object sender, AudioLevelUpdatedEventArgs e)
                {
                    intervalPeak = Math.Max(intervalPeak, e.AudioLevel);
                    if (meter.ElapsedMilliseconds < 80) return;
                    int value = intervalPeak;
                    intervalPeak = 0;
                    meter.Restart();
                    Post(delegate
                    {
                        if (engine != mic) return;
                        peak = Math.Max(peak, value);
                        if (Level != null) Level(value);
                    });
                };
                engine.AudioSignalProblemOccurred += delegate(object sender, AudioSignalProblemOccurredEventArgs e)
                {
                    var problem = e.AudioSignalProblem;
                    Post(delegate
                    {
                        if (engine != mic) return;
                        Trace("Microphone signal · " + problem);
                        Caption("Microphone · " + problem + " · Check Windows sound settings.");
                    });
                };
                engine.SpeechDetected += delegate
                {
                    Post(delegate
                    {
                        if (engine != mic) return;
                        if (SpeechStarted != null) SpeechStarted();
                        Caption("Hearing speech…");
                    });
                };
                engine.SpeechHypothesized += delegate(object sender, SpeechHypothesizedEventArgs e)
                {
                    string text = e.Result.Text;
                    Post(delegate { if (engine == mic) Caption("Hearing  “" + text + "”"); });
                };
            }
            engine.SpeechRecognized += delegate(object sender, SpeechRecognizedEventArgs e)
            {
                string words = e.Result.Text;
                float confidence = e.Result.Confidence;
                bool fixedGrammar = e.Result.Grammar != null && e.Result.Grammar.Name == "commands";
                Post(delegate
                {
                    if (engine != mic) return;
                    float minimum = Threshold(wakeOnly, fixedGrammar, words);
                    bool accepted = confidence >= minimum;
                    if (wakeOnly && !accepted) return;
                    string source = wakeOnly ? "Wake" : fixedGrammar ? "Command" : "Dictation";
                    string score = confidence.ToString("P0", CultureInfo.InvariantCulture);
                    string decision = accepted ? "accepted" : "below " + minimum.ToString("P0", CultureInfo.InvariantCulture);
                    Trace(source + " · " + VoiceLog.Command(words) + " · " + score + " · " + decision + Signal(wakeOnly));
                    Caption((accepted ? "Heard" : "Uncertain") + "  “" + words + "”  ·  " + score);
                    if (accepted) heard(words); else rejected();
                });
            };
            engine.SpeechRecognitionRejected += delegate(object sender, SpeechRecognitionRejectedEventArgs e)
            {
                if (wakeOnly) return;
                string guess = e.Result == null ? "" : e.Result.Text;
                float score = e.Result == null ? 0 : e.Result.Confidence;
                Post(delegate
                {
                    if (engine != mic) return;
                    string percent = score.ToString("P0", CultureInfo.InvariantCulture);
                    Trace("Windows rejected speech · " + (String.IsNullOrWhiteSpace(guess) ? "no match" :
                        VoiceLog.Command(guess) + " · " + percent) + Signal(false));
                    Caption(String.IsNullOrWhiteSpace(guess) ? "No match · Check the microphone level and try again." :
                        "Rejected  “" + guess + "”  ·  " + percent);
                    rejected();
                });
            };
            engine.RecognizeCompleted += delegate(object sender, RecognizeCompletedEventArgs e)
            {
                Post(delegate
                {
                    if (engine != mic) return;
                    Trace(e.Error == null ? "Recognition ended" : "Recognition failed · " + VoiceLog.Error(e.Error));
                    failed(e.Error == null ? "Microphone stopped. Choose Listen to reconnect." : e.Error.Message);
                });
            };
            ConnectInput(engine, wakeOnly);
            engine.RecognizeAsync(RecognizeMode.Multiple);
            if (wakeOnly && Kokoro.Names.Contains(settings.Voice ?? Kokoro.BatmanVoice))
                WarmGreeting(settings.Voice ?? Kokoro.BatmanVoice, settings.Rate);
            Trace((wakeOnly ? "Waiting for wake" : "Command microphone ready") + " · " + info.Culture.Name + " · " + info.Name);
        }
        string Signal(bool wake) { return wake ? "" : " · peak " + peak + "/100"; }
        public void Speak(string words, Action finished, Action<string> failed)
        {
            string voice = settings.Voice ?? Kokoro.BatmanVoice;
            if (Kokoro.Names.Contains(voice)) SpeakNeural(words, voice, finished, failed);
            else SpeakWindows(words, voice, finished, failed);
        }
        static async void WarmGreeting(string voice, int rate)
        {
            try { await Task.Run(() => Kokoro.Render(Desktop.Greeting, voice, rate, 100, CancellationToken.None)); }
            catch (Exception) { /* Actual playback reports errors and offers Windows speech. */ }
        }
        protected virtual void PlayVoice(short[] pcm, string words, Action<int, int> highlight, CancellationToken token)
        {
            VoiceOutput.Play(pcm, words, highlight, token);
        }
        async void SpeakNeural(string words, string voice, Action finished, Action<string> failed)
        {
            var request = new CancellationTokenSource();
            narration = request;
            var token = request.Token;
            int rate = settings.Rate, volume = settings.Volume;
            bool started = false;
            Trace("Speech output started · " + voice + " · " + words.Length + " characters");
            try
            {
                int start = 0;
                Task playing = Task.FromResult(true);
                foreach (int end in Kokoro.Breaks(words))
                {
                    token.ThrowIfCancellationRequested();
                    int offset = start;
                    string part = words.Substring(start, end - start);
                    start = end;
                    var timer = Stopwatch.StartNew();
                    // Render one chunk ahead while the previous one plays.
                    var render = Task.Run(() => Kokoro.Render(part, voice, rate, volume, token), token);
                    await Task.WhenAll(render, playing);
                    token.ThrowIfCancellationRequested();
                    if (!started) Trace("Kokoro ready · " + timer.ElapsedMilliseconds + " ms");
                    started = true;
                    Action<int, int> highlight = (index, length) => Post(delegate
                    {
                        if (narration == request && SpokenWord != null) SpokenWord(offset + index, length);
                    });
                    playing = Task.Run(() => PlayVoice(render.Result, part, highlight, token), token);
                }
                await playing;
                token.ThrowIfCancellationRequested();
            }
            catch (Exception ex)
            {
                if (token.IsCancellationRequested) return;
                narration = null;
                if (!started)
                {
                    Trace("Kokoro unavailable · " + VoiceLog.Error(ex) + " · using Windows voice");
                    Caption("Kokoro unavailable · Using Windows voice. Check the voice pack.");
                    try { SpeakWindows(words, "", finished, failed); }
                    catch (Exception fallback) { failed("Windows speech unavailable. " + fallback.Message); }
                }
                else
                {
                    Trace("Speech output failed · " + VoiceLog.Error(ex));
                    failed("Playback failed. " + ex.Message);
                }
                return;
            }
            finally
            {
                if (narration == request) narration = null;
                request.Dispose();
            }
            Trace("Speech output finished");
            finished();
        }
        void SpeakWindows(string words, string voice, Action finished, Action<string> failed)
        {
            var synth = new SpeechSynthesizer();
            speaker = synth;
            if (!String.IsNullOrEmpty(voice)) synth.SelectVoice(voice);
            synth.Volume = Math.Max(0, Math.Min(100, settings.Volume));
            synth.Rate = Math.Max(-10, Math.Min(10, settings.Rate));
            synth.SpeakProgress += delegate(object sender, SpeakProgressEventArgs e)
            {
                int offset = e.CharacterPosition;
                int count = e.CharacterCount;
                Post(delegate
                {
                    if (speaker == synth && SpokenWord != null) SpokenWord(offset, count);
                });
            };
            synth.SpeakCompleted += delegate(object sender, SpeakCompletedEventArgs e)
            {
                Post(delegate
                {
                    if (speaker != synth || e.Cancelled) return;
                    if (e.Error != null)
                    {
                        Trace("Speech output failed · " + VoiceLog.Error(e.Error));
                        failed("Playback failed. " + e.Error.Message);
                    }
                    else { Trace("Speech output finished"); finished(); }
                });
            };
            ConnectOutput(synth, words);
            Trace("Speech output started · " + synth.Voice.Culture.Name + " · " + words.Length + " characters");
            synth.SpeakAsync(words);
        }
        public void Reset()
        {
            var current = narration; narration = null;
            if (current != null) { current.Cancel(); Trace("Kokoro speech canceled"); }
            var engine = mic; mic = null;
            if (engine != null)
            {
                if (capturingCommand) Trace("Command capture ended · peak " + peak + "/100");
                capturingCommand = false;
                try { engine.RecognizeAsyncCancel(); }
                catch (InvalidOperationException) { /* The device already stopped. */ }
                finally { engine.Dispose(); }
            }
            var synth = speaker; speaker = null;
            if (synth != null) { try { synth.SpeakAsyncCancelAll(); } finally { synth.Dispose(); } }
        }
        public void Dispose() { Reset(); }
    }
}
