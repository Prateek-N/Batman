using System;
using System.Linq;
using System.Security.Principal;
using System.Threading;
using System.Windows.Forms;

namespace Batman
{
    internal static class Program
    {
        [STAThread]
        static int Main(string[] args)
        {
            Connections.ClearEnvironmentKeys();
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            string key = @"Local\BatmanAssistant." + WindowsIdentity.GetCurrent().User.Value;
            bool first;
            using (var gate = new Mutex(true, key, out first))
            using (var show = new EventWaitHandle(false, EventResetMode.AutoReset, key + ".show"))
            using (var stop = new EventWaitHandle(false, EventResetMode.AutoReset, key + ".stop"))
            {
                if (args.Contains("--stop")) { if (!first) stop.Set(); return 0; }
                if (!first) { show.Set(); return 0; }
                try
                {
                    using (var bar = new Bar(args.Contains("--login")))
                    {
                        IntPtr window = bar.Handle;
                        var showWait = ThreadPool.RegisterWaitForSingleObject(show, delegate { bar.Post(bar.Reveal); }, null, -1, false);
                        var stopWait = ThreadPool.RegisterWaitForSingleObject(stop, delegate { bar.Post(bar.FullStop); }, null, -1, false);
                        try { Application.Run(bar); }
                        finally { showWait.Unregister(null); stopWait.Unregister(null); }
                    }
                }
                catch (Exception ex) { MessageBox.Show(ex.Message, "Batman startup", MessageBoxButtons.OK, MessageBoxIcon.Error); return 1; }
                finally { gate.ReleaseMutex(); }
            }
            return 0;
        }
    }
}
