using System;
using System.Threading;
using System.Threading.Tasks;

namespace Batman
{
    internal enum Phase { Off, Waiting, Greeting, Listening, Working, Speaking }
    internal interface IAudio : IDisposable
    {
        void Reset();
        void Listen(bool wakeOnly, Action<string> heard, Action rejected, Action<string> failed);
        void Speak(string words, Action finished, Action<string> failed);
    }

    internal sealed class Reply
    {
        public readonly string Text;
        public readonly bool Private;
        public readonly string Outcome;
        public Reply(string text, bool sensitive = false, string outcome = "Skipped")
        {
            Text = text;
            Private = sensitive;
            Outcome = outcome;
        }
        public static Reply Completed(string text, bool sensitive = false) { return new Reply(text, sensitive, "Completed"); }
        public static Reply Cancelled() { return new Reply("Cancelled.", false, "Cancelled"); }
    }

    // Called on the UI thread. A transition retires all callbacks from its predecessor.
    internal sealed class Session : IDisposable
    {
        readonly IAudio audio;
        readonly Func<string, bool, CancellationToken, Task<Reply>> dispatch;
        readonly Action<Phase> showState;
        readonly Action<string> showText;
        readonly Func<bool> narrate;
        readonly VoiceLog log;
        CancellationTokenSource operation;
        long generation;
        bool armed;
        int misses;
        public Phase State { get; private set; }
        public bool Armed { get { return armed; } }

        public Session(IAudio audio, Func<string, bool, CancellationToken, Task<Reply>> dispatch,
            Action<Phase> showState, Action<string> showText, Func<bool> narrate, VoiceLog log = null)
        {
            this.audio = audio; this.dispatch = dispatch; this.showState = showState;
            this.showText = showText; this.narrate = narrate; this.log = log;
        }
        void Trace(string message) { if (log != null) log.Write(message); }

        long Enter(Phase state)
        {
            generation++;
            State = state;
            if (operation != null) { operation.Cancel(); operation.Dispose(); operation = null; }
            audio.Reset();
            showState(state);
            return generation;
        }
        void Fail(long id, string message)
        {
            if (id != generation) return;
            Stop();
            showText(message);
        }
        public void Arm() { armed = true; Listen(true); }
        public void Manual() { misses = 0; Listen(false); }
        public event Action Stopped;
        public void Stop()
        {
            if (State != Phase.Off) Trace("Stopped during " + State);
            armed = false;
            Enter(Phase.Off);
            if (Stopped != null) Stopped();
        }
        public void Sleep() { if (armed) Listen(true); else Enter(Phase.Off); }
        public void Timeout()
        {
            if (State != Phase.Listening) return;
            Trace("Command timed out after 15 seconds without a result");
            if (misses > 0) showText("Listening timed out. Check the mic level and the default input in Windows sound settings.");
            Sleep();
        }

        void Listen(bool wake)
        {
            long id = Enter(wake ? Phase.Waiting : Phase.Listening);
            try
            {
                audio.Listen(wake, delegate(string words)
                {
                    if (id != generation) return;
                    string cmd = Desktop.Normalize(words);
                    if (wake)
                    {
                        if (cmd != Desktop.Wake && !cmd.StartsWith(Desktop.Wake + " ", StringComparison.Ordinal)) return;
                        string tail = cmd.Substring(Desktop.Wake.Length).Trim();
                        misses = 0;
                        Say(Desktop.Greeting, Phase.Greeting, delegate { if (tail.Length == 0) Listen(false); else Submit(tail, true); });
                    }
                    else Submit(words, true);
                }, delegate
                {
                    if (id != generation || wake) return;
                    if (++misses >= 2)
                    {
                        Trace("Second miss · ending turn");
                        showText("Two attempts missed. Check Logs and the default Windows microphone. You can type the command above.");
                        Sleep();
                        return;
                    }
                    Trace("First miss · listening for one retry");
                    showText("Try a short command like “open calculator” or “open Chrome”.");
                    Listen(false);
                }, delegate(string error) { Fail(id, error); });
            }
            catch (Exception ex)
            {
                Trace("Microphone unavailable · " + VoiceLog.Error(ex));
                Fail(id, "Microphone unavailable. " + ex.Message);
            }
        }
        void Say(string text, Phase phase, Action next)
        {
            long id = Enter(phase);
            showText(text);
            try
            {
                audio.Speak(text, delegate { if (id == generation) next(); },
                    delegate(string error) { Fail(id, text + Environment.NewLine + error); });
            }
            catch (Exception ex)
            {
                Trace("Speech unavailable · " + VoiceLog.Error(ex));
                Fail(id, text + Environment.NewLine + "Speech unavailable. " + ex.Message);
            }
        }
        public void Preview() { Say(Desktop.Greeting, Phase.Speaking, Sleep); }

        public async void Submit(string input, bool voice)
        {
            input = SpokenCommands.Canonical(input);
            string cmd = Desktop.Normalize(input);
            if (cmd.Length == 0) return;
            Trace((voice ? "Voice" : "Typed") + " request · " + VoiceLog.Command(input));
            if (cmd == "stop" || cmd == "stop listening") { Stop(); showText("Stopped."); return; }
            if (cmd == "go to sleep") { Sleep(); showText("Session ended."); return; }
            misses = 0;
            long id = Enter(Phase.Working);
            operation = new CancellationTokenSource();
            Reply reply;
            try { reply = await dispatch(input, voice, operation.Token); }
            catch (OperationCanceledException) { if (id == generation) Sleep(); return; }
            catch (Exception ex)
            {
                if (id != generation) return;
                Trace("Request failed · " + VoiceLog.Error(ex));
                reply = new Reply("Request failed. " + ex.Message);
            }
            if (id != generation) return;
            if (voice && narrate() && !reply.Private)
                Say(reply.Text, Phase.Speaking, delegate { Listen(false); });
            else
            {
                showText(reply.Text);
                if (voice) Listen(false); else Sleep();
            }
        }
        public void Dispose() { Stop(); audio.Dispose(); }
    }
}
