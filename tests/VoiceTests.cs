using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using System.Diagnostics;
using System.Speech.Synthesis;

namespace Batman
{
    internal static class VoiceTests
    {
        sealed class SilentAudio : WindowsAudio
        {
            public int Fallbacks;
            public SilentAudio(Control owner) : base(owner, new Preferences { Volume = 0 }) { }
            protected override void ConnectOutput(SpeechSynthesizer synth, string words)
            {
                Fallbacks++;
                synth.SetOutputToNull();
            }
        }

        public static void MissingPack()
        {
            using (var owner = new Form())
            using (var audio = new SilentAudio(owner))
            {
                var handle = owner.Handle;
                int finishes = 0;
                string error = null, caption = null;
                audio.Transcript = value => caption = value;
                audio.Speak(Desktop.Greeting, () => finishes++, message => error = message);
                audio.Reset();
                audio.Speak(Desktop.Greeting, () => finishes++, message => error = message);
                var timer = Stopwatch.StartNew();
                while (finishes == 0 && error == null && timer.ElapsedMilliseconds < 10000)
                {
                    Application.DoEvents();
                    Thread.Sleep(10);
                }
                if (audio.Fallbacks != 1 || finishes != 1 || error != null || caption == null || !caption.Contains("Windows voice"))
                    throw new Exception("Fallback or cancellation failed. " + error);
            }
        }

        internal static void WriteWave(string path, short[] pcm)
        {
            using (var writer = new BinaryWriter(File.Create(path)))
            {
                writer.Write(Encoding.ASCII.GetBytes("RIFF"));
                writer.Write(36 + pcm.Length * 2);
                writer.Write(Encoding.ASCII.GetBytes("WAVEfmt "));
                writer.Write(16);
                writer.Write((short)1);
                writer.Write((short)1);
                writer.Write(Kokoro.SampleRate);
                writer.Write(Kokoro.SampleRate * 2);
                writer.Write((short)2);
                writer.Write((short)16);
                writer.Write(Encoding.ASCII.GetBytes("data"));
                writer.Write(pcm.Length * 2);
                foreach (short sample in pcm) writer.Write(sample);
            }
        }

        public static void Render(bool samples)
        {
            var p = new Preferences();
            if (p.Voice != Kokoro.BatmanVoice) throw new Exception("Unexpected default.");
            using (var dialog = new SettingsDialog(p))
            {
                if (dialog.Voice.Text != p.Voice || !Kokoro.Names.All(name => dialog.Voice.Items.Contains(name)))
                    throw new Exception("Missing voice in settings.");
            }
            p.Voice = "";
            using (var dialog = new SettingsDialog(p))
                if (dialog.Voice.SelectedIndex != 0) throw new Exception("Windows voice preference overridden.");
            foreach (var voice in Kokoro.Names)
            {
                var pcm = Kokoro.Render(Desktop.Greeting, voice, 0, 85, CancellationToken.None);
                if (pcm.Length < Kokoro.SampleRate || pcm.Length > 8 * Kokoro.SampleRate ||
                    pcm.Max(x => Math.Abs((int)x)) < 5000 || pcm.Any(x => Math.Abs((int)x) > 24651))
                    throw new Exception("Bad PCM from " + voice);
                if (samples) WriteWave(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, voice.Split(' ').Last() + ".wav"), pcm);
            }
            float[] tone = Enumerable.Range(0, 2400).Select(i => (float)Math.Sin(i * 0.1)).ToArray();
            var low = Kokoro.Process(tone, true, 100);
            if (low.Length <= tone.Length || Kokoro.Process(tone, false, 0).Any(x => x != 0))
                throw new Exception("Pitch or mute failed.");
            string sentence = String.Concat(Enumerable.Repeat("Calculator is open. ", 32));
            int[] ends = Kokoro.Breaks(sentence).ToArray();
            if (ends.Length < 2 || ends.Last() != sentence.Length || ends.Any(i => sentence[i - 1] != ' '))
                throw new Exception("Bad caption boundaries.");
            try { Kokoro.Render(Desktop.Greeting, Kokoro.BatmanVoice, 0, 85, new CancellationToken(true)); }
            catch (OperationCanceledException) { return; }
            throw new Exception("Canceled synthesis completed.");
        }

        public static void Playback()
        {
            var silence = new short[Kokoro.SampleRate];
            int words = 0;
            VoiceOutput.Play(silence, "one two", delegate(int index, int length)
            {
                if (index != words * 4 || length != 3) throw new Exception("Incorrect caption timing.");
                words++;
            }, CancellationToken.None);
            if (words != 2) throw new Exception("Missing caption.");
            using (var stop = new CancellationTokenSource())
            {
                try { VoiceOutput.Play(silence, "stop", delegate { stop.Cancel(); }, stop.Token); }
                catch (OperationCanceledException) { return; }
                throw new Exception("Playback missed Stop.");
            }
        }
    }
}
