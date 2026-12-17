using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

namespace Batman
{
    internal static class Workflows
    {
        static readonly Regex syntax = new Regex(@"^(save|run|delete) workflow ([a-z0-9][a-z0-9 _-]{0,47}?)(?:\s+(\[.*\]))?$",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        public static bool Reserved(string command)
        {
            return Regex.IsMatch(command.Trim(), @"^(?:(save|run|delete)\s+workflow|list\s+workflows)\b", RegexOptions.IgnoreCase);
        }
        public static async Task<Reply> Run(string input, bool voice, Action<string> launch, CancellationToken token)
        {
            var items = Storage.Load<SortedDictionary<string, string[]>>("workflows.json");
            if (Desktop.Normalize(input) == "list workflows")
                return new Reply(items.Count == 0 ? "No saved workflows." : String.Join(Environment.NewLine, items.Keys));
            Match m = syntax.Match(input.Trim());
            if (!m.Success) return new Reply("Check the workflow syntax in Commands.");
            string name = m.Groups[2].Value.ToLowerInvariant().Trim(), verb = m.Groups[1].Value.ToLowerInvariant();
            string[] steps;
            if (verb == "save")
            {
                if (voice) return new Reply("Type the workflow definition to save it.");
                if (!m.Groups[3].Success) return new Reply("Supply a JSON array of steps.");
                steps = new JavaScriptSerializer().Deserialize<string[]>(m.Groups[3].Value);
                if (!Valid(steps)) return new Reply("Choose 1 to 8 built-in commands or wait.");
                if (items.ContainsKey(name)) return new Reply("That name is already in use.");
                items.Add(name, steps);
                Storage.Save("workflows.json", items);
                return new Reply("Saved workflow " + name + ".");
            }
            if (m.Groups[3].Success) return new Reply("This command takes only a workflow name.");
            if (!items.TryGetValue(name, out steps)) return new Reply("Unknown workflow.");
            if (verb == "delete")
            {
                if (voice) return new Reply("Type the delete command to remove a workflow.");
                items.Remove(name);
                Storage.Save("workflows.json", items);
                return new Reply("Deleted workflow " + name + ".");
            }
            if (!Valid(steps)) return new Reply("The saved workflow contains an unsupported step.");
            int finished = 0;
            try
            {
                foreach (string step in steps)
                {
                    token.ThrowIfCancellationRequested();
                    if (Desktop.Normalize(step) == "wait") await Task.Delay(400, token);
                    else Desktop.Execute(step, launch);
                    finished++;
                    await Task.Yield();
                }
            }
            catch (OperationCanceledException) { throw; }
            catch (Exception ex) { return new Reply("Completed " + finished + " of " + steps.Length + " steps. " + ex.Message); }
            return new Reply("Completed " + finished + " steps.");
        }
        static bool Valid(string[] steps)
        {
            return steps != null && steps.Length >= 1 && steps.Length <= 8 &&
                steps.All(s => Desktop.Normalize(s) == "wait" || Desktop.Commands.Contains(Desktop.Normalize(s)));
        }
    }
}
