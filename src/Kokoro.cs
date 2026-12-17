using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using SherpaOnnx;

namespace Batman
{
    internal static class Kokoro
    {
        public const string BatmanVoice = "Kokoro · Batman";
        public static readonly string[] Names = { BatmanVoice, "Kokoro · Adam", "Kokoro · Fenrir", "Kokoro · Michael" };
        static readonly int[] speakers = { 14, 11, 14, 16 };
        public const int SampleRate = 24000;
        static readonly string[] small = { "zero", "one", "two", "three", "four", "five", "six", "seven", "eight", "nine",
            "ten", "eleven", "twelve", "thirteen", "fourteen", "fifteen", "sixteen", "seventeen", "eighteen", "nineteen" };
        static readonly string[] tens = { "", "", "twenty", "thirty", "forty", "fifty", "sixty", "seventy", "eighty", "ninety" };

        // A separate type lets the Windows speech path work without the managed runtime.
        static class Engine
        {
            static readonly object gate = new object();
            static OfflineTts model;
            static HashSet<string> vocabulary;
            static string greetingKey;
            static float[] greeting;

            static OfflineTts Load()
            {
                string directory = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "kokoro");
                string[] files = { "model.int8.onnx", "tokens.txt", "voices.bin", "lexicon-us-en.txt", "lexicon-batman.txt" };
                var paths = files.Select(name => Path.Combine(directory, name)).ToArray();
                foreach (var path in paths)
                    if (!File.Exists(path)) throw new FileNotFoundException("Reinstall the complete voice pack.", path);
                var config = new OfflineTtsConfig();
                config.Model.Kokoro.Model = paths[0];
                config.Model.Kokoro.Tokens = paths[1];
                config.Model.Kokoro.Voices = paths[2];
                config.Model.Kokoro.Lexicon = paths[3] + "," + paths[4];
                vocabulary = new HashSet<string>(paths.Skip(3).SelectMany(path => File.ReadLines(path))
                    .Select(line => line.Split(new[] { ' ' }, 2)[0]), StringComparer.Ordinal);
                config.Model.Kokoro.LengthScale = 1;
                config.Model.Provider = "cpu";
                config.Model.NumThreads = Math.Min(4, Environment.ProcessorCount);
                config.MaxNumSentences = 1;
                config.SilenceScale = 0.9f;
                return new OfflineTts(config);
            }

            public static float[] Generate(string words, string voice, int rate, CancellationToken token)
            {
                int index = Array.IndexOf(Names, voice);
                if (index < 0) throw new ArgumentException("Unknown Kokoro voice.");
                // Keep one model per process. Only the fixed greeting may be cached.
                lock (gate)
                {
                    token.ThrowIfCancellationRequested();
                    string key = voice + rate;
                    if (words == Desktop.Greeting && greetingKey == key) return greeting;
                    if (model == null) model = Load();
                    token.ThrowIfCancellationRequested();
                    float speed = (float)Math.Pow(2, Math.Max(-10, Math.Min(10, rate)) / 14.0);
                    if (voice == BatmanVoice) speed *= 1.045f;
                    var generated = model.Generate(Pronounce(words, vocabulary), speed, speakers[index]);
                    try
                    {
                        if (generated == null || generated.SampleRate != SampleRate || generated.NumSamples == 0)
                            throw new InvalidDataException("No usable speech was generated.");
                        float[] samples = generated.Samples;
                        if (words == Desktop.Greeting) { greeting = samples; greetingKey = key; }
                        return samples;
                    }
                    finally { if (generated != null) generated.Dispose(); }
                }
            }
        }

        static string Number(int n)
        {
            if (n < 20) return small[n];
            int divisor = n < 100 ? 10 : n < 1000 ? 100 : 1000;
            string prefix = n < 100 ? tens[n / 10] : Number(n / divisor) + (divisor == 100 ? " hundred" : " thousand");
            return n % divisor == 0 ? prefix : prefix + " " + Number(n % divisor);
        }

        // The lexicon tokenizer silently skips unknown words. Spell unfamiliar English names.
        static string Pronounce(string words, HashSet<string> vocabulary)
        {
            string text = words.ToLowerInvariant().Replace("’", "'").Replace("·", ", ")
                .Replace("%", " percent ").Replace("&", " and ");
            text = Regex.Replace(text, @"\bvs code\b", "v s code");
            text = Regex.Replace(text, @"\b([0-9]{1,2}):([0-5][0-9])(?:\s*([ap])m)?\b", match =>
            {
                int minutes = Int32.Parse(match.Groups[2].Value);
                return Number(Int32.Parse(match.Groups[1].Value)) +
                    (minutes == 0 ? "" : (minutes < 10 ? " oh " : " ") + Number(minutes)) +
                    (match.Groups[3].Success ? " " + match.Groups[3].Value + " m" : "");
            });
            text = Regex.Replace(text, "[0-9]+", match => " " + (match.Length <= 4 && match.Value[0] != '0'
                ? Number(Int32.Parse(match.Value)) : String.Join(" ", match.Value.Select(c => small[c - '0']))) + " ");
            return Regex.Replace(text, "[a-z]+(?:'[a-z]+)?", match => vocabulary.Contains(match.Value)
                ? match.Value : String.Join(" ", match.Value.Replace("'", "").ToCharArray()));
        }

        // Keep synthesis bounded even for long model replies. Preserve original caption offsets.
        public static IEnumerable<int> Breaks(string words)
        {
            int start = 0;
            while (start < words.Length)
            {
                int end = Math.Min(start + 72, words.Length);
                if (end < words.Length)
                {
                    int space = 0;
                    for (int i = end; i > start; i--)
                    {
                        if (!Char.IsWhiteSpace(words[i])) continue;
                        if (space == 0) space = i;
                        if (".!?;, ".IndexOf(words[i - 1]) >= 0) { space = i; break; }
                    }
                    if (space > start) end = space;
                    if (Char.IsHighSurrogate(words[end - 1])) end--;
                }
                while (end < words.Length && Char.IsWhiteSpace(words[end])) end++;
                yield return end;
                start = end;
            }
        }

        public static short[] Render(string words, string voice, int rate, int volume, CancellationToken token)
        {
            var samples = Engine.Generate(words, voice, rate, token);
            token.ThrowIfCancellationRequested();
            return Process(samples, voice == BatmanVoice, volume);
        }

        internal static short[] Process(float[] source, bool deep, int volume)
        {
            // Drop two semitones, add low-end warmth and gently saturate the loudest peaks.
            double step = deep ? Math.Pow(2, -2.0 / 12) : 1;
            var signal = new float[(int)(source.Length / step)];
            double bass = 0, peak = 0.001;
            for (int i = 0; i < signal.Length; i++)
            {
                double position = i * step;
                int j = (int)position;
                double x = source[j];
                if (deep)
                {
                    x += (source[Math.Min(j + 1, source.Length - 1)] - x) * (position - j);
                    bass += 0.046 * (x - bass);
                    x = Math.Tanh(1.65 * (x + 0.48 * bass));
                }
                signal[i] = (float)x;
                peak = Math.Max(peak, Math.Abs(x));
            }
            double gain = 29000 * Math.Max(0, Math.Min(100, volume)) / (100.0 * peak);
            var pcm = new short[signal.Length];
            for (int i = 0; i < pcm.Length; i++) pcm[i] = (short)(signal[i] * gain);
            return pcm;
        }
    }
}
