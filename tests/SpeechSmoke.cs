using System;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace MedScribe {
    // Synthetic WAVs only. Exercises the same service and PCM reader as the app.
    internal static class SpeechSmoke {
        private static void Main(string[] args) { Run(args).GetAwaiter().GetResult(); }
        private static void Check(bool condition, string message) { if (!condition) throw new Exception(message); }
        private static async Task Run(string[] args) {
            var preferences = new Preferences { PythonPath = args[0], ModelDirectory = args[1] };
            using (var service = new SpeechService())
            using (var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(5))) {
                await service.Load(preferences, timeout.Token, SpeechLanguage.Thai);
                Check(service.ThaiReady && !service.EnglishReady, "Only the requested engine should be ready");
                try {
                    await service.Transcribe(new byte[32000], new string[0], timeout.Token, SpeechLanguage.English);
                    throw new Exception("Unloaded English silently fell back to Thai");
                } catch (InvalidOperationException) { }
                string modelDirectory = preferences.ModelDirectory;
                preferences.ModelDirectory = Path.Combine(modelDirectory, "missing-test-model");
                try {
                    await service.Load(preferences, timeout.Token, SpeechLanguage.English);
                    throw new Exception("Missing English model was accepted");
                } catch (FileNotFoundException) { }
                Check(service.ThaiReady, "Missing English files must not unload Thai");
                preferences.ModelDirectory = modelDirectory;
                await service.Load(preferences, timeout.Token, SpeechLanguage.English);
                Check(service.ThaiReady && service.EnglishReady, "Both engines must remain ready");
                Console.WriteLine("PASS: separate engine readiness, no fallback, missing-model isolation; " + service.Gpu);
                byte[] thai = WaveFile.Read(args[2]), english = WaveFile.Read(args[3]);
                string thaiText = await service.Transcribe(thai, new string[0], timeout.Token, SpeechLanguage.Thai);
                Check(!String.IsNullOrWhiteSpace(thaiText), "Empty Thai output");
                Console.WriteLine("Thai synthetic fixture: " + thaiText);
                var clock = Stopwatch.StartNew();
                string englishText = await service.Transcribe(english, new string[0], timeout.Token, SpeechLanguage.English);
                clock.Stop();
                Check(englishText.IndexOf("chest pain", StringComparison.OrdinalIgnoreCase) >= 0, "English fixture did not use the English engine");
                Console.WriteLine("English synthetic fixture (" + (english.Length / 32000.0).ToString("F2") + " s audio, " + clock.Elapsed.TotalSeconds.ToString("F3") + " s transcription): " + englishText);
                Check(await service.Transcribe(new byte[32000], new string[0], timeout.Token, SpeechLanguage.Thai) == "", "Thai silence");
                Check(await service.Transcribe(new byte[32000], new string[0], timeout.Token, SpeechLanguage.English) == "", "English silence");
                try {
                    await service.Transcribe(new byte[1601], new string[0], timeout.Token, SpeechLanguage.English);
                    throw new Exception("Malformed audio was accepted");
                } catch (InvalidOperationException) { }
                Check(await service.Transcribe(new byte[32000], new string[0], timeout.Token, SpeechLanguage.English) == "", "English recovery after malformed audio");
                Check(service.ThaiReady && service.EnglishReady, "Recoverable error must preserve both engines");
                Console.WriteLine("PASS: actual app speech service, Thai/English switching, silence, malformed-audio recovery");
            }
        }
    }
}
