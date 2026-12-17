using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Net.Http;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Forms;

namespace Batman
{
    internal sealed class LocalChat : IDisposable
    {
        readonly HttpClient http;
        public LocalChat() : this(new HttpClientHandler { AllowAutoRedirect = false, UseProxy = false, UseCookies = false }) { }
        internal LocalChat(HttpMessageHandler handler)
        {
            http = new HttpClient(handler) { BaseAddress = new Uri("http://127.0.0.1:11434/api/"), Timeout = TimeSpan.FromSeconds(60) };
            http.MaxResponseContentBufferSize = 2 * 1024 * 1024;
        }
        async Task<Dictionary<string, object>> Post(string route, object body, CancellationToken token)
        {
            var json = new JavaScriptSerializer { MaxJsonLength = 8 * 1024 * 1024 };
            using (var content = new StringContent(json.Serialize(body), Encoding.UTF8, "application/json"))
            using (var response = await http.PostAsync(route, content, token))
            {
                response.EnsureSuccessStatusCode();
                return json.Deserialize<Dictionary<string, object>>(await response.Content.ReadAsStringAsync());
            }
        }
        internal static Bitmap Capture()
        {
            var area = Screen.PrimaryScreen.Bounds;
            using (var full = new Bitmap(area.Width, area.Height))
            {
                using (var g = Graphics.FromImage(full))
                    g.CopyFromScreen(area.Location, Point.Empty, area.Size);
                int width = Math.Min(1280, area.Width);
                return new Bitmap(full, width, Math.Max(1, area.Height * width / area.Width));
            }
        }
        public async Task<Reply> Ask(string model, string question, Func<string> approvedImage, CancellationToken token)
        {
            if (String.IsNullOrWhiteSpace(model)) return new Reply("Choose an installed Ollama model in Settings.");
            if (!Regex.IsMatch(model, @"^[a-zA-Z0-9][a-zA-Z0-9._:/-]{0,199}$") ||
                Regex.IsMatch(model, @"(?:^|[-:/])cloud(?:$|[-:/])", RegexOptions.IgnoreCase))
                return new Reply("Choose a locally installed model.");
            var details = await Post("show", new { model = model }, token);
            if (details == null || details.ContainsKey("remote_model") || details.ContainsKey("remote_host") ||
                !details.ContainsKey("model_info") || !(details["model_info"] is Dictionary<string, object>) ||
                ((Dictionary<string, object>)details["model_info"]).Count == 0)
                return new Reply("Ollama could not verify a local model.");
            var message = new Dictionary<string, object> { { "role", "user" }, { "content", question } };
            if (approvedImage != null)
            {
                object capabilities;
                var list = details.TryGetValue("capabilities", out capabilities) ? capabilities as System.Collections.IList : null;
                if (list == null || !list.Contains("vision")) return new Reply("The selected model does not report vision support.");
                token.ThrowIfCancellationRequested();
                string image = approvedImage();
                if (image == null) return new Reply("Screen request cancelled.");
                message.Add("images", new[] { image });
            }
            token.ThrowIfCancellationRequested();
            var result = await Post("chat", new { model = model, messages = new[] { message }, stream = false }, token);
            object done, value, content;
            var answer = result != null && result.TryGetValue("message", out value) ? value as Dictionary<string, object> : null;
            if (answer == null || !result.TryGetValue("done", out done) || !Object.Equals(done, true) ||
                !answer.TryGetValue("content", out content) || String.IsNullOrWhiteSpace(content as string))
                throw new IOException("Ollama returned an incomplete answer.");
            return Reply.Completed((string)content);
        }
        public static string CaptureBase64()
        {
            using (var image = Capture())
            using (var stream = new MemoryStream())
            {
                image.Save(stream, ImageFormat.Jpeg);
                return Convert.ToBase64String(stream.ToArray());
            }
        }
        public void Dispose() { http.Dispose(); }
    }
}
