using System;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace Batman
{
    public static class CalculatorWindow
    {
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string className, string title);
        [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr window);
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr window, out int processId);

        public static IntPtr Find(Process process)
        {
            try
            {
                var direct = process.MainWindowHandle;
                if (direct != IntPtr.Zero && IsWindowVisible(direct)) return direct;
                // Store apps can be children of a shared ApplicationFrameHost process.
                // Match the child PID so an unrelated app or a particular title cannot qualify.
                IntPtr frame = IntPtr.Zero;
                while ((frame = FindWindowEx(IntPtr.Zero, frame, "ApplicationFrameWindow", null)) != IntPtr.Zero)
                {
                    if (!IsWindowVisible(frame)) continue;
                    IntPtr child = FindWindowEx(frame, IntPtr.Zero, "Windows.UI.Core.CoreWindow", null);
                    int pid;
                    if (child != IntPtr.Zero && GetWindowThreadProcessId(child, out pid) != 0 && pid == process.Id)
                        return frame;
                }
            }
            catch (InvalidOperationException) { /* The launcher exited. */ }
            return IntPtr.Zero;
        }
    }
}
