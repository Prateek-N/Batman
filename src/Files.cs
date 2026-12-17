using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Win32.SafeHandles;

namespace Batman
{
    // Keep NTFS directories open across preview and commit. An ancestor cannot be
    // renamed while pinned, and reparse points are rejected at each component.
    internal sealed class LocalPath : IDisposable
    {
        readonly List<SafeFileHandle> directories = new List<SafeFileHandle>();
        public readonly string FullName;
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        internal static extern SafeFileHandle CreateFile(string path, uint access, uint sharing,
            IntPtr security, uint disposition, uint flags, IntPtr template);
        [StructLayout(LayoutKind.Sequential)]
        internal struct HandleInfo
        {
            public uint Attributes;
            public System.Runtime.InteropServices.ComTypes.FILETIME Creation, Access, Write;
            public uint Volume, SizeHigh, SizeLow, Links, IndexHigh, IndexLow;
        }
        [DllImport("kernel32.dll", SetLastError = true)]
        internal static extern bool GetFileInformationByHandle(SafeFileHandle handle, out HandleInfo info);

        static void ValidateComponent(string name)
        {
            if (name == "." || name == ".." || name.Length == 0 || name.EndsWith(".") || name.EndsWith(" ") ||
                name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 ||
                Regex.IsMatch(name, @"^(con(in\$|out\$)?|prn|aux|nul|com[1-9¹²³]|lpt[1-9¹²³])(\.|$)", RegexOptions.IgnoreCase))
                throw new IOException("Use a regular file or folder name.");
        }
        public LocalPath(string input)
        {
            if (!Regex.IsMatch(input, @"^[a-zA-Z]:\\")) throw new IOException("Enter an absolute local drive path.");
            string[] parts = input.Substring(3).Split('\\');
            foreach (var part in parts) ValidateComponent(part);
            FullName = Path.GetFullPath(input);
            string dir = Path.GetPathRoot(FullName);
            if (new DriveInfo(dir).DriveType != DriveType.Fixed)
                throw new IOException("This operation supports fixed local drives.");
            try
            {
                for (int i = 0; i < parts.Length; ++i)
                {
                    var handle = CreateFile(dir, 0x80, 3, IntPtr.Zero, 3, 0x02200000, IntPtr.Zero);
                    directories.Add(handle);
                    CheckHandle(handle, true);
                    dir = Path.Combine(dir, parts[i]);
                }
            }
            catch { Dispose(); throw; }
        }
        internal static void CheckHandle(SafeFileHandle handle, bool directory)
        {
            if (handle.IsInvalid) throw new Win32Exception(Marshal.GetLastWin32Error());
            HandleInfo info;
            if (!GetFileInformationByHandle(handle, out info)) throw new Win32Exception(Marshal.GetLastWin32Error());
            if ((info.Attributes & 0x400) != 0 || ((info.Attributes & 0x10) != 0) != directory)
                throw new IOException("Choose a regular " + (directory ? "directory" : "file") + " outside symbolic links or junctions.");
        }
        public FileStream ReadStream(bool movable = false, bool editable = false)
        {
            uint access = 0x80000000u;
            if (movable) access |= 0x10000u;
            if (editable) access |= 0x40000000u;
            var handle = CreateFile(FullName, access, 1, IntPtr.Zero, 3, 0x00200000, IntPtr.Zero);
            try { CheckHandle(handle, false); return new FileStream(handle, editable ? FileAccess.ReadWrite : FileAccess.Read); }
            catch { handle.Dispose(); throw; }
        }
        public void Dispose() { foreach (var handle in directories) handle.Dispose(); directories.Clear(); }
    }

