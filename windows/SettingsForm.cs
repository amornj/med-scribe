using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace MedScribe {
    internal sealed class SettingsForm : Form {
        private readonly Preferences settings;
        private readonly ComboBox microphone;
        private readonly TextBox python, ollama, modelDirectory;
        private readonly CheckBox hotkey;
        private readonly RichTextBox log;
        private bool settingUp;
        internal SettingsForm(Preferences settings, string status) {
            this.settings = settings;
            Text = "Models & settings · Med Scribe"; Size = new Size(820, 780); MinimumSize = new Size(750, 720);
            StartPosition = FormStartPosition.CenterParent; BackColor = Theme.Background; Font = new Font("Segoe UI", 10);
            var root = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(24), ColumnCount = 1, RowCount = 10 };
            foreach (int height in new[] { 45, 68, 60, 70, 70, 70, 38, 50 }) root.RowStyles.Add(new RowStyle(SizeType.Absolute, height));
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 100)); root.RowStyles.Add(new RowStyle(SizeType.Absolute, 48)); Controls.Add(root);
            root.Controls.Add(Theme.Label("Your private speech & note workspace", 18, Theme.Ink), 0, 0);
            var description = Theme.Label("Speech: Typhoon CTX (Thai) · Whisper base.en (English) · NVIDIA CUDA\nNotes: MedGemma 2 E4B · private local Ollama service\n" + status, 10, Theme.Muted);
            description.Dock = DockStyle.Fill; description.AutoSize = false; root.Controls.Add(description, 0, 1);
            var micRow = new FlowLayoutPanel { Dock = DockStyle.Fill };
            micRow.Controls.Add(Theme.Label("Microphone", 10, Theme.Ink));
            microphone = Theme.Combo(AudioRecorder.Devices(), ""); microphone.Width = 480;
            microphone.SelectedIndex = Math.Max(0, Math.Min(microphone.Items.Count - 1, settings.Microphone + 1)); micRow.Controls.Add(microphone); root.Controls.Add(micRow, 0, 2);
            python = PathRow(root, 3, "Python runtime", settings.PythonPath, "Python executable|python.exe|Executable|*.exe");
            ollama = PathRow(root, 4, "Ollama executable", settings.OllamaPath, "Ollama executable|ollama.exe|Executable|*.exe");
            modelDirectory = PathRow(root, 5, "Local GPU model folder (kept separate from the Windows app)", settings.ModelDirectory, null);
            hotkey = new CheckBox { Text = "Enable global Right Alt (Thai) / Right Ctrl (English) hold-to-record", Checked = settings.HotkeyEnabled, AutoSize = true, ForeColor = Theme.Ink }; root.Controls.Add(hotkey, 0, 6);
            var actions = new FlowLayoutPanel { Dock = DockStyle.Fill };
            var setup = Theme.Button("Setup models", true); setup.Click += async delegate { await Setup(setup); };
            var note = Theme.Label("First setup downloads model files. After setup, inference runs locally.", 9, Theme.Muted); note.Margin = new Padding(8, 10, 0, 0);
            actions.Controls.AddRange(new Control[] { setup, note }); root.Controls.Add(actions, 0, 7);
            log = Theme.Editor("Model setup progress"); log.ReadOnly = true; log.Font = new Font("Consolas", 9);
            log.Text = "Speech and note models run on this PC's GPU. Weights and the Python runtime are separate from the app.\nOnly preferences and your personal dictionary are remembered automatically.\nEncounter audio and text are not saved automatically.\n\nClose GPU-heavy apps if model loading runs out of memory.";
            root.Controls.Add(log, 0, 8);
            var footer = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.RightToLeft, Padding = new Padding(0, 9, 0, 0) };
            var save = Theme.Button("Save & load models", true); save.Click += delegate {
                if (settingUp) return;
                settings.PythonPath = python.Text.Trim(); settings.OllamaPath = ollama.Text.Trim(); settings.ModelDirectory = modelDirectory.Text.Trim(); settings.Microphone = microphone.SelectedIndex - 1; settings.HotkeyEnabled = hotkey.Checked;
                try { Store.Save("preferences.json", settings); DialogResult = DialogResult.OK; Close(); }
                catch (Exception ex) { MessageBox.Show(this, ex.Message, "Could not save settings"); }
            };
            var cancel = Theme.Button("Close", false); cancel.Click += delegate { if (!settingUp) Close(); };
            footer.Controls.AddRange(new Control[] { save, cancel }); root.Controls.Add(footer, 0, 9);
            FormClosing += delegate(object sender, FormClosingEventArgs e) { if (settingUp) { e.Cancel = true; log.AppendText("\nSetup is still running. Wait for it to finish before closing this window.\n"); } };
        }
        private TextBox PathRow(TableLayoutPanel root, int row, string caption, string value, string filter) {
            var panel = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 2 };
            panel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100)); panel.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 100));
            panel.Controls.Add(Theme.Label(caption, 9, Theme.Muted), 0, 0);
            var box = new TextBox { Text = value, Dock = DockStyle.Fill, Font = new Font("Segoe UI", 9) }; panel.Controls.Add(box, 0, 1);
            var browse = Theme.Button("Browse…", false); browse.MinimumSize = new Size(85, 30); browse.Height = 30; browse.Padding = new Padding(1);
            browse.Click += delegate {
                if (filter == null) { using (var dialog = new FolderBrowserDialog { SelectedPath = box.Text, Description = "Choose the separate local model folder" }) if (dialog.ShowDialog(this) == DialogResult.OK) box.Text = dialog.SelectedPath; }
                else { using (var dialog = new OpenFileDialog { Filter = filter }) if (dialog.ShowDialog(this) == DialogResult.OK) box.Text = dialog.FileName; }
            };
            panel.Controls.Add(browse, 1, 1); root.Controls.Add(panel, 0, row); return box;
        }
        private async Task Setup(Button button) {
            settingUp = true; button.Enabled = false; log.Clear();
            try {
                string script = Path.Combine(SpeechService.Base, "scripts", "Setup-Models.ps1");
                if (!File.Exists(script)) throw new FileNotFoundException("Setup script is missing. Rebuild or extract the complete app folder.");
                var start = new ProcessStartInfo("powershell.exe", "-NoProfile -File " + SpeechService.Quote(script) + " -AppDirectory " + SpeechService.Quote(SpeechService.Base) + " -OllamaPath " + SpeechService.Quote(ollama.Text.Trim()) + " -ModelDirectory " + SpeechService.Quote(modelDirectory.Text.Trim()) + " -PythonPath " + SpeechService.Quote(python.Text.Trim()));
                start.UseShellExecute = false; start.CreateNoWindow = true; start.RedirectStandardOutput = true; start.RedirectStandardError = true;
                using (var process = new Process { StartInfo = start }) {
                    DataReceivedEventHandler output = delegate(object sender, DataReceivedEventArgs e) { if (e.Data != null && !IsDisposed) BeginInvoke(new Action(delegate { log.AppendText(e.Data + "\n"); log.ScrollToCaret(); })); };
                    process.OutputDataReceived += output; process.ErrorDataReceived += output;
                    process.Start(); process.BeginOutputReadLine(); process.BeginErrorReadLine();
                    await Task.Run(delegate { process.WaitForExit(); });
                    if (process.ExitCode != 0) throw new InvalidOperationException("Setup did not finish. See the output above. You can correct the issue and run Setup models again.");
                }
                log.AppendText("\nSetup complete. Choose Save & load models.\n");
            } catch (Exception ex) { log.AppendText("\n" + ex.Message + "\n"); }
            finally { settingUp = false; button.Enabled = true; }
        }
    }
}
