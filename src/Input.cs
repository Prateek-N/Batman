using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows.Automation;
using System.Windows.Forms;

namespace Batman
{
    internal static class Input
    {
        static readonly Dictionary<string, Keys[]> KeysFor = new Dictionary<string, Keys[]>(StringComparer.OrdinalIgnoreCase)
        {
            { "page up", new[] { Keys.PageUp } }, { "page down", new[] { Keys.PageDown } },
            { "go to top", new[] { Keys.ControlKey, Keys.Home } }, { "go to bottom", new[] { Keys.ControlKey, Keys.End } },
            { "arrow up", new[] { Keys.Up } }, { "arrow down", new[] { Keys.Down } },
            { "arrow left", new[] { Keys.Left } }, { "arrow right", new[] { Keys.Right } },
            { "new tab", new[] { Keys.ControlKey, Keys.T } }, { "next tab", new[] { Keys.ControlKey, Keys.Tab } },
            { "previous tab", new[] { Keys.ControlKey, Keys.ShiftKey, Keys.Tab } },
            { "reopen tab", new[] { Keys.ControlKey, Keys.ShiftKey, Keys.T } },
            { "last tab", new[] { Keys.ControlKey, Keys.D9 } },
            { "go back", new[] { Keys.Menu, Keys.Left } }, { "go forward", new[] { Keys.Menu, Keys.Right } },
            { "address bar", new[] { Keys.ControlKey, Keys.L } }, { "find on page", new[] { Keys.ControlKey, Keys.F } },
            { "zoom in", new[] { Keys.ControlKey, Keys.Oemplus } }, { "zoom out", new[] { Keys.ControlKey, Keys.OemMinus } },
            { "reset zoom", new[] { Keys.ControlKey, Keys.D0 } },
            { "select all", new[] { Keys.ControlKey, Keys.A } }, { "press primary+a", new[] { Keys.ControlKey, Keys.A } },
            { "copy selection", new[] { Keys.ControlKey, Keys.C } },
            { "bold", new[] { Keys.ControlKey, Keys.B } }, { "italic", new[] { Keys.ControlKey, Keys.I } },
            { "underline", new[] { Keys.ControlKey, Keys.U } }, { "next word", new[] { Keys.ControlKey, Keys.Right } },
            { "previous word", new[] { Keys.ControlKey, Keys.Left } }
        };
        [StructLayout(LayoutKind.Sequential)]
        struct Keyboard { public ushort Key, Scan; public uint Flags, Time; public UIntPtr Extra; }
        [StructLayout(LayoutKind.Sequential)]
        struct Mouse { public int X, Y; public uint Data, Flags, Time; public UIntPtr Extra; }
        [StructLayout(LayoutKind.Explicit)]
        struct Payload
        {
            [FieldOffset(0)] public Keyboard Keyboard;
            [FieldOffset(0)] public Mouse Mouse;
        }
        [StructLayout(LayoutKind.Sequential)]
        struct Event { public uint Type; public Payload Data; }
        [DllImport("user32.dll", SetLastError = true)] static extern uint SendInput(uint count, Event[] events, int size);
        [DllImport("user32.dll")] static extern short GetAsyncKeyState(int key);
        internal static bool Held(Keys key) { return (GetAsyncKeyState((int)key) & 0x8000) != 0; }
        [DllImport("user32.dll")] static extern bool GetCursorPos(out System.Drawing.Point point);
        [DllImport("user32.dll")] static extern IntPtr WindowFromPoint(System.Drawing.Point point);
        [DllImport("user32.dll")] static extern IntPtr GetAncestor(IntPtr window, uint flags);
        static Event Key(ushort key, ushort scan, uint flags)
        {
            return new Event { Type = 1, Data = new Payload { Keyboard = new Keyboard { Key = key, Scan = scan, Flags = flags } } };
        }
        static bool Extended(Keys k)
        {
            return k == Keys.PageUp || k == Keys.PageDown || k == Keys.Left || k == Keys.Right ||
                k == Keys.Up || k == Keys.Down || k == Keys.Home || k == Keys.End;
        }
        public static IEnumerable<string> Phrases { get { return KeysFor.Keys; } }
        public static bool Reserved(string input)
        {
            string cmd = Desktop.Normalize(input);
            return KeysFor.ContainsKey(cmd) || cmd == "scroll up" || cmd == "scroll down" ||
                cmd.StartsWith("press ") || input.StartsWith("type ", StringComparison.OrdinalIgnoreCase);
        }
        public static bool ValidText(string text)
        {
            return text.Length > 0 && text.Length <= 5000 && !System.Text.RegularExpressions.Regex.IsMatch(text, @"[\x00-\x1f\x7f]");
        }
        public static Reply Run(string input, IntPtr window, int pid, Func<string,bool> approve,
            Func<bool> restore, Func<bool> focused, bool finding, out bool completed)
        {
            completed = false;
            string cmd = Desktop.Normalize(input);
            bool typing = input.StartsWith("type ", StringComparison.OrdinalIgnoreCase);
            bool scroll = cmd == "scroll up" || cmd == "scroll down";
            Keys[] chord;
            if (!KeysFor.TryGetValue(cmd, out chord) && !typing && !scroll) return new Reply("Unsupported shortcut.");
            string text = typing ? input.Substring(5) : "";
            if (typing && !ValidText(text))
                return new Reply("Use one line of 1 to 5000 printable characters.");
            string app;
            using (var process = Process.GetProcessById(pid)) app = process.ProcessName;
            bool browserFind = finding && (String.Equals(app, "chrome", StringComparison.OrdinalIgnoreCase) ||
                String.Equals(app, "msedge", StringComparison.OrdinalIgnoreCase) ||
                String.Equals(app, "firefox", StringComparison.OrdinalIgnoreCase));
            if (typing && !browserFind && !String.Equals(app, "notepad", StringComparison.OrdinalIgnoreCase) &&
                !String.Equals(app, "winword", StringComparison.OrdinalIgnoreCase))
                return new Reply("Literal typing is available in Notepad and Word.");
            if (!approve("Send input to " + app + "\r\n" + (typing ? "Type exactly:\r\n" + text : cmd))) return new Reply("Cancelled.");
            if (!restore()) return new Reply("The target window changed. No input sent.");
            var target = AutomationElement.FocusedElement;
            if (target == null || target.Current.ProcessId != pid || target.Current.IsPassword)
                return new Reply("Could not verify a non-password target.");
            if (typing && browserFind && (target.Current.ControlType != ControlType.Edit ||
                !target.Current.Name.StartsWith("Find", StringComparison.OrdinalIgnoreCase)))
                return new Reply("The browser Find field could not be verified.");
            if (typing && target.Current.ControlType != ControlType.Edit && target.Current.ControlType != ControlType.Document)
                return new Reply("Choose an editable document in the target window.");
            foreach (int key in new[] { 1, 2, 4, 13, 16, 17, 18, 27, 91, 92 })
                if ((GetAsyncKeyState(key) & 0x8000) != 0) return new Reply("Release held keys and buttons, then retry.");
            var events = new List<Event>();
            if (typing)
            {
                foreach (char c in text) { events.Add(Key(0, c, 4)); events.Add(Key(0, c, 6)); }
            }
            else if (scroll)
            {
                System.Drawing.Point pointer;
                if (!GetCursorPos(out pointer) || GetAncestor(WindowFromPoint(pointer), 2) != window)
                    return new Reply("Place the pointer over the target window.");
                events.Add(new Event { Data = new Payload { Mouse = new Mouse {
                    Flags = 0x0800, Data = unchecked((uint)(cmd == "scroll up" ? 600 : -600))
                } } });
            }
            else
            {
                foreach (Keys k in chord) events.Add(Key((ushort)k, 0, Extended(k) ? 1u : 0u));
                for (int i = chord.Length - 1; i >= 0; --i) events.Add(Key((ushort)chord[i], 0, Extended(chord[i]) ? 3u : 2u));
            }
            if (!focused() || !Automation.Compare(target, AutomationElement.FocusedElement))
                return new Reply("Focus changed. No input sent.");
            uint sent = SendInput((uint)events.Count, events.ToArray(), Marshal.SizeOf(typeof(Event)));
            if (sent != events.Count)
            {
                if (sent > 0 && chord != null)
                {
                    var releases = new List<Event>();
                    for (int i = Math.Min((int)sent, chord.Length) - 1; i >= 0; i--)
                        releases.Add(Key((ushort)chord[i], 0, Extended(chord[i]) ? 3u : 2u));
                    SendInput((uint)releases.Count, releases.ToArray(), Marshal.SizeOf(typeof(Event)));
                }
                return new Reply("Windows accepted " + sent + " of " + events.Count + " input events. Check the target.");
            }
            completed = true;
            return new Reply("Sent input to " + app + ".");
        }
    }
}
