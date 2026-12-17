using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Windows.Automation;
using System.Windows.Forms;

namespace Batman
{
    internal sealed class Marks : Form
    {
        readonly List<KeyValuePair<Rectangle, string>> items;
        public Marks(List<KeyValuePair<Rectangle,string>> items, Rectangle area)
        {
            this.items = items; StartPosition = FormStartPosition.Manual;
            FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false; TopMost = true;
            Bounds = area; BackColor = Color.Fuchsia; TransparencyKey = Color.Fuchsia;
        }
        protected override bool ShowWithoutActivation { get { return true; } }
        protected override CreateParams CreateParams
        {
            get { var p = base.CreateParams; p.ExStyle |= 0x08000000 | 0x20 | 0x80; return p; }
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            using (var pen = new Pen(Color.Gold, 2))
            foreach (var mark in items)
            {
                var r = mark.Key; r.Offset(-Left, -Top); e.Graphics.DrawRectangle(pen, r);
                Size size = TextRenderer.MeasureText(mark.Value, SystemFonts.MenuFont);
                var label = new Rectangle(Math.Max(0, Math.Min(ClientSize.Width - size.Width, r.X)),
                    Math.Max(0, r.Y - size.Height), size.Width, size.Height);
                e.Graphics.FillRectangle(Brushes.Gold, label); TextRenderer.DrawText(e.Graphics, mark.Value, SystemFonts.MenuFont, label, Color.Black);
            }
        }
    }

