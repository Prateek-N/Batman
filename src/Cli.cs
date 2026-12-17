using System;
using System.Collections.Generic;
using System.Linq;
using System.Web.Script.Serialization;

namespace Batman
{
    internal static class Cli
    {
        [STAThread]
        public static int Main(string[] args)
        {
            bool json = args.Length > 0 && args[0] == "--json";
            if (json) args = args.Skip(1).ToArray();
            if (args.SequenceEqual(new[] { "--help" }))
            {
                Console.WriteLine("batman-cli [--json] [command]\nWith no command, read one line per request. Use help to list local commands.");
                return 0;
            }
            if (args.Any(a => a.StartsWith("--"))) { Console.Error.WriteLine("Unknown option. Use --help."); return 2; }
            if (args.Length > 0) return Run(String.Join(" ", args), json);
            string line;
            int status = 0;
            while ((line = Console.ReadLine()) != null)
                if (!String.IsNullOrWhiteSpace(line)) status = Math.Max(status, Run(line, json));
            return status;
        }
        static int Run(string command, bool json)
        {
            try
            {
                string reply = Desktop.Execute(command, Desktop.Launch);
                if (reply == null) throw new ArgumentException("Unknown local command. Use help.");
                Write("done", reply, json);
                return 0;
            }
            catch (Exception ex) { Write("error", ex.Message, json); return 1; }
        }
        static void Write(string type, string text, bool json)
        {
            if (json) Console.WriteLine(new JavaScriptSerializer().Serialize(new { type = type, text = text }));
            else if (type == "error") Console.Error.WriteLine(text); else Console.WriteLine(text);
        }
    }
}
