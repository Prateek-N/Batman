using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows.Forms;
using System.Drawing;

namespace Batman
{
    // Callers supply event names and numeric metadata. Free dictation, replies and
    // exception messages belong only on the live bar.
    internal sealed class VoiceLog
    {
        const int Limit = 256 * 1024;
        readonly string file = Path.Combine(Storage.Root, "voice.log");
        readonly string previous = Path.Combine(Storage.Root, "voice.previous.log");
        public event Action<string> Changed;
        public bool Enabled = true;
        public string Folder { get { return Path.GetDirectoryName(file); } }
        public static string Command(string words)
        {
            string cmd = Desktop.Normalize(words);
            if (cmd == Desktop.Wake) return "wake";
            if (cmd.StartsWith(Desktop.Wake + " ")) cmd = cmd.Substring(Desktop.Wake.Length + 1);
            cmd = SpokenCommands.Canonical(cmd);
            if (Desktop.Commands.Contains(cmd) || Input.Phrases.Contains(cmd) ||
                cmd == "go to sleep" || cmd == "stop" || cmd == "stop listening") return cmd;
            if (cmd.StartsWith("open ")) return "other app";
            if (cmd.StartsWith("ask ") || cmd.StartsWith("screen ")) return "model question";
            return "other command";
        }
        public static string Error(Exception ex)
        {
            return ex.GetType().Name + " 0x" + ex.HResult.ToString("X8");
        }
        public void Write(string message)
        {
            if (!Enabled) return;
            string line = DateTimeOffset.Now.ToString("yyyy-MM-dd HH:mm:ss.fff zzz", CultureInfo.InvariantCulture)
                + "  " + message + Environment.NewLine;
            try
            {
                Directory.CreateDirectory(Folder);
                if (File.Exists(file) && new FileInfo(file).Length >= Limit)
                {
                    if (File.Exists(previous)) File.Replace(file, previous, null);
                    else File.Move(file, previous);
                }
                File.AppendAllText(file, line, new UTF8Encoding(false));
            }
            catch (Exception ex) { line = "Could not save log. " + Error(ex) + Environment.NewLine + line; }
            if (Changed != null) Changed(line);
        }
        public string Read()
        {
            try
            {
                return (File.Exists(previous) ? File.ReadAllText(previous) : "") +
                    (File.Exists(file) ? File.ReadAllText(file) : "");
            }
            catch (Exception ex) { return "Could not read voice log. " + Error(ex) + Environment.NewLine; }
        }
        public void Clear()
        {
            if (!Directory.Exists(Folder)) return;
            File.Delete(previous);
            File.Delete(file);
        }
    }

    internal sealed class LogWindow : Form
    {
        readonly TextBox lines = new TextBox();
        readonly VoiceLog log;
        public LogWindow(VoiceLog log, Action<bool> setEnabled)
        {
            this.log = log;
            Text = "Batman · Voice logs";
            Font = new Font("Segoe UI", 10);
            ClientSize = new Size(790, 420);
            MinimumSize = new Size(530, 310);
            StartPosition = FormStartPosition.CenterScreen;
            var footer = new FlowLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true, Padding = new Padding(6) };
            var copy = new Button { Text = "Copy logs", AutoSize = true };
            var folder = new Button { Text = "Open folder", AutoSize = true };
            var clear = new Button { Text = "Clear logs", AutoSize = true };
            var enabled = new CheckBox { Text = "Save local diagnostics", AutoSize = true, Checked = log.Enabled };
            enabled.CheckedChanged += delegate { Try(delegate { setEnabled(enabled.Checked); }); };
            copy.Click += delegate { Try(delegate { if (lines.TextLength > 0) Clipboard.SetText(lines.Text); }); };
            folder.Click += delegate { Try(delegate { Directory.CreateDirectory(log.Folder); Desktop.Launch(log.Folder); }); };
            clear.Click += delegate { Try(delegate { log.Clear(); lines.Clear(); }); };
            footer.Controls.AddRange(new Control[] { copy, folder, clear, enabled });
            lines.Multiline = true;
            lines.ReadOnly = true;
            lines.Font = new Font("Consolas", 10);
            lines.Dock = DockStyle.Fill;
            lines.ScrollBars = ScrollBars.Both;
            lines.WordWrap = false;
            lines.AccessibleName = "Voice events";
            lines.Text = log.Read();
            Controls.Add(lines);
            Controls.Add(footer);
            Shown += delegate { lines.SelectionStart = lines.TextLength; lines.ScrollToCaret(); };
            log.Changed += Append;
        }
        void Try(Action action)
        {
            try { action(); }
            catch (Exception ex) { MessageBox.Show(this, ex.Message, Text); }
        }
        void Append(string line)
        {
            if (lines.TextLength > 524288) lines.Text = log.Read();
            else lines.AppendText(line);
        }
        protected override void Dispose(bool disposing)
        {
            if (disposing && log != null) log.Changed -= Append;
            base.Dispose(disposing);
        }
    }
}
