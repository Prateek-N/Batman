using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

namespace Batman
{
    internal static class Connections
    {
        public static readonly string[] Names = { "Local Ollama", "OpenRouter", "Vercel AI Gateway", "DeepSeek", "OpenAI-compatible" };
        public static void ClearEnvironmentKeys()
        {
            foreach (string variable in new[] { "OPENROUTER_API_KEY", "AI_GATEWAY_API_KEY", "DEEPSEEK_API_KEY",
                "BATMAN_CUSTOM_KEY", "OPENAI_API_KEY", "GEMINI_API_KEY", "TRUSTEDROUTER_API_KEY" })
                Environment.SetEnvironmentVariable(variable, null, EnvironmentVariableTarget.Process);
        }
        public static Uri Root(string provider, string custom)
        {
            string address;
            switch (provider)
            {
                case "OpenRouter": address = "https://openrouter.ai/api/v1/"; break;
                case "Vercel AI Gateway": address = "https://ai-gateway.vercel.sh/v1/"; break;
                case "DeepSeek": address = "https://api.deepseek.com/"; break;
                case "OpenAI-compatible": address = custom; break;
                default: throw new ArgumentException("Choose a supported API provider.");
            }
            Uri uri;
            if (String.IsNullOrWhiteSpace(address) || address.IndexOfAny(new[] { '?', '#', '\\', '@' }) >= 0 ||
                !Uri.TryCreate(address.TrimEnd('/') + "/", UriKind.Absolute, out uri) ||
                !(uri.Scheme == "https" || (uri.Scheme == "http" && (uri.Host == "127.0.0.1" || uri.Host == "[::1]"))))
                throw new ArgumentException("Use an HTTPS API root, or HTTP on a loopback IP address.");
            return uri;
        }
        public static string ReadKey(Uri root)
        {
            var vault = Storage.Load<Dictionary<string,string>>("credentials.json");
            string blob;
            if (!vault.TryGetValue(root.AbsoluteUri, out blob)) return "";
            return Encoding.UTF8.GetString(ProtectedData.Unprotect(Convert.FromBase64String(blob),
                Encoding.UTF8.GetBytes(root.AbsoluteUri), DataProtectionScope.CurrentUser));
        }
        public static void SaveKey(Uri root, string key)
        {
            var vault = Storage.Load<Dictionary<string,string>>("credentials.json");
            if (String.IsNullOrWhiteSpace(key)) vault.Remove(root.AbsoluteUri);
            else vault[root.AbsoluteUri] = Convert.ToBase64String(ProtectedData.Protect(Encoding.UTF8.GetBytes(key.Trim()),
                Encoding.UTF8.GetBytes(root.AbsoluteUri), DataProtectionScope.CurrentUser));
            Storage.Save("credentials.json", vault);
        }
    }
    internal sealed class Gateway : IDisposable
    {
        readonly HttpClient http;
        public Gateway() : this(new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false, UseProxy = false }) { }
        internal Gateway(HttpMessageHandler handler)
        {
            http = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(60), MaxResponseContentBufferSize = 2 * 1024 * 1024 };
        }
        public async Task<Reply> Ask(Uri root, string model, string key, string question, string image, CancellationToken token)
        {
            var json = new JavaScriptSerializer { MaxJsonLength = 8 * 1024 * 1024 };
            object payload = question;
            if (image != null) payload = new object[] {
                new { type = "text", text = question },
                new { type = "image_url", image_url = new { url = "data:image/jpeg;base64," + image } }
            };
            var body = new { model = model, stream = false, messages = new[] { new { role = "user", content = payload } } };
            using (var request = new HttpRequestMessage(HttpMethod.Post, new Uri(root, "chat/completions")))
            {
                if (!String.IsNullOrWhiteSpace(key)) request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", key);
                request.Content = new StringContent(json.Serialize(body), Encoding.UTF8, "application/json");
                using (var response = await http.SendAsync(request, token))
                {
                    if (!response.IsSuccessStatusCode)
                        return new Reply("Provider request failed with HTTP " + (int)response.StatusCode + ".");
                    var result = json.Deserialize<Dictionary<string,object>>(await response.Content.ReadAsStringAsync());
                    object raw;
                    IList choices = result != null && result.TryGetValue("choices", out raw) ? raw as IList : null;
                    var choice = choices != null && choices.Count > 0 ? choices[0] as Dictionary<string,object> : null;
                    var message = choice != null && choice.TryGetValue("message", out raw) ? raw as Dictionary<string,object> : null;
                    if (message == null || !choice.TryGetValue("finish_reason", out raw) || !Object.Equals(raw, "stop") ||
                        !message.TryGetValue("content", out raw) || String.IsNullOrWhiteSpace(raw as string))
                        throw new IOException("The provider returned an incomplete answer.");
                    return Reply.Completed((string)raw);
                }
            }
        }
        public void Dispose() { http.Dispose(); }
    }
}
