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
            get { return Targets.Keys.Concat(new[] { "what time is it", "what day is it", "help" }); }
        }
        public static string Normalize(string input)
        {
            return String.Join(" ", (input ?? "").Split((char[])null, StringSplitOptions.RemoveEmptyEntries)).ToLowerInvariant();
        }
        public static string Execute(string input, Action<string> launch)
        {
            string command = Normalize(input);
            string target;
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
                            try { visible |= process.SessionId == current.SessionId && process.MainWindowHandle != IntPtr.Zero; }
                            catch (InvalidOperationException) { /* The launcher exited. */ }
                        }
                        if (visible) return new Reply("Calculator is open.");
                    }
                    await Task.Delay(120, token);
                }
            }
            return new Reply("Windows received the request, but I couldn't confirm a Calculator window.");
        }
        public static void Launch(string target)
        {
            using (Process process = Process.Start(new ProcessStartInfo(target) { UseShellExecute = true })) { }
        }
    }
}
