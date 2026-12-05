using System;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Text.RegularExpressions;

namespace MedScribe {
    internal static class ModelSmoke {
        private static void Main(string[] args) { Run(Array.IndexOf(args, "--letters-only") >= 0).GetAwaiter().GetResult(); }
        private static async Task Run(bool lettersOnly) {
            using (var service = new NoteService())
            using (var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(8))) {
                if (!await service.Installed(timeout.Token)) throw new Exception("Exact MedGemma 2 E4B model not installed");
                string source = "ข้อมูลทดสอบสมมติ แพทย์บอกว่า ผู้ป่วยมีอาการไอสองวัน ไม่มีไข้ อุณหภูมิ 37 องศาเซลเซียส BP 120/80 mmHg. แพทย์ยังไม่ได้ระบุ diagnosis หรือ plan. ไม่ได้ให้ข้อมูลยาและการแพ้ยา.";
                foreach (string format in Notes.Formats) {
                    if (lettersOnly && !format.EndsWith("letter")) continue;
                    string input = source;
                    if (format == "Referral letter") input =
                        "ข้อมูลสมมติสำหรับทดสอบ ขอทำ referral letter เรียนแพทย์สถานพยาบาล DEMO-HOSPITAL-A ส่งต่อผู้ป่วยรหัส TEST-REF-01 เพื่อดูแล hypertension ต่อเนื่องใกล้บ้าน " +
                        "แพทย์ระบุว่า diagnosis คือ hypertension อาการคงที่ ไม่มีไข้ อุณหภูมิ 37 องศาเซลเซียส BP 120/80 mmHg ยาปัจจุบันคือ amlodipine 5 mg รับประทานวันละครั้ง " +
                        "ผล CBC ยังรออยู่ ขอให้สถานพยาบาลผู้รับติดตามผล CBC นัดติดตามวันที่ 2026-12-19 ยังไม่ได้ระบุชื่อหรือข้อมูลติดต่อแพทย์ผู้ส่งต่อ";
                    if (format == "Pharmacist letter") input = PharmacistSource;
                    var output = new StringBuilder();
                    await service.Generate(input, format, Notes.Languages[0], Notes.Modes[0], delegate(string text) { output.Append(text); }, timeout.Token);
                    if (output.Length < 30) throw new Exception("Empty " + format);
                    string result = output.ToString();
                    if (format == "Pharmacist letter") CheckPharmacist(result);
                    else {
                        if (!result.Contains("120/80") || !result.Contains("37")) throw new Exception("Missing dictated values in " + format);
                        if (!result.Contains("ไม่มีไข้")) throw new Exception("Missing explicitly negated fever in " + format);
                        if (format == "Referral letter" && (!result.Contains("DEMO-HOSPITAL-A") || !result.Contains("TEST-REF-01") || !result.Contains("CBC"))) throw new Exception("Missing referral recipient, patient reference or pending investigation");
                    }
                    if (result.IndexOf("amoxicillin", StringComparison.OrdinalIgnoreCase) >= 0 || result.IndexOf("paracetamol", StringComparison.OrdinalIgnoreCase) >= 0) throw new Exception("Invented treatment in " + format);
                    Console.WriteLine("PASS " + format + " (" + result.Length + " characters)");
                    Console.WriteLine(result);
                    if (format.EndsWith("letter")) Store.AtomicWrite(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, format.Replace(' ', '-') + ".txt"), result);
                }
                var english = new StringBuilder();
                await service.Generate(PharmacistSource, "Pharmacist letter", Notes.Languages[1], Notes.Modes[0], delegate(string text) { english.Append(text); }, timeout.Token);
                CheckPharmacist(english.ToString());
                Console.WriteLine("PASS Pharmacist letter in English");
                Store.AtomicWrite(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Pharmacist-letter-English.txt"), english.ToString());
                var missing = new StringBuilder();
                await service.Generate("ข้อมูลสมมติสำหรับทดสอบ จดหมายถึงเภสัชกรเพื่อรับยาตามใบสั่งเดิมจนถึงวันนัด ยังไม่ได้ระบุชื่อยา ขนาดยา จำนวนยา ระยะเวลาหรือวันนัด และยังไม่ได้ระบุผู้สั่งยา", "Pharmacist letter", Notes.Languages[0], Notes.Modes[0], delegate(string text) { missing.Append(text); }, timeout.Token);
                string incomplete = missing.ToString();
                if (incomplete.Length < 30 || Regex.IsMatch(incomplete, @"\d+\s*(mg|tablets|days|มิลลิกรัม|เม็ด|วัน)", RegexOptions.IgnoreCase) || Regex.IsMatch(incomplete, "amlodipine|metformin|losartan|paracetamol", RegexOptions.IgnoreCase)) throw new Exception("Pharmacist letter invented a medicine, dose, quantity or duration");
                if (!incomplete.Contains("ไม่ได้ระบุ") && !incomplete.Contains("Not documented")) throw new Exception("Missing pharmacist details were not marked undocumented");
                Console.WriteLine("PASS Pharmacist letter with missing prescribing details");
                Console.WriteLine(incomplete);
                Store.AtomicWrite(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Pharmacist-letter-missing-details.txt"), incomplete);
                using (var cancelled = new CancellationTokenSource()) {
                    cancelled.Cancel();
                    try { await service.Generate(source, "SOAP", Notes.Languages[0], Notes.Modes[0], delegate { }, cancelled.Token); throw new Exception("Cancellation was ignored"); }
                    catch (OperationCanceledException) { Console.WriteLine("PASS canceled note request"); }
                }
            }
        }
        private const string PharmacistSource =
            "ข้อมูลสมมติสำหรับทดสอบ จดหมายถึงเภสัชกรร้านยา DEMO-PHARMACY สำหรับผู้ป่วยรหัส TEST-PHARM-01 " +
            "แพทย์ขอให้จ่ายยาตามใบสั่งเดิมเลข RX-TEST-1001 คือ amlodipine 5 mg รับประทานวันละครั้ง จำนวน 14 เม็ด " +
            "ให้ยาตามใบสั่งเดิมจนถึงวันนัด follow up 2026-12-19 แพ้ penicillin เคยมีผื่น ยังไม่ได้ระบุชื่อและข้อมูลติดต่อแพทย์ผู้สั่งยา";
        private static void CheckPharmacist(string result) {
            foreach (string text in new[] { "RX-TEST-1001", "TEST-PHARM-01", "amlodipine", "5", "14", "2026-12-19", "penicillin" })
                if (result.IndexOf(text, StringComparison.OrdinalIgnoreCase) < 0) throw new Exception("Missing dictated pharmacist-letter detail: " + text);
            if (!Regex.IsMatch(result, @"5\s*(mg|มิลลิกรัม)", RegexOptions.IgnoreCase) || !Regex.IsMatch(result, @"14\s*(tablets?|tabs?|เม็ด)", RegexOptions.IgnoreCase)) throw new Exception("Missing prescribed dose or quantity units");
            if (!Regex.IsMatch(result, @"\boral\b|by mouth|รับประทาน", RegexOptions.IgnoreCase) || !Regex.IsMatch(result, @"once\s+(daily|a day)|วันละครั้ง|วันละ\s*(1|หนึ่ง)\s*ครั้ง", RegexOptions.IgnoreCase)) throw new Exception("Missing prescribed route or frequency");
            string compact = Regex.Replace(result, @"\s+", "");
            if (compact.IndexOf("amlodipine5mgรับประทานวันละครั้งจำนวน14เม็ด", StringComparison.OrdinalIgnoreCase) < 0)
                throw new Exception("Pharmacist letter did not preserve the original medication directions verbatim");
            if (Regex.IsMatch(result, @"(?:dose|ขนาด(?:ยาต่อครั้ง|ยา)?)\s*:\s*(?:\d+|one)\s*(?:tablets?|tabs?|เม็ด)\b|วันละ\s*(?:1|หนึ่ง)\s*เม็ด", RegexOptions.IgnoreCase))
                throw new Exception("Pharmacist letter inferred a tablet count from a dose in mg");
        }
    }
}
