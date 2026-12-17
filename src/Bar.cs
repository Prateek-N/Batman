using System;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Win32;
using Timer = System.Windows.Forms.Timer;

namespace Batman
{
    internal sealed class Bar : Form
    {
        const string Guide = "Local commands\r\n" +
            "open calculator · open notes · open downloads · open sound settings\r\n" +
            "what time is it · screenshot · go to sleep · stop listening\r\n\r\n" +
            "Accessible buttons in the last active window\r\nshow numbers · click 2 · hide numbers · point to the Search button · label Look here\r\n\r\n" +
            "Reviewed input\r\nnew tab · find on page · page down · scroll up · type literal text (Notepad or Word)\r\n\r\n" +
            "Questions (choose a provider and model in Settings)\r\n" +
            "ask Explain a leap year\r\nscreen What does this message mean?\r\n\r\n" +
            "Local system access (enable in Settings)\r\nopen installed app chrome\r\n" +
            "find in downloads \"invoice\"\r\nread file \"C:\\Work\\note.txt\"\r\n" +
            "create folder \"C:\\Work\\Drafts\"\r\ncopy file \"C:\\Work\\note.txt\" to \"C:\\Work\\Drafts\\note.txt\"\r\n\r\n" +
            "Workflows\r\nsave workflow morning [\"open notes\",\"wait\",\"open calculator\"]\r\n" +
            "list workflows · run workflow morning · delete workflow morning\r\n\r\n" +
            "Say hello batman to start. Use Stop or the Esc shortcut to interrupt playback.";
        readonly Preferences prefs;
        readonly Session session;
        readonly LocalChat chat = new LocalChat();
        readonly Gateway gateway = new Gateway();
        readonly Batman.Controls targets = new Batman.Controls();
        readonly Label status = new Label(), sharing = new Label();
        readonly TextBox entry = new TextBox(), output = new TextBox();
        readonly NotifyIcon tray = new NotifyIcon();
        readonly Timer silence = new Timer { Interval = 15000 };
        readonly Button wake;
        bool exiting, settingsOpen, locked, resumeWake, escRegistered, toggleRegistered, disposed;
        int interruptions;
        Form modal;
        string shortcut = "tray";
        [DllImport("user32.dll")] static extern bool RegisterHotKey(IntPtr window, int id, uint modifiers, uint key);
        [DllImport("user32.dll")] static extern bool UnregisterHotKey(IntPtr window, int id);
        [DllImport("user32.dll")] static extern bool SetProcessDPIAware();
        [DllImport("dwmapi.dll")] static extern int DwmFlush();
        [DllImport("user32.dll")] static extern IntPtr OpenInputDesktop(uint flags, bool inherit, uint access);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern bool GetUserObjectInformation(IntPtr desktop, int kind, StringBuilder value, int size, out int used);
        [DllImport("user32.dll")] static extern bool CloseDesktop(IntPtr desktop);
        static bool InteractiveDesktop()
        {
            IntPtr desktop = OpenInputDesktop(0, false, 1);
            if (desktop == IntPtr.Zero) return false;
            try
            {
                var name = new StringBuilder(128); int used;
                return GetUserObjectInformation(desktop, 2, name, name.Capacity * 2, out used) &&
                    String.Equals(name.ToString(), "Default", StringComparison.OrdinalIgnoreCase);
            }
            finally { CloseDesktop(desktop); }
        }

