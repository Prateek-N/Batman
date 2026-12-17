using System;
using System.Drawing;
using System.Linq;
using System.Speech.Synthesis;
using System.Windows.Forms;
using Microsoft.Win32;

namespace Batman
{
    internal static class Login
    {
        const string Key = @"Software\Microsoft\Windows\CurrentVersion\Run";
        static string Command { get { return "\"" + Application.ExecutablePath + "\" --login"; } }
        public static bool Enabled()
        {
            using (var key = Registry.CurrentUser.OpenSubKey(Key))
                return key != null && String.Equals(key.GetValue("BatmanAssistant") as string, Command, StringComparison.OrdinalIgnoreCase);
        }
        public static void Set(bool enabled)
        {
            using (var key = Registry.CurrentUser.CreateSubKey(Key))
            {
                if (enabled) key.SetValue("BatmanAssistant", Command);
                else key.DeleteValue("BatmanAssistant", false);
            }
        }
    }

    internal sealed class SettingsDialog : Form
    {
        internal readonly CheckBox Startup, Wake, Narrate, FileAccess;
        internal readonly ComboBox Voice;
        internal readonly TextBox Model, ApiRoot, ApiKey;
        internal readonly ComboBox Provider;
        internal readonly CheckBox Forget;
        internal readonly NumericUpDown Volume, Rate;
        readonly Preferences sample = new Preferences();
        readonly WindowsAudio preview;
        public SettingsDialog(Preferences p, VoiceLog log = null)
        {
            Text = "Batman settings"; Font = new Font("Segoe UI", 10);
            FormBorderStyle = FormBorderStyle.FixedDialog; MaximizeBox = MinimizeBox = false;
            StartPosition = FormStartPosition.CenterParent; AutoSize = true; AutoSizeMode = AutoSizeMode.GrowAndShrink;
            var grid = new TableLayoutPanel { AutoSize = true, ColumnCount = 2, Padding = new Padding(16), Dock = DockStyle.Fill };
            Controls.Add(grid);
            Startup = Check(grid, "Start in the tray at sign-in", Login.Enabled());
            Wake = Check(grid, "Listen for hello batman at sign-in", p.WakeAtLogin);
            Wake.Enabled = Startup.Checked;
            Startup.CheckedChanged += delegate { Wake.Enabled = Startup.Checked; };
            Narrate = Check(grid, "Speak final answers in voice sessions", p.SpeakReplies);
            FileAccess = Check(grid, "Local system access (files, apps and mouse speed)", p.SystemAccess);
            Voice = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 245, AccessibleName = "Offline voice" };
            Voice.Items.Add("Windows default voice");
            Voice.Items.AddRange(Kokoro.Names);
            try
            {
                using (var synth = new SpeechSynthesizer())
                    foreach (var v in synth.GetInstalledVoices().Where(v => v.Enabled)) Voice.Items.Add(v.VoiceInfo.Name);
            }
            catch (InvalidOperationException) { }
            Voice.SelectedIndex = Math.Max(0, Voice.Items.IndexOf(p.Voice ?? Kokoro.BatmanVoice));
            Row(grid, "Offline voice", Voice);
            Volume = Number(grid, "Volume", 0, 100, p.Volume);
            Rate = Number(grid, "Speech rate", -10, 10, p.Rate);
            preview = new WindowsAudio(this, sample) { Log = log };
            var play = new Button { Text = "Try the voice", AutoSize = true };
            var previewStatus = new Label { Text = "", AutoSize = true, MaximumSize = new Size(240, 0), Visible = false };
            preview.Transcript = message => previewStatus.Text = message;
            preview.SpokenWord = delegate { if (previewStatus.Text == "Preparing greeting…") previewStatus.Text = Desktop.Greeting; };
            Action stopPreview = delegate { preview.Reset(); play.Text = "Try the voice"; previewStatus.Visible = false; };
            Voice.SelectedIndexChanged += delegate { stopPreview(); };
            Rate.ValueChanged += delegate { stopPreview(); };
            Volume.ValueChanged += delegate { stopPreview(); };
            var speechStatus = new Label { AutoSize = true, MaximumSize = new Size(250, 0) };
            try
            {
                var installed = WindowsAudio.EnglishRecognizer();
                speechStatus.Text = installed == null ? "Install English speech in Windows Settings." :
                    "English (" + installed.Culture.Name + ") available offline";
            }
            catch (Exception ex) { speechStatus.Text = ex.Message; }
            Row(grid, "Wake and command speech", speechStatus);
            play.Click += delegate
            {
                if (play.Text == "Stop preview") { stopPreview(); return; }
                sample.Volume = (int)Volume.Value;
                sample.Rate = (int)Rate.Value;
                sample.Voice = Voice.SelectedIndex == 0 ? "" : Voice.Text;
                play.Text = "Stop preview";
                previewStatus.Text = "Preparing greeting…";
                previewStatus.Visible = true;
                Action<string> error = delegate(string message)
                {
                    stopPreview();
                    MessageBox.Show(this, message, "Voice preview");
                };
                try { preview.Speak(Desktop.Greeting, stopPreview, error); }
                catch (Exception ex) { error(ex.Message); }
            };
            var playback = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.TopDown };
            playback.Controls.AddRange(new Control[] { play, previewStatus });
            Row(grid, "Local playback", playback);
            Provider = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 245, AccessibleName = "Provider" };
            Provider.Items.AddRange(Connections.Names); Provider.SelectedIndex = Math.Max(0, Provider.Items.IndexOf(p.Provider));
            Row(grid, "Question provider", Provider);
            Model = new TextBox { Width = 245, Text = p.Model, AccessibleName = "Model ID" };
            Row(grid, "Model ID", Model);
            ApiRoot = new TextBox { Width = 245, Text = p.ApiRoot, AccessibleName = "Custom API root", Enabled = Provider.Text == "OpenAI-compatible" };
            Row(grid, "Custom API root", ApiRoot);
            ApiKey = new TextBox { Width = 245, UseSystemPasswordChar = true, AccessibleName = "New API key", Enabled = Provider.SelectedIndex > 0 };
            Row(grid, "New API key", ApiKey);
            Forget = Check(grid, "Remove saved key for this API root", false); Forget.Enabled = ApiKey.Enabled;
            Provider.SelectedIndexChanged += delegate {
                ApiKey.Clear(); Forget.Checked = false; Model.Clear(); ApiRoot.Enabled = Provider.Text == "OpenAI-compatible";
                ApiKey.Enabled = Forget.Enabled = Provider.SelectedIndex > 0;
            };
            ApiRoot.TextChanged += delegate { ApiKey.Clear(); Forget.Checked = false; };
            var devices = new Button { Text = "Windows sound devices", AutoSize = true };
            devices.Click += delegate { try { Desktop.Launch("ms-settings:sound"); } catch (Exception ex) { MessageBox.Show(this, ex.Message); } };
            Row(grid, "Default mic", new Label { AutoSize = true, MaximumSize = new Size(245, 0), Text = WindowsAudio.DefaultInput() });
            Row(grid, "Input and output", devices);
            var actions = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.LeftToRight };
            var save = new Button { Text = "Save", DialogResult = DialogResult.OK };
            var cancel = new Button { Text = "Cancel", DialogResult = DialogResult.Cancel };
            actions.Controls.AddRange(new Control[] { save, cancel });
            Row(grid, "", actions); AcceptButton = save; CancelButton = cancel;
        }
        protected override void Dispose(bool disposing)
        {
            if (disposing && preview != null) preview.Dispose();
            base.Dispose(disposing);
        }
        static CheckBox Check(TableLayoutPanel grid, string text, bool value)
        {
            var c = new CheckBox { Text = text, Checked = value, AutoSize = true };
            grid.Controls.Add(c, 0, grid.RowCount++); grid.SetColumnSpan(c, 2); return c;
        }
        static void Row(TableLayoutPanel grid, string label, Control control)
        {
            int i = grid.RowCount++; grid.Controls.Add(new Label { Text = label, AutoSize = true, Anchor = AnchorStyles.Left }, 0, i);
            grid.Controls.Add(control, 1, i);
        }
        static NumericUpDown Number(TableLayoutPanel grid, string label, int min, int max, int value)
        {
            var c = new NumericUpDown { Minimum = min, Maximum = max, Value = Math.Max(min, Math.Min(max, value)), AccessibleName = label };
            Row(grid, label, c); return c;
        }
        public void Apply(Preferences p)
        {
            if (Provider.SelectedIndex > 0)
            {
                Uri root = Connections.Root(Provider.Text, ApiRoot.Text);
                if (Forget.Checked || ApiKey.Text.Length > 0) Connections.SaveKey(root, Forget.Checked ? "" : ApiKey.Text);
            }
            if (!String.IsNullOrWhiteSpace(p.ApiRoot) && p.ApiRoot != ApiRoot.Text.Trim() && Provider.Text == "OpenAI-compatible")
            {
                var old = Connections.Root("OpenAI-compatible", p.ApiRoot);
                if (old != Connections.Root(Provider.Text, ApiRoot.Text)) Connections.SaveKey(old, "");
            }
            if (Startup.Checked != Login.Enabled()) Login.Set(Startup.Checked);
            p.WakeAtLogin = Startup.Checked && Wake.Checked; p.SpeakReplies = Narrate.Checked; p.SystemAccess = FileAccess.Checked;
            p.Voice = Voice.SelectedIndex == 0 ? "" : Voice.Text; p.Volume = (int)Volume.Value; p.Rate = (int)Rate.Value;
            p.Model = Model.Text.Trim(); p.Provider = Provider.Text; p.ApiRoot = ApiRoot.Text.Trim(); Storage.Save("settings.json", p);
        }
    }

    internal sealed class Review : Form
    {
        readonly Timer expiry = new Timer { Interval = 24000 };
        readonly Timer release = new Timer { Interval = 25 };
        public Review(string action)
        {
            Text = "Batman · Review action"; Font = new Font("Segoe UI", 10); StartPosition = FormStartPosition.CenterParent;
            ClientSize = new Size(490, 200); MinimizeBox = MaximizeBox = false; TopMost = true;
            var details = new TextBox { Text = action, ReadOnly = true, Multiline = true, Dock = DockStyle.Fill,
                ScrollBars = ScrollBars.Both, AccessibleName = "Proposed action" };
            var buttons = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 44, FlowDirection = FlowDirection.RightToLeft };
            var cancel = new Button { Text = "Cancel", DialogResult = DialogResult.Cancel, AutoSize = true };
            var allow = new Button { Text = "Allow once (Ctrl+Shift+Enter)", DialogResult = DialogResult.OK, AutoSize = true };
            buttons.Controls.AddRange(new Control[] { cancel, allow }); Controls.Add(details); Controls.Add(buttons);
            CancelButton = cancel; Shown += delegate { cancel.Focus(); expiry.Start(); };
            expiry.Tick += delegate { DialogResult = DialogResult.Cancel; Close(); };
            release.Tick += delegate
            {
                if (!ContainsFocus) { release.Stop(); return; }
                if (ModifierKeys == Keys.None && !Input.Held(Keys.Enter))
                {
                    release.Stop();
                    DialogResult = DialogResult.OK;
                }
            };
        }
        protected override bool ProcessCmdKey(ref Message msg, Keys keys)
        {
            if (keys != (Keys.Control | Keys.Shift | Keys.Enter)) return base.ProcessCmdKey(ref msg, keys);
            if (ContainsFocus) release.Start();
            return true;
        }
        protected override void Dispose(bool disposing)
        {
            if (disposing) { expiry.Dispose(); release.Dispose(); }
            base.Dispose(disposing);
        }
    }
}
