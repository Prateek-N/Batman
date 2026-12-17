using System;
using System.IO;
using System.Text;
using System.Web.Script.Serialization;

namespace Batman
{
    internal static class Storage
    {
        public static string Root = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "BatmanAssistant");
        public static T Load<T>(string name) where T : class, new()
        {
            string path = Path.Combine(Root, name);
            if (!File.Exists(path)) return new T();
            return new JavaScriptSerializer().Deserialize<T>(File.ReadAllText(path)) ?? new T();
        }
        public static void Save(string name, object data)
        {
            Directory.CreateDirectory(Root);
            string destination = Path.Combine(Root, name);
            string temp = destination + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                File.WriteAllText(temp, new JavaScriptSerializer().Serialize(data), new UTF8Encoding(false));
                if (File.Exists(destination)) File.Replace(temp, destination, null);
                else File.Move(temp, destination);
            }
            finally { if (File.Exists(temp)) File.Delete(temp); }
        }
    }

    internal sealed class Preferences
    {
        public string Voice { get; set; }
        public int Volume { get; set; }
        public int Rate { get; set; }
        public bool SpeakReplies { get; set; }
        public bool SaveDiagnostics { get; set; }
        public bool WakeAtLogin { get; set; }
        public bool SystemAccess { get; set; }
        public string Model { get; set; }
        public string Provider { get; set; }
        public string ApiRoot { get; set; }
        public Preferences() { Voice = Kokoro.BatmanVoice; Volume = 85; SpeakReplies = true; SaveDiagnostics = true; Model = ""; Provider = Connections.Names[0]; }
    }
}
