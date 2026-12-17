using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Speech.Recognition;
using System.Speech.Synthesis;
using System.Threading;
using System.Windows.Forms;

namespace Batman
{
    // Only the device endpoints change. The recognizer, session, dispatcher, window
    // checks and asynchronous speech callbacks run as they do on the desktop.
    internal sealed class VoiceDesktop : WindowsAudio
    {
        readonly Queue<string> inputs = new Queue<string>();
        readonly List<string> spoken = new List<string>();
        readonly string directory;
        public VoiceDesktop(Control owner, Preferences settings, string directory) : base(owner, settings)
        {
            this.directory = directory;
            using (var synth = new SpeechSynthesizer())
            foreach (string words in new[] { Desktop.Wake, "open calculator", "stop listening" })
            {
                string file = Path.Combine(directory, words + ".wav");
                synth.SetOutputToWaveFile(file);
                synth.Speak(words);
                synth.SetOutputToNull();
                inputs.Enqueue(file);
            }
        }
        protected override void ConnectInput(SpeechRecognitionEngine engine, bool wakeOnly)
        {
            if (wakeOnly != (inputs.Count == 3)) throw new InvalidOperationException("Unexpected microphone state.");
            engine.SetInputToWaveFile(inputs.Dequeue());
        }
        string OutputFile(int index) { return Path.Combine(directory, "reply-" + index + ".wav"); }
        protected override void PlayVoice(short[] pcm, string words, Action<int, int> highlight, CancellationToken token)
        {
            spoken.Add(words);
            VoiceTests.WriteWave(OutputFile(spoken.Count), pcm);
        }
        protected override void ConnectOutput(SpeechSynthesizer synth, string text)
        {
            spoken.Add(text);
            synth.SetOutputToWaveFile(OutputFile(spoken.Count));
        }
        static IEnumerable<Control> Descendants(Control parent)
        {
            foreach (Control child in parent.Controls)
            {
                yield return child;
                foreach (var nested in Descendants(child)) yield return nested;
            }
        }
        [DllImport("user32.dll")]
        static extern bool PostMessage(IntPtr window, uint message, IntPtr wParam, IntPtr lParam);

        static IEnumerable<Process> Calculators()
        {
            return Process.GetProcessesByName("CalculatorApp").Concat(Process.GetProcessesByName("Calculator"));
        }
        public static void Exercise(string directory)
        {
            var before = new HashSet<int>();
            foreach (var process in Calculators()) using (process) before.Add(process.Id);
            try { ExerciseSession(directory); }
            finally
            {
                foreach (var process in Calculators())
                using (process)
                {
                    if (before.Contains(process.Id)) continue;
                    var window = CalculatorWindow.Find(process);
                    if (window != IntPtr.Zero) PostMessage(window, 0x0010, IntPtr.Zero, IntPtr.Zero);
                }
            }
        }
        static void ExerciseSession(string directory)
        {
            VoiceDesktop devices = null;
            using (var window = new Bar(false, (owner, prefs) => devices = new VoiceDesktop(owner, prefs, directory)))
            {
                window.Show();
                Application.DoEvents();
                var fields = Descendants(window).ToList();
                var caption = fields.OfType<TextBox>().Single(t => t.ReadOnly);
                fields.OfType<Button>().Single(b => b.Text == "Enable hello batman").PerformClick();
                window.Hide();
                var timeout = Stopwatch.StartNew();
                while (caption.Text != "Stopped." && timeout.Elapsed < TimeSpan.FromSeconds(25))
                {
                    Application.DoEvents();
                    Thread.Sleep(10);
                }
                if (caption.Text != "Stopped." || !window.Visible || devices.inputs.Count != 0)
                    throw new Exception("Wake, command or Stop failed. Last caption: " + caption.Text);
                if (!devices.spoken.SequenceEqual(new[] { Desktop.Greeting, "Calculator is open." }))
                    throw new Exception("Unexpected narration. " + String.Join(" / ", devices.spoken));
                var transcript = fields.OfType<Label>().Single(label => label.AccessibleName == "Speech transcript");
                if (!transcript.Text.Contains("stop listening") || !transcript.Text.Contains("%"))
                    throw new Exception("Missing speech caption or recognition score.");
                string log = devices.Log.Read();
                foreach (string entry in new[] { "Voice request · open calculator", "Calculator window · Completed", "Kokoro ready", "Speech output finished" })
                    if (!log.Contains(entry)) throw new Exception("Missing log event " + entry);
                for (int i = 1; i <= devices.spoken.Count; i++)
                    if (new FileInfo(devices.OutputFile(i)).Length <= 44) throw new Exception("No synthesized speech.");
            }
        }
    }
}
