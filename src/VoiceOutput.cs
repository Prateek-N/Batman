using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Threading;

namespace Batman
{
    // Play in-memory mono PCM on the Windows default device, on a worker thread.
    internal static class VoiceOutput
    {
        [StructLayout(LayoutKind.Sequential, Pack = 2)]
        struct Format
        {
            public ushort Tag, Channels;
            public uint Rate, BytesPerSecond;
            public ushort BlockSize, Bits, Extra;
        }
        [StructLayout(LayoutKind.Sequential)]
        struct Header
        {
            public IntPtr Data;
            public uint Size, Recorded;
            public IntPtr User;
            public uint Flags, Loops;
            public IntPtr Next, Reserved;
        }
        [DllImport("winmm.dll")]
        static extern int waveOutOpen(out IntPtr device, uint id, ref Format format, IntPtr callback, IntPtr instance, uint flags);
        [DllImport("winmm.dll")]
        static extern int waveOutPrepareHeader(IntPtr device, IntPtr header, int size);
        [DllImport("winmm.dll")]
        static extern int waveOutWrite(IntPtr device, IntPtr header, int size);
        [DllImport("winmm.dll")]
        static extern int waveOutReset(IntPtr device);
        [DllImport("winmm.dll")]
        static extern int waveOutUnprepareHeader(IntPtr device, IntPtr header, int size);
        [DllImport("winmm.dll")]
        static extern int waveOutClose(IntPtr device);

        static void Check(int code)
        {
            if (code != 0) throw new InvalidOperationException("Check the Windows audio output device (waveOut " + code + ").");
        }

        public static void Play(short[] samples, string text, Action<int, int> highlight, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            var format = new Format { Tag = 1, Channels = 1, Rate = Kokoro.SampleRate,
                BytesPerSecond = Kokoro.SampleRate * 2, BlockSize = 2, Bits = 16 };
            int size = Marshal.SizeOf(typeof(Header));
            int flags = Marshal.OffsetOf(typeof(Header), "Flags").ToInt32();
            IntPtr device;
            Check(waveOutOpen(out device, UInt32.MaxValue, ref format, IntPtr.Zero, IntPtr.Zero, 0));
            var pin = GCHandle.Alloc(samples, GCHandleType.Pinned);
            var buffer = Marshal.AllocHGlobal(size);
            try
            {
                var header = new Header { Data = pin.AddrOfPinnedObject(), Size = (uint)samples.Length * 2 };
                Marshal.StructureToPtr(header, buffer, false);
                Check(waveOutPrepareHeader(device, buffer, size));
                try
                {
                    var words = Regex.Matches(text, @"\S+");
                    int next = 0;
                    double duration = samples.Length * 1000.0 / Kokoro.SampleRate;
                    token.ThrowIfCancellationRequested();
                    Check(waveOutWrite(device, buffer, size));
                    var timer = Stopwatch.StartNew();
                    // Kokoro provides no word timings. Estimate from source character positions.
                    while ((Marshal.ReadInt32(buffer, flags) & 1) == 0)
                    {
                        token.ThrowIfCancellationRequested();
                        long elapsed = timer.ElapsedMilliseconds;
                        if (elapsed > duration + 5000) throw new TimeoutException("The audio device stopped responding.");
                        while (next < words.Count && words[next].Index * duration <= elapsed * text.Length)
                        {
                            var word = words[next++];
                            highlight(word.Index, word.Length);
                        }
                        token.WaitHandle.WaitOne(20);
                    }
                }
                finally
                {
                    waveOutReset(device);
                    waveOutUnprepareHeader(device, buffer, size);
                }
            }
            finally
            {
                waveOutClose(device);
                Marshal.FreeHGlobal(buffer);
                pin.Free();
            }
        }
    }
}
