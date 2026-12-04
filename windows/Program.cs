using System;
using System.IO;
using System.Threading;
using System.Windows.Forms;
using System.Reflection;

[assembly: AssemblyTitle("Med Scribe")]
[assembly: AssemblyDescription("Thai-English clinical dictation and encounter notes")]
[assembly: AssemblyVersion("0.1.0.0")]
[assembly: AssemblyFileVersion("0.1.0.0")]
namespace MedScribe {
    internal static class Program {
        [STAThread] private static void Main(string[] args) {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            bool created;
            using (var mutex = new Mutex(true, "Local\\MedScribe.Windows", out created)) {
                if (!created) { MessageBox.Show("Med Scribe is already running. Open it from the system tray.", "Med Scribe"); return; }
                try { Application.Run(new MainForm()); }
                catch (Exception ex) { MessageBox.Show(ex.Message, "Med Scribe", MessageBoxButtons.OK, MessageBoxIcon.Error); }
            }
        }
    }
}
