using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Microsoft.Win32;
using System.IO;

namespace Batman
{
    internal static class SpokenCommands
    {
        // Only fixed app names are eligible for the more tolerant launch threshold.
        static readonly Dictionary<string, string> aliases = new Dictionary<string, string>
        {
            { "calc", "calculator" }, { "note pad", "notepad" }, { "file explorer", "files" },
            { "windows explorer", "files" }, { "my documents", "documents" }, { "my downloads", "downloads" },
            { "downloads folder", "downloads" }, { "windows settings", "settings" },
            { "google chrome", "chrome" }, { "microsoft edge", "edge" }, { "visual studio code", "vs code" },
            { "v s code", "vs code" }, { "microsoft word", "word" }, { "microsoft excel", "excel" },
            { "power point", "powerpoint" }, { "microsoft teams", "teams" }, { "you tube", "youtube" },
            { "chat g p t", "chatgpt" }, { "chat gpt", "chatgpt" }, { "codex", "chatgpt" },
            { "store", "microsoft store" }, { "to do", "microsoft to do" }, { "whats app", "whatsapp" },
            { "web browser", "browser" }, { "my browser", "browser" }
        };
        // Only these fixed Windows application IDs can be passed to the shell.
        internal static readonly Dictionary<string, string> Apps = new Dictionary<string, string>
        {
            { "chatgpt", "OpenAI.Codex_2p2nqsd0c76g0!App" }, { "claude", "Claude_pzs8sxrjxfjjc!Claude" },
            { "cursor", "Anysphere.Cursor" }, { "teams", "MSTeams_8wekyb3d8bbwe!MSTeams" },
            { "clock", "Microsoft.WindowsAlarms_8wekyb3d8bbwe!App" },
            { "snipping tool", "Microsoft.ScreenSketch_8wekyb3d8bbwe!App" },
            { "microsoft store", "Microsoft.WindowsStore_8wekyb3d8bbwe!App" },
            { "microsoft to do", "Microsoft.Todos_8wekyb3d8bbwe!App" }
        };
        internal static readonly Dictionary<string, string> Programs = new Dictionary<string, string>
        {
            { "chrome", "chrome.exe" }, { "edge", "msedge.exe" }, { "firefox", "firefox.exe" },
            { "brave", "brave.exe" }, { "vs code", "Code.exe" }, { "word", "WINWORD.EXE" },
            { "excel", "EXCEL.EXE" }, { "powerpoint", "POWERPNT.EXE" }, { "outlook", "OUTLOOK.EXE" },
            { "slack", "slack.exe" }, { "spotify", "Spotify.exe" }
        };
        public static readonly string[] Openers = { "open", "launch", "start" };
        public static readonly string[] Polite = { "please", "can you", "could you", "can you please", "could you please" };
        public static readonly string[] Names = Desktop.Commands.Where(c => c.StartsWith("open "))
            .Select(c => c.Substring(5)).Concat(aliases.Keys).Distinct().ToArray();

        // Match the complete phrase. Never search a sentence for an embedded action.
        static readonly Regex open = new Regex(@"^(?:(?:" + String.Join("|", Polite) + @") )?(?:" +
            String.Join("|", Openers) + @") (?:the )?(.+?)(?: please| for me)?$");
        public static string Canonical(string words)
        {
            var match = open.Match(Desktop.Normalize(words).TrimEnd('.', '?', '!'));
            if (!match.Success) return words;
            string name = match.Groups[1].Value;
            if (!Names.Contains(name)) return words;
            string resolved;
            return "open " + (aliases.TryGetValue(name, out resolved) ? resolved : name);
        }
        public static bool IsLaunch(string words)
        {
            string cmd = Canonical(words);
            return cmd.StartsWith("open ", StringComparison.Ordinal) && Desktop.Commands.Contains(cmd);
        }
        public static string RegisteredPath(string executable)
        {
            const string path = @"SOFTWARE\Microsoft\Windows\CurrentVersion\App Paths\";
            foreach (RegistryHive hive in new[] { RegistryHive.LocalMachine, RegistryHive.CurrentUser })
            foreach (RegistryView view in new[] { RegistryView.Registry64, RegistryView.Registry32 })
            using (var registry = RegistryKey.OpenBaseKey(hive, view))
            using (var registration = registry.OpenSubKey(path + executable))
            {
                if (registration == null) continue;
                string value = registration.GetValue(null) as string;
                if (String.IsNullOrWhiteSpace(value)) continue;
                string file = value.Trim('"');
                if (Regex.IsMatch(file, @"^[A-Za-z]:\\") &&
                    String.Equals(Path.GetFileName(file), executable, StringComparison.OrdinalIgnoreCase) && File.Exists(file))
                    return file;
            }
            return null;
        }
    }
}