    internal sealed class Controls : IDisposable
    {
        [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out int pid);
        [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
        [DllImport("user32.dll")] static extern bool IsIconic(IntPtr h);
        [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr h);
        readonly int ownPid = Process.GetCurrentProcess().Id;
        readonly Timer poll = new Timer { Interval = 100 }, expiry = new Timer { Interval = 20000 };
        IntPtr target;
        int pid;
        long focusRevision;
        Marks overlay;
        readonly List<Target> snapshot = new List<Target>();
        sealed class Target
        {
            public AutomationElement Element;
            public string Name;
            public Rectangle Bounds;
        }
        public Controls()
        {
            poll.Tick += delegate { Observe(); }; poll.Start();
            expiry.Tick += delegate { Clear(); }; Observe();
        }
        void Observe()
        {
            IntPtr current = GetForegroundWindow();
            int currentPid;
            if (current == IntPtr.Zero || GetWindowThreadProcessId(current, out currentPid) == 0 || currentPid == ownPid) return;
            if (target != current || pid != currentPid) { Clear(); target = current; pid = currentPid; focusRevision++; }
        }
        public void Clear()
        {
            expiry.Stop(); snapshot.Clear();
            if (overlay != null) { overlay.Dispose(); overlay = null; }
        }
        static bool Eligible(AutomationElement e, out Target item)
        {
            item = null;
            var c = e.Current;
            string name = c.Name;
            if (c.ControlType != ControlType.Button || !c.IsEnabled || c.IsOffscreen || c.IsPassword ||
                String.IsNullOrWhiteSpace(name) || name.Length > 90 ||
                Regex.IsMatch(name, @"password|credential|security code|sign[ -]?in|purchase|buy now|delete|send|publish", RegexOptions.IgnoreCase)) return false;
            var b = c.BoundingRectangle;
            if (b.IsEmpty || b.Width < 4 || b.Height < 4) return false;
            var rect = Rectangle.FromLTRB((int)b.Left, (int)b.Top, (int)b.Right, (int)b.Bottom);
            if (!Screen.AllScreens.Any(s => s.Bounds.Contains(rect))) return false;
            object pattern;
            if (!e.TryGetCurrentPattern(InvokePattern.Pattern, out pattern)) return false;
            item = new Target { Element = e, Name = name, Bounds = rect }; return true;
        }
        bool Live(IntPtr window, int process)
        {
            Observe();
            int currentPid;
            return window != IntPtr.Zero && window == target && process == pid && !IsIconic(window) && IsWindowVisible(window) &&
                GetWindowThreadProcessId(window, out currentPid) != 0 && currentPid == process;
        }
        List<Target> Buttons()
        {
            if (!Live(target, pid)) throw new InvalidOperationException("Activate the target window, then reopen Batman.");
            var root = AutomationElement.FromHandle(target);
            var rows = root.FindAll(TreeScope.Descendants, new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Button));
            var result = new List<Target>();
            foreach (AutomationElement row in rows)
            {
                Target item;
                if (Eligible(row, out item)) result.Add(item);
            }
            return result.Where(r => !result.Any(other => other != r && r.Bounds.IntersectsWith(other.Bounds))).ToList();
        }
        void Draw(List<KeyValuePair<Rectangle,string>> marks)
        {
            if (marks.Count == 0) return;
            overlay = new Marks(marks, SystemInformation.VirtualScreen); overlay.Show(); expiry.Start();
        }
        public static bool Reserved(string cmd)
        {
            return cmd == "show numbers" || cmd == "hide numbers" || cmd.StartsWith("point to ") ||
                cmd.StartsWith("label ") || Regex.IsMatch(cmd, @"^click(?:\s|$)");
        }
        public Reply Run(string input, Func<string, bool> approve)
        {
            string cmd = Desktop.Normalize(input); Observe();
            if (cmd == "hide numbers") { Clear(); return new Reply("Marks cleared."); }
            if (cmd.StartsWith("click"))
            {
                Match m = Regex.Match(cmd, @"^click ([1-9][0-9]?)$");
                int index;
                if (!m.Success || !Int32.TryParse(m.Groups[1].Value, out index) || index > snapshot.Count)
                    return new Reply("Choose a current number from show numbers.");
                var item = snapshot[index - 1]; IntPtr window = target; int process = pid;
                long revision = focusRevision;
                Clear();
                string app;
                using (var proc = Process.GetProcessById(process)) app = proc.ProcessName;
                if (!approve("Invoke button " + index + " in " + app + "\r\n" + item.Name)) return new Reply("Cancelled.");
                if (!Live(window, process) || revision != focusRevision) return new Reply("The target window changed.");
                if (GetForegroundWindow() != window && !SetForegroundWindow(window)) return new Reply("Could not restore the target window.");
                var fresh = Buttons().Where(b => Automation.Compare(b.Element, item.Element) && b.Name == item.Name && b.Bounds == item.Bounds).ToList();
                if (fresh.Count != 1 || GetForegroundWindow() != window) return new Reply("The reviewed button changed.");
                ((InvokePattern)fresh[0].Element.GetCurrentPattern(InvokePattern.Pattern)).Invoke();
                return new Reply("Invoked " + item.Name + " once.");
            }
            Clear();
            if (cmd.StartsWith("label "))
            {
                string text = input.Trim().Substring(6).Trim();
                if (text.Length > 80) return new Reply("Use a label of up to 80 characters.");
                var p = Cursor.Position;
                Draw(new List<KeyValuePair<Rectangle,string>> { new KeyValuePair<Rectangle,string>(new Rectangle(p.X, p.Y, 12, 12), text) });
                return new Reply("Label shown.");
            }
            var buttons = Buttons();
            if (cmd == "show numbers")
            {
                snapshot.AddRange(buttons.Take(48));
                Draw(snapshot.Select((b, i) => new KeyValuePair<Rectangle,string>(b.Bounds, (i + 1).ToString())).ToList());
                return new Reply(snapshot.Count == 0 ? "No eligible buttons." : "Numbered " + snapshot.Count + " buttons for 20 seconds.");
            }
            string name = Regex.Replace(cmd.Substring(9), @"^(?:the )|(?: button)$", "");
            var matches = buttons.Where(b => Desktop.Normalize(b.Name) == name).ToList();
            if (matches.Count != 1) return new Reply("Could not identify one visible button named " + name + ".");
            Draw(new List<KeyValuePair<Rectangle,string>> { new KeyValuePair<Rectangle,string>(matches[0].Bounds, matches[0].Name) });
            return new Reply("Marked " + matches[0].Name + ".");
        }
        public Reply Send(string input, Func<string, bool> approve)
        {
            Observe();
            bool completed;
            return SendToTarget(input, approve, focusRevision, false, out completed);
        }
        public Func<string,bool,string> BindWorkflow(Func<string, bool> approve)
        {
            Observe();
            long revision = focusRevision;
            return delegate(string step, bool finding)
            {
                bool completed;
                Reply result = SendToTarget(step, approve, revision, finding, out completed);
                return completed ? null : result.Text;
            };
        }
        Reply SendToTarget(string input, Func<string,bool> approve, long revision, bool finding, out bool completed)
        {
            completed = false;
            IntPtr window = target;
            int process = pid;
            Func<bool> valid = delegate { return Live(window, process) && revision == focusRevision; };
            if (!valid()) return new Reply("The target is unavailable or changed.");
            return Input.Run(input, window, process, approve,
                delegate { return valid() && (GetForegroundWindow() == window || SetForegroundWindow(window)); },
                delegate { return valid() && GetForegroundWindow() == window; }, finding, out completed);
        }
        public void Dispose() { Clear(); poll.Dispose(); expiry.Dispose(); }
    }
}
