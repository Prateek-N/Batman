using System;
using System.Globalization;
using System.Linq;
using System.Speech.Recognition;
using System.Speech.Synthesis;
using System.Windows.Forms;

namespace Batman
{
    internal class WindowsAudio : IAudio
    {
        readonly Control owner;
        readonly Preferences settings;
        SpeechRecognitionEngine mic;
        SpeechSynthesizer speaker;
        public WindowsAudio(Control owner, Preferences settings) { this.owner = owner; this.settings = settings; }
        protected virtual void ConnectInput(SpeechRecognitionEngine engine, bool wakeOnly)
        {
            engine.SetInputToDefaultAudioDevice();
        }
        protected virtual void ConnectOutput(SpeechSynthesizer synth, string text)
        {
            synth.SetOutputToDefaultAudioDevice();
        }
        internal static Grammar MakeGrammar(CultureInfo culture, bool wakeOnly)
        {
            var commands = Desktop.Commands.Concat(Input.Phrases).Concat(new[] { "stop", "stop listening", "go to sleep",
                "show numbers", "hide numbers", "scroll up", "scroll down", "screenshot", "what does the message on my screen mean" }).ToArray();
            var grammar = new GrammarBuilder { Culture = culture };
            if (wakeOnly)
            {
                grammar.Append(Desktop.Wake);
                grammar.Append(new GrammarBuilder(new Choices(commands)) { Culture = culture }, 0, 1);
            }
            else grammar.Append(new Choices(commands));
            return new Grammar(grammar);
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
        public void Listen(bool wakeOnly, Action<string> heard, Action rejected, Action<string> failed)
        {
            var info = EnglishRecognizer();
            if (info == null) throw new InvalidOperationException("Install English speech recognition in Windows language settings, or type a command.");
            var engine = new SpeechRecognitionEngine(info);
            mic = engine;
            engine.LoadGrammar(MakeGrammar(info.Culture, wakeOnly));
            if (!wakeOnly)
            {
                try { engine.LoadGrammar(new DictationGrammar { Weight = 0.3f }); }
                catch (InvalidOperationException) { /* The fixed command grammar remains available. */ }
            }
            engine.SpeechRecognized += delegate(object sender, SpeechRecognizedEventArgs e)
            {
                string words = e.Result.Text;
                float confidence = e.Result.Confidence;
                Post(delegate { if (engine != mic) return; if (confidence >= (wakeOnly ? 0.78f : 0.65f)) heard(words); else rejected(); });
            };
            engine.SpeechRecognitionRejected += delegate { Post(delegate { if (engine == mic) rejected(); }); };
            engine.RecognizeCompleted += delegate(object sender, RecognizeCompletedEventArgs e)
            {
                Post(delegate { if (engine == mic) failed(e.Error == null ? "Microphone stopped. Choose Listen to reconnect." : e.Error.Message); });
            };
            ConnectInput(engine, wakeOnly);
            engine.RecognizeAsync(RecognizeMode.Multiple);
        }
        public void Speak(string words, Action finished, Action<string> failed)
        {
            var synth = new SpeechSynthesizer();
            speaker = synth;
            if (!String.IsNullOrEmpty(settings.Voice)) synth.SelectVoice(settings.Voice);
            synth.Volume = Math.Max(0, Math.Min(100, settings.Volume));
            synth.Rate = Math.Max(-10, Math.Min(10, settings.Rate));
            synth.SpeakCompleted += delegate(object sender, SpeakCompletedEventArgs e)
            {
                Post(delegate
                {
                    if (speaker != synth || e.Cancelled) return;
                    if (e.Error != null) failed("Playback failed. " + e.Error.Message); else finished();
                });
            };
            ConnectOutput(synth, words);
            synth.SpeakAsync(words);
        }
        public void Reset()
        {
            var engine = mic; mic = null;
            if (engine != null)
            {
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
