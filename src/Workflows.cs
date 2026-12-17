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
        static readonly Regex syntax = new Regex(@"^(save|run|delete) workflow ([a-z0-9][a-z0-9 _-]{0,47}?)(?:\s+(\[.*\])| with (.+))?$",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        static readonly Regex placeholder = new Regex(@"\{\{([a-zA-Z][a-zA-Z0-9_]{0,47})\}\}");
        public static bool Reserved(string command)
        {
            return Regex.IsMatch(command.Trim(), @"^(?:(save|run|delete)\s+workflow|list\s+workflows)\b", RegexOptions.IgnoreCase);
        }
        public static async Task<Reply> Run(string input, bool voice, Action<string> launch, CancellationToken token,
            Func<string,bool,string> send = null)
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
                if (!Valid(steps)) return new Reply("Choose 1 to 8 supported commands. Use {{name}} only inside a type step.");
                if (items.ContainsKey(name)) return new Reply("That name is already in use.");
                items.Add(name, steps);
                Storage.Save("workflows.json", items);
                return new Reply("Saved workflow " + name + ".");
            }
            if (m.Groups[3].Success) return new Reply("This command takes only a workflow name.");
            if (!items.TryGetValue(name, out steps)) return new Reply("Unknown workflow.");
            if (verb == "delete")
            {
                if (m.Groups[4].Success) return new Reply("Delete takes only the workflow name.");
                if (voice) return new Reply("Type the delete command to remove a workflow.");
                items.Remove(name);
                Storage.Save("workflows.json", items);
                return new Reply("Deleted workflow " + name + ".");
            }
            if (!Valid(steps)) return new Reply("The saved workflow contains an unsupported step.");
            string[] bound;
            try { bound = Bind(steps, m.Groups[4].Value); }
            catch (ArgumentException ex) { return new Reply(ex.Message); }
            if (bound.Any(Input.Reserved) && send == null) return new Reply("Open the desktop bar to review input.");
            int finished = 0;
            bool finding = false;
            try
            {
                foreach (string step in bound)
                {
                    token.ThrowIfCancellationRequested();
                    string command = Desktop.Normalize(step);
                    if (command == "wait") await Task.Delay(400, token);
                    else if (Input.Reserved(step))
                    {
                        string error = send(step, finding);
                        if (error != null) return new Reply("Completed " + finished + " of " + steps.Length + " steps. " + error);
                        finding = command == "find on page";
                        if (finding) await Task.Delay(400, token);
                    }
                    else
                    {
                        finding = false;
                        Desktop.Execute(step, launch);
                    }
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
            if (steps == null || steps.Length < 1 || steps.Length > 8) return false;
            foreach (var step in steps)
            {
                if (String.IsNullOrEmpty(step)) return false;
                string cmd = Desktop.Normalize(step);
                if (cmd == "wait" || Desktop.Commands.Contains(cmd) || Input.Phrases.Contains(cmd)) continue;
                if (!step.StartsWith("type ", StringComparison.OrdinalIgnoreCase)) return false;
                string literal = placeholder.Replace(step, "");
                if (literal.Contains("{{") || literal.Contains("}}")) return false;
            }
            return true;
        }
        static string[] Bind(string[] steps, string argument)
        {
            var names = steps.SelectMany(step => placeholder.Matches(step).Cast<Match>())
                .Select(match => match.Groups[1].Value).Distinct().ToArray();
            var values = new Dictionary<string, string>();
            if (argument.StartsWith("{"))
            {
                values = new JavaScriptSerializer().Deserialize<Dictionary<string,string>>(argument);
            }
            else if (argument.Length > 0)
            {
                if (names.Length != 1) throw new ArgumentException("Use a JSON object with the exact input names.");
                values.Add(names[0], argument);
            }
            if (values == null || values.Count != names.Length || names.Any(n => !values.ContainsKey(n) || values[n] == null))
                throw new ArgumentException("Expected workflow inputs: " + String.Join(", ", names));
            var result = steps.Select(s => placeholder.Replace(s, match => values[match.Groups[1].Value])).ToArray();
            foreach (var step in result)
                if (step.StartsWith("type ", StringComparison.OrdinalIgnoreCase) && !Input.ValidText(step.Substring(5)))
                    throw new ArgumentException("Type steps require 1 to 5000 printable characters on one line.");
            return result;
        }
    }
}