        public Bar(bool login)
        {
            SetProcessDPIAware();
            prefs = Storage.Load<Preferences>("settings.json");
            Text = "Batman"; AccessibleName = "Batman command bar";
            Font = new Font("Segoe UI", 10); BackColor = Color.FromArgb(26, 29, 34); ForeColor = Color.WhiteSmoke;
            TopMost = true; StartPosition = FormStartPosition.Manual; ShowInTaskbar = false;
            ClientSize = new Size(590, 253); MinimumSize = new Size(510, 260);
            Rectangle work = Screen.PrimaryScreen.WorkingArea;
            Location = new Point(work.Left + Math.Max(0, (work.Width - Width) / 2), work.Top + 18);
            var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 5, Padding = new Padding(12, 6, 12, 10) };
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 30));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 37));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 40));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 24));
            Controls.Add(layout);
            status.Dock = DockStyle.Fill; status.TextAlign = ContentAlignment.MiddleLeft; status.ForeColor = Color.Khaki; layout.Controls.Add(status);
            var line = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, Margin = Padding.Empty };
            line.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100)); line.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            entry.Dock = DockStyle.Fill; entry.AccessibleName = "Type a command or question"; entry.MaxLength = 5000;
            var run = Button("Run", delegate { SendTyped(); }); line.Controls.Add(entry); line.Controls.Add(run); layout.Controls.Add(line);
            entry.KeyDown += delegate(object s, KeyEventArgs e) { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; SendTyped(); } };
            var actions = new FlowLayoutPanel { Dock = DockStyle.Fill, WrapContents = false, Margin = Padding.Empty };
            wake = Button("Enable hello batman", delegate { if (!locked) session.Arm(); });
            actions.Controls.AddRange(new Control[] { wake, Button("Listen", delegate { if (!locked) session.Manual(); }),
                Button("Stop", FullStop), Button("Settings", Settings), Button("Commands", delegate { ReplyText(Guide); }) });
            layout.Controls.Add(actions);
            output.Multiline = true; output.ReadOnly = true; output.Dock = DockStyle.Fill; output.ScrollBars = ScrollBars.Vertical;
            output.BackColor = Color.FromArgb(36, 40, 47); output.ForeColor = Color.WhiteSmoke; output.BorderStyle = BorderStyle.FixedSingle;
            output.AccessibleName = "Final answer"; output.Text = "Type a command, or enable hello batman for offline voice.";
            layout.Controls.Add(output); sharing.Dock = DockStyle.Fill; sharing.TextAlign = ContentAlignment.MiddleLeft;
            sharing.Text = "Screen sharing off"; layout.Controls.Add(sharing);
            session = new Session(new WindowsAudio(this, prefs), Dispatch, ShowState, ReplyText, delegate { return prefs.SpeakReplies; });
            var menu = new ContextMenuStrip();
            var showItem = menu.Items.Add("Show command bar", null, delegate { Reveal(); });
            menu.Items.Add("Listen for hello batman", null, delegate { if (!locked && !settingsOpen && modal == null) session.Arm(); });
            menu.Items.Add("Stop", null, delegate { FullStop(); });
            menu.Items.Add("Settings", null, delegate { Settings(); });
            menu.Items.Add("Quit", null, delegate { exiting = true; FullStop(); Close(); });
            tray.Icon = SystemIcons.Application; tray.Text = "Batman"; tray.ContextMenuStrip = menu; tray.Visible = true;
            tray.DoubleClick += delegate { Reveal(); };
            silence.Tick += delegate { silence.Stop(); session.Timeout(); };
            SystemEvents.SessionSwitch += SessionChanged; SystemEvents.PowerModeChanged += PowerChanged;
            Shown += delegate
            {
                if (RegisterHotKey(Handle, 1, 0x4002, 0x20)) { toggleRegistered = true; shortcut = "Ctrl+Space"; }
                else if (RegisterHotKey(Handle, 1, 0x4001, 0x20)) { toggleRegistered = true; shortcut = "Alt+Space"; }
                showItem.Text = "Show command bar (" + shortcut + ")";
                ShowState(Phase.Off);
                if (login)
                {
                    Hide();
                    if (prefs.WakeAtLogin && !locked)
                    {
                        if (InteractiveDesktop()) session.Arm(); else { locked = true; resumeWake = true; }
                    }
                }
            };
            FormClosing += delegate(object sender, FormClosingEventArgs e)
            {
                if (!exiting && e.CloseReason == CloseReason.UserClosing) { e.Cancel = true; Hide(); }
            };
        }
        static Button Button(string text, Action action)
        {
            var b = new Button { Text = text, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink,
                ForeColor = SystemColors.ControlText, UseVisualStyleBackColor = true, AccessibleName = text };
            b.Click += delegate { action(); }; return b;
        }
        protected override bool ShowWithoutActivation { get { return true; } }
        public void Reveal() { if (locked) return; if (modal != null) { modal.Activate(); return; } Show(); Activate(); entry.Focus(); }
        public void Post(Action action)
        {
            if (!IsHandleCreated || IsDisposed) return;
            try { BeginInvoke(action); } catch (InvalidOperationException) { }
        }
        void ReplyText(string text) { output.Text = text; }
        void SendTyped()
        {
            if (locked || settingsOpen) return;
            string cmd = entry.Text; entry.Clear(); session.Submit(cmd, false);
        }
        void ShowState(Phase state)
        {
            silence.Stop();
            string label;
            switch (state)
            {
                case Phase.Waiting: label = "Waiting for hello batman · local microphone"; break;
                case Phase.Listening: label = "Listening for a command · local microphone"; silence.Start(); break;
                case Phase.Greeting: label = "Speaking greeting · microphone off"; Show(); break;
                case Phase.Working: label = "Working · microphone off"; break;
                case Phase.Speaking: label = "Speaking · microphone off"; break;
                default: label = "Ready · microphone off"; break;
            }
            bool active = state != Phase.Off && state != Phase.Waiting;
            if (active && !escRegistered) escRegistered = RegisterHotKey(Handle, 2, 0x4000, 0x1B);
            if (!active && escRegistered) { UnregisterHotKey(Handle, 2); escRegistered = false; }
            status.Text = label + (active && escRegistered ? "  ·  Esc stops" : "");
            sharing.Text = "Screen sharing off";
            tray.Text = "Batman · " + label;
            wake.Enabled = !session.Armed;
        }
        public void FullStop()
        {
            interruptions++; resumeWake = false; session.Stop(); targets.Clear();
            if (modal != null) { modal.DialogResult = DialogResult.Cancel; modal.Close(); }
            sharing.Text = "Screen sharing off"; ReplyText("Stopped.");
        }
        void SuspendSession()
        {
            if (locked) return;
            bool restore = session.Armed; locked = true; FullStop(); resumeWake = restore; Hide();
        }
        void ResumeSession()
        {
            if (!locked) return;
            locked = false; if (resumeWake) session.Arm(); resumeWake = false;
        }
        void SessionChanged(object sender, SessionSwitchEventArgs e)
        {
            switch (e.Reason)
            {
                case SessionSwitchReason.SessionLock: case SessionSwitchReason.SessionLogoff:
                case SessionSwitchReason.ConsoleDisconnect: case SessionSwitchReason.RemoteDisconnect:
                    Post(SuspendSession); break;
                case SessionSwitchReason.SessionUnlock: case SessionSwitchReason.ConsoleConnect: case SessionSwitchReason.RemoteConnect:
                    Post(ResumeSession); break;
            }
        }
        void PowerChanged(object sender, PowerModeChangedEventArgs e)
        {
            if (e.Mode == PowerModes.Suspend) Post(SuspendSession);
            if (e.Mode == PowerModes.Resume) Post(delegate { if (InteractiveDesktop()) ResumeSession(); });
        }
        protected override void WndProc(ref Message m)
        {
            if (m.Msg == 0x312)
            {
                if ((int)m.WParam == 2) FullStop();
                else if (modal != null) modal.Activate();
                else if (Visible) Hide(); else Reveal();
                return;
            }
            base.WndProc(ref m);
        }
        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (keyData == Keys.Escape) { if (session.State == Phase.Off) Hide(); else FullStop(); return true; }
            return base.ProcessCmdKey(ref msg, keyData);
        }
        void Settings()
        {
            if (locked || modal != null) return;
            bool rearm = session.Armed;
            int epoch = interruptions;
            session.Stop(); targets.Clear(); sharing.Text = "Screen sharing off"; settingsOpen = true;
            try
            {
                using (var dialog = new SettingsDialog(prefs))
                {
                    modal = dialog;
                    if (dialog.ShowDialog(this) == DialogResult.OK) dialog.Apply(prefs);
                }
            }
            catch (Exception ex) { ReplyText("Settings error. " + ex.Message); }
            finally
            {
                modal = null; settingsOpen = false;
                if (!locked && rearm && interruptions == epoch) session.Arm();
            }
        }
        bool Approve(string action)
        {
            if (locked || modal != null) return false;
            using (var review = new Review(action))
            {
                modal = review;
                try { return review.ShowDialog(this) == DialogResult.OK && !locked; }
                finally { modal = null; }
            }
        }
        T WithoutBar<T>(Func<T> capture)
        {
            bool visible = Visible;
            Hide();
            try { DwmFlush(); return capture(); }
            finally { if (visible && !locked) Show(); }
        }
        async Task<Reply> Dispatch(string input, bool voice, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            string cmd = Desktop.Normalize(input);
            if (cmd == "help" || cmd == "commands") return new Reply(Guide, true);
            if (Batman.Controls.Reserved(cmd)) return targets.Run(input, Approve);
            if (Input.Reserved(input)) return targets.Send(input, Approve);
            string local = Desktop.Execute(input, Desktop.Launch);
            if (local != null) return new Reply(local);
            if (cmd.StartsWith("open installed app ", StringComparison.Ordinal))
                return InstalledApps.Open(cmd.Substring(19), prefs.SystemAccess, Approve);
            if (Files.Reserved(input)) return await Files.Run(input, prefs.SystemAccess, Approve, token);
            if (Workflows.Reserved(input)) return await Workflows.Run(input, voice, Desktop.Launch, token);
            if (cmd == "screenshot")
            {
                if (!Approve("Copy the primary screen to the Windows clipboard?")) return new Reply("Cancelled.");
                token.ThrowIfCancellationRequested();
                WithoutBar(delegate
                {
                    var bounds = Screen.PrimaryScreen.Bounds;
                    using (var bitmap = new Bitmap(bounds.Width, bounds.Height))
                    {
                        using (var g = Graphics.FromImage(bitmap)) g.CopyFromScreen(bounds.Location, Point.Empty, bounds.Size);
                        Clipboard.SetImage(bitmap);
                    }
                    return true;
                });
                return new Reply("Copied the primary screen to the clipboard.");
            }
            string request = input.Trim();
            bool screen = cmd == "what does the message on my screen mean" || request.StartsWith("screen ", StringComparison.OrdinalIgnoreCase);
            bool ask = request.StartsWith("ask ", StringComparison.OrdinalIgnoreCase);
            if (!screen && !ask) return new Reply("Unknown command. Choose Commands, or use ask followed by a question.");
            if (ask || (screen && request.StartsWith("screen ", StringComparison.OrdinalIgnoreCase))) request = request.Substring(request.IndexOf(' ') + 1).Trim();
            try
            {
                if (prefs.Provider != "Local Ollama")
                {
                    var root = Connections.Root(prefs.Provider, prefs.ApiRoot);
                    if (String.IsNullOrWhiteSpace(prefs.Model)) return new Reply("Enter a model ID in Settings.");
                    string key = Connections.ReadKey(root);
                    if (key.Length == 0 && prefs.Provider != "OpenAI-compatible") return new Reply("Enter the provider API key in Settings.");
                    string data = screen ? "question and one primary-screen image" : "question";
                    if (!Approve("Send this " + data + " to " + prefs.Provider + " and its model provider?\r\n" +
                        root.AbsoluteUri + "\r\nModel: " + prefs.Model + "\r\n\r\n" + request)) return new Reply("Cancelled.");
                    token.ThrowIfCancellationRequested();
                    sharing.Text = screen ? "Sharing one image · " + root.Host : "Sending text · " + root.Host;
                    sharing.Refresh();
                    return await gateway.Ask(root, prefs.Model, key, request, screen ? WithoutBar(LocalChat.CaptureBase64) : null, token);
                }
                return await chat.Ask(prefs.Model, request, screen ? (Func<string>)delegate
                {
                    if (!Approve("Send one primary-screen image to local Ollama (127.0.0.1), model " + prefs.Model + "?")) return null;
                    token.ThrowIfCancellationRequested();
                    sharing.Text = "Sharing one image with local Ollama · " + prefs.Model; sharing.Refresh();
                    return WithoutBar(LocalChat.CaptureBase64);
                } : null, token);
            }
            catch (OperationCanceledException) { if (token.IsCancellationRequested) throw; return new Reply("The selected provider timed out."); }
            finally { if (!token.IsCancellationRequested) sharing.Text = "Screen sharing off"; }
        }
        protected override void Dispose(bool disposing)
        {
            if (disposing && !disposed)
            {
                disposed = true;
                SystemEvents.SessionSwitch -= SessionChanged; SystemEvents.PowerModeChanged -= PowerChanged;
                session.Dispose(); silence.Dispose(); chat.Dispose(); gateway.Dispose(); targets.Dispose();
                if (toggleRegistered) UnregisterHotKey(Handle, 1);
                tray.Visible = false; tray.ContextMenuStrip.Dispose(); tray.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
