using System;
using System.Linq;
using System.Threading;
using System.Web.Script.Serialization;

namespace Batman
{
    internal sealed class Cli
    {
        string provider, model, key;
        Uri root;
        bool json;

        [STAThread]
        public static int Main(string[] args) { return new Cli().Execute(args); }

        int Execute(string[] args)
        {
            int index = 0;
            while (index < args.Length && args[index].StartsWith("--"))
            {
                string flag = args[index++];
                if (flag == "--help")
                {
                    Console.WriteLine("batman-cli [--json] [--provider ollama|openrouter|vercel|deepseek|custom --model ID] [command]\n" +
                        "Read one command per line when no command is given. Use help for built-ins, or ask followed by a question.");
                    return 0;
                }
                if (flag == "--json") { json = true; continue; }
                if (index == args.Length || args[index].StartsWith("--")) return Usage("Expected a value for " + flag);
                if (flag == "--provider") provider = args[index++].ToLowerInvariant();
                else if (flag == "--model") model = args[index++];
                else return Usage("Unknown option. Use --help.");
            }
            try { Configure(); }
            catch (ArgumentException ex) { return Usage(ex.Message); }
            Connections.ClearEnvironmentKeys();
            using (var stop = new CancellationTokenSource())
            {
                ConsoleCancelEventHandler cancel = delegate(object sender, ConsoleCancelEventArgs e)
                {
                    e.Cancel = !stop.IsCancellationRequested;
                    stop.Cancel();
                };
                Console.CancelKeyPress += cancel;
                try
                {
                    if (index < args.Length) return Run(String.Join(" ", args.Skip(index)), stop.Token);
                    string line;
                    int status = 0;
                    while (!stop.IsCancellationRequested && (line = Console.ReadLine()) != null)
                        if (!String.IsNullOrWhiteSpace(line)) status = Math.Max(status, Run(line, stop.Token));
                    return stop.IsCancellationRequested ? 130 : status;
                }
                finally { Console.CancelKeyPress -= cancel; }
            }
        }
        int Usage(string error) { Write("error", error, json); return 2; }
        void Configure()
        {
            if (provider == null && model == null) return;
            if (provider == null || String.IsNullOrWhiteSpace(model)) throw new ArgumentException("Specify --provider and --model together.");
            string name, variable;
            switch (provider)
            {
                case "ollama": return;
                case "openrouter": name = "OpenRouter"; variable = "OPENROUTER_API_KEY"; break;
                case "vercel": name = "Vercel AI Gateway"; variable = "AI_GATEWAY_API_KEY"; break;
                case "deepseek": name = "DeepSeek"; variable = "DEEPSEEK_API_KEY"; break;
                case "custom": name = "OpenAI-compatible"; variable = "BATMAN_CUSTOM_KEY"; break;
                default: throw new ArgumentException("Unsupported provider. Use --help.");
            }
            root = Connections.Root(name, Environment.GetEnvironmentVariable("BATMAN_CUSTOM_ROOT"));
            key = Environment.GetEnvironmentVariable(variable);
            if (provider == "custom" && !String.IsNullOrWhiteSpace(key) &&
                root.AbsoluteUri != Environment.GetEnvironmentVariable("BATMAN_CUSTOM_KEY_ROOT"))
                throw new ArgumentException("Bind BATMAN_CUSTOM_KEY_ROOT to the exact API root including its trailing slash.");
        }
        int Run(string command, CancellationToken token)
        {
            try
            {
                token.ThrowIfCancellationRequested();
                string reply = Desktop.Execute(command, Desktop.Launch);
                if (reply == null && command.StartsWith("ask ", StringComparison.OrdinalIgnoreCase))
                {
                    if (provider == null) return Usage("Choose a provider and model for ask.");
                    if (provider != "ollama" && provider != "custom" && String.IsNullOrWhiteSpace(key))
                        return Usage("Missing API key for " + provider + ".");
                    string question = command.Substring(4).Trim();
                    if (question.Length == 0) return Usage("Enter a question.");
                    Reply result;
                    if (provider == "ollama")
                    {
                        using (var chat = new LocalChat())
                            result = chat.Ask(model, question, null, token).GetAwaiter().GetResult();
                    }
                    else
                    {
                        using (var gateway = new Gateway())
                            result = gateway.Ask(root, model, key, question, null, token).GetAwaiter().GetResult();
                    }
                    if (result.Outcome != "Completed") { Write("error", result.Text, json); return 1; }
                    reply = result.Text;
                }
                if (reply == null) throw new ArgumentException("Unknown local command. Use help.");
                Write("done", reply, json);
                return 0;
            }
            catch (OperationCanceledException)
            {
                Write("error", token.IsCancellationRequested ? "Interrupted." : "Provider timed out.", json);
                return token.IsCancellationRequested ? 130 : 1;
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
