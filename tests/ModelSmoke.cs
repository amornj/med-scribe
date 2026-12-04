using System;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace MedScribe {
    internal static class ModelSmoke {
        private static void Main(string[] args) { Run().GetAwaiter().GetResult(); }
        private static async Task Run() {
            using (var service = new NoteService())
            using (var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(8))) {
                if (!await service.Installed(timeout.Token)) throw new Exception("Exact MedGemma 2 E4B model not installed");
                string source = "ข้อมูลทดสอบสมมติ แพทย์บอกว่า ผู้ป่วยมีอาการไอสองวัน ไม่มีไข้ อุณหภูมิ 37 องศาเซลเซียส BP 120/80 mmHg. แพทย์ยังไม่ได้ระบุ diagnosis หรือ plan. ไม่ได้ให้ข้อมูลยาและการแพ้ยา.";
                foreach (string format in Notes.Formats) {
                    var output = new StringBuilder();
                    await service.Generate(source, format, Notes.Languages[0], Notes.Modes[0], delegate(string text) { output.Append(text); }, timeout.Token);
                    if (output.Length < 30) throw new Exception("Empty " + format);
                    string result = output.ToString();
                    if (!result.Contains("120/80") || !result.Contains("37")) throw new Exception("Missing dictated values in " + format);
                    if (!result.Contains("ไม่มีไข้")) throw new Exception("Missing explicitly negated fever in " + format);
                    if (result.Contains("amoxicillin") || result.Contains("paracetamol")) throw new Exception("Invented treatment in " + format);
                    Console.WriteLine("PASS " + format + " (" + result.Length + " characters)");
                    Console.WriteLine(result);
                }
                using (var cancelled = new CancellationTokenSource()) {
                    cancelled.Cancel();
                    try { await service.Generate(source, "SOAP", Notes.Languages[0], Notes.Modes[0], delegate { }, cancelled.Token); throw new Exception("Cancellation was ignored"); }
                    catch (OperationCanceledException) { Console.WriteLine("PASS canceled note request"); }
                }
            }
        }
    }
}
