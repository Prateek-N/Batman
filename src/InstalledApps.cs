using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using Microsoft.Win32;

namespace Batman
{
    internal static class InstalledApps
    {
        const string AppPaths = @"SOFTWARE\Microsoft\Windows\CurrentVersion\App Paths";
        public static Reply Open(string name, bool enabled, Func<string, bool> approve)
        {
            if (!enabled) return new Reply("Enable local system access in Settings.");
            if (String.IsNullOrWhiteSpace(name) || name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
                return new Reply("Enter a registered app name.");
            var matches = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (RegistryHive hive in new[] { RegistryHive.LocalMachine, RegistryHive.CurrentUser })
            foreach (RegistryView view in new[] { RegistryView.Registry64, RegistryView.Registry32 })
            using (var registry = RegistryKey.OpenBaseKey(hive, view))
            using (var entries = registry.OpenSubKey(AppPaths))
            {
                if (entries == null) continue;
                foreach (string entry in entries.GetSubKeyNames())
                {
                    if (!entry.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) continue;
                    using (var key = entries.OpenSubKey(entry))
                    {
                        string file = key == null ? null : key.GetValue(null) as string;
                        if (file == null) continue;
                        file = file.Trim('"');
                        if (!System.Text.RegularExpressions.Regex.IsMatch(file, @"^[a-zA-Z]:\\") ||
                            !String.Equals(Path.GetExtension(file), ".exe", StringComparison.OrdinalIgnoreCase) || !File.Exists(file)) continue;
                        bool exact = String.Equals(entry, name, StringComparison.OrdinalIgnoreCase) ||
                            String.Equals(Path.GetFileNameWithoutExtension(entry), name, StringComparison.OrdinalIgnoreCase);
                        if (!exact)
                        {
                            try { exact = String.Equals(FileVersionInfo.GetVersionInfo(file).ProductName, name, StringComparison.OrdinalIgnoreCase); }
                            catch (IOException) { continue; }
                        }
                        if (exact) matches.Add(Path.GetFullPath(file));
                    }
                }
            }
            if (matches.Count == 0) return new Reply("No registered desktop app matches " + name + ".");
            if (matches.Count > 1) return new Reply("Multiple registered executables match. Use Windows Start to select one.\r\n" + String.Join("\r\n", matches), true);
            using (var target = new LocalPath(matches.First()))
            using (var image = target.ReadStream())
            {
                if (!approve("Launch installed application\r\n" + target.FullName)) return Reply.Cancelled();
                using (Process child = Process.Start(new ProcessStartInfo(target.FullName) {
                    UseShellExecute = false, WorkingDirectory = Path.GetDirectoryName(target.FullName)
                })) { }
                return Reply.Completed("Started " + name + ".");
            }
        }
    }
}
