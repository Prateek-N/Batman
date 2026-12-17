using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;

namespace Batman
{
    internal sealed class SystemAccess
    {
        readonly List<string> history = new List<string>();
        readonly Func<int> readSpeed;
        readonly Action<int> writeSpeed;
        int? previous, applied;
        int epoch;

        [DllImport("user32.dll", EntryPoint = "SystemParametersInfoW", SetLastError = true)]
        static extern bool GetSetting(uint action, uint param, out int value, uint flags);
        [DllImport("user32.dll", EntryPoint = "SystemParametersInfoW", SetLastError = true)]
        static extern bool SetSetting(uint action, uint param, IntPtr value, uint flags);

        static int ReadMouseSpeed()
        {
            int current;
            if (!GetSetting(0x0070, 0, out current, 0)) throw new Win32Exception(Marshal.GetLastWin32Error());
            return current;
        }
        static void WriteMouseSpeed(int value)
        {
            if (!SetSetting(0x0071, 0, new IntPtr(value), 3)) throw new Win32Exception(Marshal.GetLastWin32Error());
        }
        public SystemAccess() : this(ReadMouseSpeed, WriteMouseSpeed) { }
        internal SystemAccess(Func<int> read, Action<int> write) { readSpeed = read; writeSpeed = write; }
        public void Reset()
        {
            epoch++;
            history.Clear();
            previous = applied = null;
        }
        public static bool Reserved(string input)
        {
            string cmd = Desktop.Normalize(input);
            return cmd == "system history" || cmd == "clear system history" || cmd == "mouse speed" ||
                cmd.StartsWith("set mouse speed ") || cmd == "undo mouse speed" ||
                cmd.StartsWith("open installed app ") || Files.Reserved(input);
        }
        public async Task<Reply> Run(string input, bool enabled, Func<string,bool> approve,
            Func<string,string,string> edit, CancellationToken token)
        {
            string cmd = Desktop.Normalize(input);
            if (cmd == "clear system history") { Reset(); return new Reply("Cleared session history."); }
            if (cmd == "system history") return new Reply(history.Count == 0 ?
                "No system operations this session." : String.Join(Environment.NewLine, history), true);
            if (!enabled) return new Reply("Enable local system access in Settings.");
            token.ThrowIfCancellationRequested();
            string action = "Mouse speed";
            string outcome = "Failed";
            int requestEpoch = epoch;
            try
            {
                Reply result;
                if (cmd.StartsWith("open installed app "))
                {
                    action = "Open installed app";
                    result = InstalledApps.Open(cmd.Substring("open installed app ".Length), enabled, approve);
                }
                else if (Files.Reserved(input))
                {
                    action = Files.ActionName(input);
                    result = await Files.Run(input, enabled, approve, token, edit);
                }
                else result = ChangeSpeed(cmd, approve, token);
                outcome = result.Outcome;
                return result;
            }
            catch (OperationCanceledException) { outcome = "Cancelled"; throw; }
            finally
            {
                if (requestEpoch == epoch)
                {
                    if (history.Count == 100) history.RemoveAt(0);
                    history.Add(DateTime.Now.ToString("HH:mm:ss") + "  " + action + "  ·  " + outcome);
                }
            }
        }
        Reply ChangeSpeed(string cmd, Func<string,bool> approve, CancellationToken token)
        {
            int current = readSpeed();
            if (cmd == "mouse speed") return Reply.Completed("Windows mouse speed is " + current + " of 20.");
            bool undo = cmd == "undo mouse speed";
            int value;
            if (undo)
            {
                if (!previous.HasValue || applied != current) return new Reply("The previous setting is unavailable or has changed.");
                value = previous.Value;
            }
            else if (!Int32.TryParse(cmd.Substring("set mouse speed ".Length), out value) || value < 1 || value > 20)
                return new Reply("Choose a mouse speed from 1 to 20.");
            if (value == current) return new Reply("Mouse speed is already " + value + ".");
            if (!approve("Change Windows mouse speed for this user from " + current + " to " + value + "?"))
                return Reply.Cancelled();
            token.ThrowIfCancellationRequested();
            if (readSpeed() != current) return new Reply("The setting changed during review.");
            writeSpeed(value);
            int observed = readSpeed();
            if (observed != value) return new Reply("Windows now reports a mouse speed of " + observed + ".", false, "Unconfirmed");
            previous = undo ? (int?)null : current;
            applied = observed;
            return Reply.Completed("Windows mouse speed is now " + observed + " of 20.");
        }
    }
}
