using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;

namespace Batman
{
    internal static class Desktop
    {
        public const string Wake = "hello batman";
        public const string Greeting = "hello what i can do for you today";
        static readonly Dictionary<string, string> Targets = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            {"open calculator", SystemFile("calc.exe")}, {"open notes", SystemFile("notepad.exe")},
            {"open notepad", SystemFile("notepad.exe")}, {"open files", Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe")},
            {"open settings", "ms-settings:"}, {"open sound settings", "ms-settings:sound"},
            {"open display settings", "ms-settings:display"}, {"open microphone settings", "ms-settings:privacy-microphone"},
            {"open camera", "microsoft.windows.camera:"},
            {"open paint", SystemFile("mspaint.exe")}, {"open task manager", SystemFile("Taskmgr.exe")},
            {"open whatsapp", "whatsapp:"},
            {"open youtube", "https://www.youtube.com/"}, {"open google", "https://www.google.com/"},
            {"open music", Folder(Environment.SpecialFolder.MyMusic)},
            {"open desktop", Folder(Environment.SpecialFolder.DesktopDirectory)},
            {"open downloads", Downloads()}, {"open my downloads folder", Downloads()},
            {"open documents", Folder(Environment.SpecialFolder.MyDocuments)},
            {"open pictures", Folder(Environment.SpecialFolder.MyPictures)}, {"open videos", Folder(Environment.SpecialFolder.MyVideos)}
        };
        static string SystemFile(string name) { return Path.Combine(Environment.SystemDirectory, name); }
        static string Folder(Environment.SpecialFolder folder) { return Environment.GetFolderPath(folder); }

        [DllImport("shell32.dll")]
        static extern int SHGetKnownFolderPath(ref Guid folder, uint flags, IntPtr token, out IntPtr path);
        public static string Downloads()
        {
            Guid id = new Guid("374DE290-123F-4565-9164-39C4925E467B");
            IntPtr path;
            int result = SHGetKnownFolderPath(ref id, 0, IntPtr.Zero, out path);
            try { return result == 0 ? Marshal.PtrToStringUni(path) : Path.Combine(Folder(Environment.SpecialFolder.UserProfile), "Downloads"); }
            finally { Marshal.FreeCoTaskMem(path); }
        }
        public static IEnumerable<string> Commands
        {
            get
            {
                return Targets.Keys.Concat(SpokenCommands.Programs.Keys.Concat(SpokenCommands.Apps.Keys).Select(name => "open " + name))
                    .Concat(new[] { "open browser", "what time is it", "what day is it", "help" });
            }
        }
        public static string Normalize(string input)
        {
            return String.Join(" ", (input ?? "").Split((char[])null, StringSplitOptions.RemoveEmptyEntries)).ToLowerInvariant();
        }
        public static string Execute(string input, Action<string> launch)
        {
            string command = Normalize(SpokenCommands.Canonical(input));
            string target;
            if (command.StartsWith("open ") && SpokenCommands.Apps.TryGetValue(command.Substring(5), out target))
            {
                launch(@"shell:AppsFolder\" + target);
                return "Windows accepted the request to " + command + ".";
            }
            if (command == "open browser")
            {
                var executable = new System.Text.StringBuilder(1024);
                uint size = (uint)executable.Capacity;
                if (AssocQueryString(0x1000, 2, "https", "open", executable, ref size) != 0 || !File.Exists(executable.ToString()))
                    throw new FileNotFoundException("I couldn't find a default browser. Try open Chrome or open Edge.");
                launch(executable.ToString());
                return "Windows accepted the request to open your browser.";
            }
            if (command.StartsWith("open ") && SpokenCommands.Programs.TryGetValue(command.Substring(5), out target))
            {
                string file = SpokenCommands.RegisteredPath(target);
                if (file == null) throw new FileNotFoundException("Windows couldn't find " + command.Substring(5) + " in its registered apps.");
                launch(file);
                return "Windows accepted the request to " + command + ".";
            }
            if (Targets.TryGetValue(command, out target))
            {
                if (String.IsNullOrEmpty(target)) throw new IOException("Windows could not resolve that folder.");
                launch(target);
                return "Windows accepted the request to open " + command.Substring(5) + ".";
            }
            if (command == "what time is it") return DateTime.Now.ToShortTimeString();
            if (command == "what day is it") return DateTime.Today.ToLongDateString();
            if (command == "help") return String.Join(Environment.NewLine, Commands.OrderBy(s => s));
            return null;
        }
        [DllImport("shlwapi.dll", CharSet = CharSet.Unicode)]
        static extern int AssocQueryString(uint flags, uint kind, string association, string verb,
            System.Text.StringBuilder value, ref uint size);
        public static async Task<Reply> OpenCalculator(CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            Launch(Targets["open calculator"]);
            var elapsed = Stopwatch.StartNew();
            using (var current = Process.GetCurrentProcess())
            {
                while (elapsed.Elapsed < TimeSpan.FromSeconds(8))
                {
                    token.ThrowIfCancellationRequested();
                    foreach (var name in new[] { "CalculatorApp", "Calculator", "calc" })
                    {
                        bool visible = false;
                        foreach (var process in Process.GetProcessesByName(name))
                        using (process)
                        {
                            try { visible |= process.SessionId == current.SessionId && CalculatorWindow.Find(process) != IntPtr.Zero; }
                            catch (InvalidOperationException) { /* The launcher exited. */ }
                        }
                        if (visible) return Reply.Completed("Calculator is open.");
                    }
                    await Task.Delay(120, token);
                }
            }
            return new Reply("Windows received the request, but I couldn't confirm a Calculator window.", false, "Unconfirmed");
        }
        public static void Launch(string target)
        {
            if (target.StartsWith(@"shell:AppsFolder\", StringComparison.Ordinal))
            {
                IntPtr item;
                uint attributes;
                int hr = SHParseDisplayName(target, IntPtr.Zero, out item, 0, out attributes);
                if (hr < 0 || item == IntPtr.Zero) throw new IOException("Windows couldn't find that app in the Start menu.");
                Marshal.FreeCoTaskMem(item);
            }
            using (Process process = Process.Start(new ProcessStartInfo(target) { UseShellExecute = true })) { }
        }
        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        static extern int SHParseDisplayName(string name, IntPtr context, out IntPtr pidl, uint attributes, out uint result);
    }
}