    internal static class Files
    {
        const string Verbs = "create folder|read file|copy file|move file|rename file|find in downloads|recycle file|restore file|edit file";
        const string RecycleSuffix = ".batman-recycled";
        static readonly Regex Syntax = new Regex(
            "^(" + Verbs + ")\\s+\"([^\"]+)\"(?:\\s+to\\s+\"([^\"]+)\")?$",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        public static bool Reserved(string input)
        {
            return Regex.IsMatch(input.Trim(), "^(" + Verbs + @")\b", RegexOptions.IgnoreCase);
        }
        public static string ActionName(string input)
        {
            Match match = Syntax.Match(input.Trim());
            return match.Success ? match.Groups[1].Value.ToLowerInvariant() : "File command";
        }
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern bool CreateDirectory(string path, IntPtr security);
        public static async Task<Reply> Run(string input, bool enabled, Func<string, bool> approve, CancellationToken token,
            Func<string,string,string> edit = null)
        {
            if (!enabled) return new Reply("Enable file access in Settings to use file commands.");
            Match m = Syntax.Match(input.Trim());
            if (!m.Success) return new Reply("Use the quoted path syntax in Commands.");
            string verb = m.Groups[1].Value.ToLowerInvariant(), arg = m.Groups[2].Value;
            bool moving = verb == "move file" || verb == "rename file";
            if (m.Groups[3].Success != (verb == "copy file" || moving)) return new Reply("Copy, move and rename take two quoted paths. Other file commands take one.");
            token.ThrowIfCancellationRequested();
            if (verb == "find in downloads")
            {
                var found = await Task.Run(delegate
                {
                    var result = new List<string>();
                    foreach (var path in Directory.EnumerateFileSystemEntries(Desktop.Downloads()))
                    {
                        token.ThrowIfCancellationRequested();
                        if (Path.GetFileName(path).IndexOf(arg, StringComparison.OrdinalIgnoreCase) >= 0) result.Add(path);
                        if (result.Count == 50) break;
                    }
                    return result;
                }, token);
                return Reply.Completed(found.Count == 0 ? "No matching items in Downloads." : String.Join(Environment.NewLine, found), true);
            }
            bool recycle = verb == "recycle file";
            bool restore = verb == "restore file";
            using (var path = new LocalPath(restore ? arg + RecycleSuffix : arg))
            {
                if (verb == "create folder")
                {
                    if (!approve("Create folder\r\n" + path.FullName)) return Reply.Cancelled();
                    token.ThrowIfCancellationRequested();
                    if (!CreateDirectory(path.FullName, IntPtr.Zero)) throw new Win32Exception(Marshal.GetLastWin32Error());
                    return Reply.Completed("Created folder " + path.FullName, true);
                }
                if (verb == "edit file") return EditText(path, edit, approve, token);
                using (var source = path.ReadStream(moving || recycle || restore))
                {
                    if (verb == "read file")
                    {
                        if (source.Length > 65536) return new Reply("Choose a UTF-8 text file of 64 KB or less.");
                        if (!approve("Display file locally\r\n" + path.FullName)) return Reply.Cancelled();
                        token.ThrowIfCancellationRequested();
                        using (var reader = new StreamReader(source, new UTF8Encoding(false, true)))
                        {
                            string content = await reader.ReadToEndAsync();
                            return Reply.Completed(content.Length == 0 ? "(Empty file)" : content, true);
                        }
                    }
                    string destination = m.Groups[3].Value;
                    if (recycle) destination = arg + RecycleSuffix;
                    if (restore) destination = arg;
                    using (var dest = new LocalPath(destination))
                    {
                        if (File.Exists(dest.FullName) || Directory.Exists(dest.FullName)) return new Reply("Destination already exists.");
                        if (!approve(verb + " (" + source.Length + " bytes)\r\nFrom " + path.FullName + "\r\nTo " + dest.FullName))
                            return Reply.Cancelled();
                        token.ThrowIfCancellationRequested();
                        if (recycle || restore)
                        {
                            RenameHandle(source.SafeFileHandle, dest.FullName);
                            return Reply.Completed(restore ? "Restored " + dest.FullName :
                                "Kept a recoverable copy at " + dest.FullName + "\r\nUndo with restore file \"" + arg + "\"", true);
                        }
                        if (moving && String.Equals(Path.GetPathRoot(dest.FullName), Path.GetPathRoot(path.FullName), StringComparison.OrdinalIgnoreCase))
                        {
                            RenameHandle(source.SafeFileHandle, dest.FullName);
                            return Reply.Completed("Moved one file to " + dest.FullName, true);
                        }
                        if (HasExtraStreams(source.SafeFileHandle))
                            return new Reply("This file has additional data streams. Use Windows Explorer to preserve them.");
                        return await CopyVerified(source, dest.FullName, moving, token);
                    }
                }
            }
        }

        [DllImport("kernel32.dll", SetLastError = true)]
        static extern bool GetFileInformationByHandleEx(SafeFileHandle file, int kind, byte[] buffer, int size);
        static bool HasExtraStreams(SafeFileHandle file)
        {
            // FileStreamInfo links stream records via NextEntryOffset. A zero offset means a single stream.
            var info = new byte[65536];
            if (!GetFileInformationByHandleEx(file, 7, info, info.Length))
                throw new IOException("Windows could not verify all file streams. Use Windows Explorer for this transfer.");
            return BitConverter.ToUInt32(info, 0) != 0;
        }
        static Reply EditText(LocalPath path, Func<string,string,string> edit, Func<string,bool> approve, CancellationToken token)
        {
            if (edit == null || !String.Equals(Path.GetExtension(path.FullName), ".txt", StringComparison.OrdinalIgnoreCase))
                return new Reply("Choose a .txt file to edit in the desktop bar.");
            using (var source = path.ReadStream(false, true))
            {
                if (source.Length > 65536) return new Reply("Choose a UTF-8 text file of 64 KB or less.");
                if (!approve("Open this file in Batman's local editor?\r\n" + path.FullName)) return Reply.Cancelled();
                token.ThrowIfCancellationRequested();
                byte[] original = new BinaryReader(source).ReadBytes((int)source.Length);
                var encoding = new UTF8Encoding(false, true);
                bool bom = original.Take(3).SequenceEqual(Encoding.UTF8.GetPreamble());
                string before = encoding.GetString(original, bom ? 3 : 0, original.Length - (bom ? 3 : 0));
                if (before.Contains('\0')) return new Reply("Choose a plain text file.");
                string after = edit(path.FullName, before);
                if (after == null) return Reply.Cancelled();
                if (after == before) return new Reply("No changes.");
                byte[] replacement = encoding.GetBytes(bom ? "\uFEFF" + after : after);
                if (replacement.Length > 65536) return new Reply("Edited text must fit within 64 KB.");
                string backup = path.FullName + ".batman-backup";
                if (File.Exists(backup)) return new Reply("Move the existing backup before saving another edit.\r\n" + backup, true);
                if (!approve("Overwrite one file\r\n" + path.FullName + "\r\nKeep the original at " + backup +
                    "\r\n\r\nNew contents\r\n" + after)) return Reply.Cancelled();
                token.ThrowIfCancellationRequested();
                using (var copy = new FileStream(backup, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    copy.Write(original, 0, original.Length);
                    copy.Flush(true);
                }
                try
                {
                    WriteContents(source, replacement);
                    source.Position = 0;
                    if (!new BinaryReader(source).ReadBytes(replacement.Length).SequenceEqual(replacement))
                        throw new IOException("Verification failed.");
                }
                catch (IOException)
                {
                    try { WriteContents(source, original); }
                    catch (IOException) { return new Reply("Save failed. Recover the original from " + backup, true); }
                    return new Reply("Save failed. Restored the original contents.");
                }
                return Reply.Completed("Saved " + path.FullName + "\r\nOriginal at " + backup, true);
            }
        }
        static void WriteContents(FileStream file, byte[] data)
        {
            file.Position = 0;
            file.Write(data, 0, data.Length);
            file.SetLength(data.Length);
            file.Flush(true);
        }

        [DllImport("kernel32.dll", SetLastError = true)]
        static extern bool SetFileInformationByHandle(SafeFileHandle file, int kind, IntPtr data, uint size);
        static void RenameHandle(SafeFileHandle file, string destination)
        {
            byte[] name = Encoding.Unicode.GetBytes(destination);
            int lengthOffset = IntPtr.Size * 2;
            int nameOffset = lengthOffset + sizeof(int);
            int size = nameOffset + name.Length + 2;
            IntPtr data = Marshal.AllocHGlobal(size);
            try
            {
                Marshal.Copy(new byte[size], 0, data, size);
                Marshal.WriteInt32(data, lengthOffset, name.Length);
                Marshal.Copy(name, 0, IntPtr.Add(data, nameOffset), name.Length);
                if (!SetFileInformationByHandle(file, 3, data, (uint)size)) throw new Win32Exception(Marshal.GetLastWin32Error());
            }
            finally { Marshal.FreeHGlobal(data); }
        }
        static void DeleteOnClose(SafeFileHandle file)
        {
            IntPtr data = Marshal.AllocHGlobal(1);
            try
            {
                Marshal.WriteByte(data, 1);
                if (!SetFileInformationByHandle(file, 4, data, 1)) throw new Win32Exception(Marshal.GetLastWin32Error());
            }
            finally { Marshal.FreeHGlobal(data); }
        }
        static async Task<byte[]> Digest(Stream stream, CancellationToken token)
        {
            stream.Position = 0;
            using (var hash = SHA256.Create())
            {
                var block = new byte[81920];
                int count;
                while ((count = await stream.ReadAsync(block, 0, block.Length, token).ConfigureAwait(false)) > 0)
                    hash.TransformBlock(block, 0, count, block, 0);
                hash.TransformFinalBlock(block, 0, 0);
                return hash.Hash;
            }
        }
        static async Task<Reply> CopyVerified(FileStream source, string destination, bool moving, CancellationToken token)
        {
            string temp = Path.Combine(Path.GetDirectoryName(destination), ".batman-" + Guid.NewGuid().ToString("N") + ".tmp");
            using (var handle = LocalPath.CreateFile(temp, 0xc0010000u, 0, IntPtr.Zero, 1, 0x80, IntPtr.Zero))
            {
                LocalPath.CheckHandle(handle, false);
                using (var output = new FileStream(handle, FileAccess.ReadWrite))
                {
                    try
                    {
                        await source.CopyToAsync(output, 81920, token);
                        output.Flush(true);
                        byte[] original = await Digest(source, token);
                        byte[] copied = await Digest(output, token);
                        if (!original.SequenceEqual(copied)) throw new IOException("The copied file failed verification.");
                        token.ThrowIfCancellationRequested();
                        RenameHandle(handle, destination);
                    }
                    catch { DeleteOnClose(handle); throw; }
                    if (!moving) return Reply.Completed("Copied one file to " + destination, true);
                    // Keep the verified destination locked until the source disposition commits.
                    if (token.IsCancellationRequested) return new Reply("Copied the file. The source remains in place.", false, "Copied only");
                    try { DeleteOnClose(source.SafeFileHandle); }
                    catch (Win32Exception ex) { return new Reply("Copied the file. The source remains in place. " + ex.Message, false, "Copied only"); }
                    return Reply.Completed("Moved one file to " + destination, true);
                }
            }
        }
    }
}
