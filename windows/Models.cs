using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace MedScribe {
    internal sealed class SpeechService : IDisposable {
        private sealed class SpeechModelException : InvalidOperationException {
            internal SpeechModelException(string message) : base(message) { }
        }
        private Process worker;
        private StreamWriter input;
        private readonly SemaphoreSlim gate = new SemaphoreSlim(1, 1);
        internal bool ThaiReady { get; private set; }
        internal bool EnglishReady { get; private set; }
        internal bool AnyReady { get { return ThaiReady || EnglishReady; } }
        internal bool ReadyFor(SpeechLanguage language) { return language == SpeechLanguage.English ? EnglishReady : ThaiReady; }
        internal static string ModelPath(Preferences settings, SpeechLanguage language) { return Path.Combine(settings.ModelDirectory, language == SpeechLanguage.English ? "whisper-base-en" : "typhoon-ctx"); }
        internal string Gpu { get; private set; }
        internal static string Base { get { return AppDomain.CurrentDomain.BaseDirectory; } }
        internal static string Quote(string text) {
            var result = new StringBuilder("\""); int slashes = 0;
            foreach (char c in text) {
                if (c == '\\') { slashes++; continue; }
                result.Append('\\', c == '"' ? slashes * 2 + 1 : slashes).Append(c); slashes = 0;
            }
            return result.Append('\\', slashes * 2).Append('"').ToString();
        }
        private async Task<Dictionary<string, object>> Read(Process process, int seconds, CancellationToken token) {
            Task<string> read = process.StandardOutput.ReadLineAsync();
            if (await Task.WhenAny(read, Task.Delay(TimeSpan.FromSeconds(seconds), token)).ConfigureAwait(false) != read) {
                Dispose(); token.ThrowIfCancellationRequested();
                throw new TimeoutException("The speech model did not respond. Reload it in Models & settings.");
            }
            string line = await read.ConfigureAwait(false);
            if (line == null) { Dispose(); throw new IOException("The speech worker stopped. Check the runtime and model files in Models & settings."); }
            var data = Store.Json().Deserialize<Dictionary<string, object>>(line);
            if (data.ContainsKey("error")) throw new SpeechModelException(Convert.ToString(data["error"]));
            return data;
        }
        internal async Task Load(Preferences settings, CancellationToken token, SpeechLanguage language = SpeechLanguage.Thai) {
            await gate.WaitAsync(token).ConfigureAwait(false);
            try {
                string code = SpeechLanguages.Code(language);
                if (ReadyFor(language)) return;
                string model = ModelPath(settings, language);
                if (!File.Exists(settings.PythonPath) || !File.Exists(Path.Combine(model, "config.json")))
                    throw new FileNotFoundException(SpeechLanguages.Name(language) + " model/runtime is missing. Open Models & settings and run Setup models.");
                if (worker == null) {
                    var start = new ProcessStartInfo(settings.PythonPath, "-B -u " + Quote(Path.Combine(Base, "python", "asr_worker.py")) + " " + Quote(ModelPath(settings, SpeechLanguage.Thai)) + " " + Quote(ModelPath(settings, SpeechLanguage.English)));
                    start.UseShellExecute = false; start.CreateNoWindow = true;
                    start.RedirectStandardInput = true; start.RedirectStandardOutput = true; start.RedirectStandardError = true;
                    start.StandardOutputEncoding = Encoding.UTF8; start.StandardErrorEncoding = Encoding.UTF8;
                    start.EnvironmentVariables["PYTHONIOENCODING"] = "utf-8";
                    start.EnvironmentVariables["HF_HUB_OFFLINE"] = "1";
                    start.EnvironmentVariables["HF_HUB_DISABLE_TELEMETRY"] = "1";
                    worker = new Process { StartInfo = start };
                    worker.ErrorDataReceived += delegate { /* Drain runtime diagnostics; never persist clinical data. */ };
                    worker.Start(); worker.BeginErrorReadLine();
                    input = new StreamWriter(worker.StandardInput.BaseStream, new UTF8Encoding(false)) { AutoFlush = true };
                    var process = worker;
                    var hello = await Read(process, 30, token).ConfigureAwait(false);
                    if (!hello.ContainsKey("protocol") || Convert.ToInt32(hello["protocol"]) != 1) throw new IOException("Unexpected speech worker protocol.");
                }
                await input.WriteLineAsync(Store.Json().Serialize(new { op = "load", mode = code })).ConfigureAwait(false);
                var loaded = await Read(worker, 240, token).ConfigureAwait(false);
                if (!loaded.ContainsKey("ready") || !Convert.ToBoolean(loaded["ready"]) || !loaded.ContainsKey("mode") || Convert.ToString(loaded["mode"]) != code)
                    throw new IOException("The requested speech model could not be loaded.");
                if (language == SpeechLanguage.English) EnglishReady = true; else ThaiReady = true;
                Gpu = Convert.ToString(loaded["gpu"]);
            } catch (FileNotFoundException) { throw; }
            catch (IOException) { Dispose(); throw; }
            catch (OperationCanceledException) { Dispose(); throw; }
            catch (SpeechModelException) { throw; }
            catch { Dispose(); throw; }
            finally { gate.Release(); }
        }
        internal async Task<string> Transcribe(byte[] pcm, string[] terms, CancellationToken token, SpeechLanguage language = SpeechLanguage.Thai) {
            await gate.WaitAsync(token).ConfigureAwait(false);
            try {
                string code = SpeechLanguages.Code(language);
                if (!ReadyFor(language) || worker == null) throw new InvalidOperationException("Load the " + SpeechLanguages.Name(language) + " speech model in Models & settings first.");
                var process = worker;
                string request = Store.Json().Serialize(new { op = "transcribe", mode = code, pcm = Convert.ToBase64String(pcm), terms = terms });
                await input.WriteLineAsync(request).ConfigureAwait(false);
                await input.FlushAsync().ConfigureAwait(false);
                var response = await Read(process, 150, token).ConfigureAwait(false);
                if (!response.ContainsKey("mode") || Convert.ToString(response["mode"]) != code) throw new IOException("Unexpected transcription language from the speech worker.");
                return Convert.ToString(response["text"]);
            } catch (IOException) { Dispose(); throw; }
            finally { gate.Release(); }
        }
        public void Dispose() {
            ThaiReady = false; EnglishReady = false;
            var process = worker; worker = null;
            if (process == null) return;
            try { if (!process.HasExited) process.Kill(); } catch (InvalidOperationException) { }
            if (input != null) { try { input.Dispose(); } catch (IOException) { } input = null; }
            process.Dispose();
        }
    }
    internal sealed class NoteService : IDisposable {
        internal const string Model = "medgemma2:e4b";
        internal const string Endpoint = "http://127.0.0.1:18465";
        private Process server;
        private readonly HttpClient http;
        internal NoteService() {
            http = new HttpClient(new HttpClientHandler { UseProxy = false, AllowAutoRedirect = false });
            http.Timeout = TimeSpan.FromMinutes(8);
        }
        internal async Task EnsureServer(Preferences settings, CancellationToken token) {
            if (await Reachable(token).ConfigureAwait(false)) return;
            string executable = settings.OllamaPath;
            if (!File.Exists(executable)) throw new FileNotFoundException("Ollama is not installed. Install it from ollama.com, then select ollama.exe in Models & settings.");
            if (server == null || server.HasExited) {
                var start = new ProcessStartInfo(executable, "serve") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardError = true, RedirectStandardOutput = true };
                start.EnvironmentVariables["OLLAMA_HOST"] = "127.0.0.1:18465";
                start.EnvironmentVariables["OLLAMA_MODELS"] = Path.Combine(settings.ModelDirectory, "ollama");
                start.EnvironmentVariables["OLLAMA_NO_CLOUD"] = "1";
                start.EnvironmentVariables["OLLAMA_KEEP_ALIVE"] = "0";
                server = new Process { StartInfo = start };
                server.ErrorDataReceived += delegate { }; server.OutputDataReceived += delegate { };
                server.Start(); server.BeginErrorReadLine(); server.BeginOutputReadLine();
            }
            for (int i = 0; i < 40; i++) {
                token.ThrowIfCancellationRequested();
                if (await Reachable(token).ConfigureAwait(false)) return;
                await Task.Delay(250, token).ConfigureAwait(false);
            }
            throw new IOException("The private MedGemma service did not start on port 18465. Check Models & settings.");
        }
        private async Task<bool> Reachable(CancellationToken token) {
            using (var timeout = CancellationTokenSource.CreateLinkedTokenSource(token)) {
                timeout.CancelAfter(700);
                try { using (var response = await http.GetAsync(Endpoint + "/api/version", timeout.Token).ConfigureAwait(false)) return response.IsSuccessStatusCode; }
                catch (HttpRequestException) { return false; }
                catch (OperationCanceledException) { token.ThrowIfCancellationRequested(); return false; }
            }
        }
        internal async Task<bool> Installed(CancellationToken token) {
            using (var response = await http.GetAsync(Endpoint + "/api/tags", token).ConfigureAwait(false)) {
                response.EnsureSuccessStatusCode();
                var root = Store.Json().Deserialize<Dictionary<string, object>>(await response.Content.ReadAsStringAsync().ConfigureAwait(false));
                if (!root.ContainsKey("models")) return false;
                foreach (var item in (System.Collections.IEnumerable)root["models"]) {
                    var entry = item as Dictionary<string, object>;
                    if (entry != null && entry.ContainsKey("name") && Convert.ToString(entry["name"]) == Model) return true;
                }
                return false;
            }
        }
        internal async Task Generate(string transcript, string format, string language, string mode, Action<string> partial, CancellationToken token) {
            var prompt = Notes.UserPrompt(transcript, format, language, mode);
            var payload = new {
                model = Model,
                messages = new[] { new { role = "system", content = Notes.SystemPrompt }, new { role = "user", content = prompt } },
                stream = true, think = false, keep_alive = 0,
                options = new { temperature = 0.1, num_ctx = 32768, num_predict = 3200, num_gpu = 999 }
            };
            using (var request = new HttpRequestMessage(HttpMethod.Post, Endpoint + "/api/chat")) {
                request.Content = new StringContent(Store.Json().Serialize(payload), Encoding.UTF8, "application/json");
                using (var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, token).ConfigureAwait(false)) {
                    if (response.StatusCode == HttpStatusCode.NotFound) throw new IOException("MedGemma 2 E4B is missing. Run Setup models in Models & settings.");
                    response.EnsureSuccessStatusCode();
                    using (var stream = await response.Content.ReadAsStreamAsync().ConfigureAwait(false))
                    using (token.Register(delegate { stream.Dispose(); }))
                    using (var reader = new StreamReader(stream, Encoding.UTF8)) {
                        bool done = false;
                        while (true) {
                            token.ThrowIfCancellationRequested();
                            string line = await reader.ReadLineAsync().ConfigureAwait(false);
                            if (line == null) break;
                            var data = Store.Json().Deserialize<Dictionary<string, object>>(line);
                            if (data.ContainsKey("error")) throw new IOException(Convert.ToString(data["error"]));
                            if (data.ContainsKey("message")) {
                                var message = data["message"] as Dictionary<string, object>;
                                if (message != null && message.ContainsKey("content")) partial(Convert.ToString(message["content"]));
                            }
                            if (data.ContainsKey("done") && Convert.ToBoolean(data["done"])) {
                                if (data.ContainsKey("done_reason") && Convert.ToString(data["done_reason"]) == "length")
                                    throw new IOException("The note reached its output limit and is incomplete. Shorten the source and generate again.");
                                done = true; break;
                            }
                        }
                        if (!done) throw new IOException("The note stream ended early. The partial draft is incomplete.");
                    }
                }
            }
        }
        public void Dispose() {
            http.Dispose();
            StopServer();
        }
        internal void StopServer() {
            var process = server; server = null;
            if (process != null) {
                // Terminate only the private service started by this app.
                try { if (!process.HasExited) process.Kill(); } catch (InvalidOperationException) { }
                process.Dispose();
            }
        }
    }
}
