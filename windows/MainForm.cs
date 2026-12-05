using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace MedScribe {
    internal sealed class MainForm : Form {
        private Preferences preferences;
        private List<PersonalTerm> personal;
        private readonly SpeechService speech = new SpeechService();
        private readonly NoteService notes = new NoteService();
        private readonly AudioRecorder recorder = new AudioRecorder();
        private readonly KeyboardMonitor keyboard = new KeyboardMonitor();
        private readonly NotifyIcon tray;
        private readonly Icon recordingIcon = Theme.MakeIcon(Theme.Red), processingIcon = Theme.MakeIcon(Color.FromArgb(194, 132, 30));
        private readonly System.Windows.Forms.Timer timer;
        private readonly RichTextBox transcript, draft;
        private readonly Label sourceEmpty, draftEmpty, status, modelStatus, noteState, vocabStatus;
        private readonly TextBox patient;
        private readonly ComboBox mode, format, language, specialty, speechLanguage;
        private readonly Button record, generate, cancel, retry, discard, settings, dictionary, fresh, open, save, importAudio;
        private readonly CheckBox reviewed;
        private readonly LevelMeter meter;
        private CancellationTokenSource operation;
        private byte[] pending;
        private int pendingOffset;
        private string[] pendingTerms;
        private SpeechLanguage pendingLanguage;
        private SpeechLanguage SelectedSpeechLanguage { get { return speechLanguage.SelectedIndex == 1 ? SpeechLanguage.English : SpeechLanguage.Thai; } }
        private bool busy, generating, exiting, hotkeyRecording, hydrating, outdated, noteComplete;
        private DateTime recordedAt;
        private string startedAt = DateTimeOffset.Now.ToString("o"), generatedSource = "", generatedFormat = "";
        private bool changed;
        internal MainForm() {
            string loadError = null;
            try { preferences = Store.Load("preferences.json", new Preferences()); personal = Store.Load("dictionary.json", new List<PersonalTerm>()); }
            catch (Exception ex) { preferences = new Preferences(); personal = new List<PersonalTerm>(); loadError = "Saved preferences could not be read: " + ex.Message; }
            Text = "Med Scribe · Thai–English clinical workspace"; Size = new Size(1260, 850); MinimumSize = new Size(1060, 740);
            StartPosition = FormStartPosition.CenterScreen; BackColor = Theme.Background; ForeColor = Theme.Ink; Font = new Font("Segoe UI", 10); Icon = Theme.MakeIcon();
            var root = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(28, 22, 28, 16), ColumnCount = 1, RowCount = 7 };
            foreach (int h in new[] { 78, 48, 70, 92 }) root.RowStyles.Add(new RowStyle(SizeType.Absolute, h));
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 100)); root.RowStyles.Add(new RowStyle(SizeType.Absolute, 76)); root.RowStyles.Add(new RowStyle(SizeType.Absolute, 64)); Controls.Add(root);
            var heading = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2 };
            heading.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100)); heading.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 290));
            var brand = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false };
            var title = Theme.Label("med scribe", 26, Theme.Ink); title.Font = new Font("Segoe UI Semibold", 26);
            brand.Controls.Add(title); brand.Controls.Add(Theme.Label("Your words. Clearer care.   /   บันทึกการดูแล จากเสียงของคุณ", 10, Theme.Muted)); heading.Controls.Add(brand, 0, 0);
            var badge = Theme.Label("TH + EN    •    LOCAL WORKSPACE\nWindows 10 / 11   ·   v0.3.0", 9, Theme.Teal); badge.TextAlign = ContentAlignment.MiddleRight; badge.Dock = DockStyle.Fill; heading.Controls.Add(badge, 1, 0); root.Controls.Add(heading, 0, 0);
            var commands = new FlowLayoutPanel { Dock = DockStyle.Fill, WrapContents = false };
            fresh = Theme.Button("+ New encounter", false); fresh.Click += delegate { NewEncounter(); };
            open = Theme.Button("Open", false); open.MinimumSize = new Size(70, 38); open.Click += delegate { OpenEncounter(); };
            save = Theme.Button("Save encounter", false); save.Click += delegate { SaveEncounter(); };
            dictionary = Theme.Button("Medical dictionary", false); dictionary.Click += delegate { EditDictionary(); };
            settings = Theme.Button("Models & settings", false); settings.Click += async delegate { await EditSettings(); };
            commands.Controls.AddRange(new Control[] { fresh, open, save, dictionary, settings }); root.Controls.Add(commands, 0, 1);
            var details = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 3, Padding = new Padding(0, 8, 0, 0) };
            details.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 40)); details.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 30)); details.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 30));
            patient = new TextBox { Dock = DockStyle.Top, Font = new Font("Segoe UI", 11), AccessibleName = "Patient or encounter reference", MaxLength = 120 };
            specialty = Theme.Combo(Vocabulary.Specialties, preferences.Specialty); specialty.Dock = DockStyle.Top;
            mode = Theme.Combo(Notes.Modes, preferences.CaptureMode); mode.Dock = DockStyle.Top;
            AddField(details, 0, "ENCOUNTER REFERENCE  ·  OPTIONAL", patient); AddField(details, 1, "SPECIALTY", specialty); AddField(details, 2, "RECORDING MODE", mode); root.Controls.Add(details, 0, 2);
            var options = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 3, Padding = new Padding(0, 8, 0, 0) };
            options.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 40)); options.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 30)); options.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 30));
            vocabStatus = Theme.Label("", 9, Theme.Teal); vocabStatus.Dock = DockStyle.Fill; vocabStatus.AutoSize = false;
            var context = new TableLayoutPanel { Dock = DockStyle.Fill, RowCount = 3, ColumnCount = 1, Margin = new Padding(0, 0, 16, 0) };
            context.RowStyles.Add(new RowStyle(SizeType.Absolute, 20)); context.RowStyles.Add(new RowStyle(SizeType.Absolute, 28)); context.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            context.Controls.Add(Theme.Label("SPEECH LANGUAGE", 8.5f, Theme.Muted), 0, 0);
            speechLanguage = Theme.Combo(SpeechLanguages.Labels, preferences.SpeechLanguage == "en" ? SpeechLanguages.Labels[1] : SpeechLanguages.Labels[0]); speechLanguage.Dock = DockStyle.Top;
            context.Controls.Add(speechLanguage, 0, 1); context.Controls.Add(vocabStatus, 0, 2);
            options.Controls.Add(context, 0, 0);
            format = Theme.Combo(Notes.Formats, preferences.NoteFormat); format.Dock = DockStyle.Top;
            language = Theme.Combo(Notes.Languages, preferences.NoteLanguage); language.Dock = DockStyle.Top;
            AddField(options, 1, "NOTE FORMAT", format); AddField(options, 2, "NOTE LANGUAGE", language); root.Controls.Add(options, 0, 3);
            var editors = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, Margin = new Padding(0) };
            editors.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50)); editors.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
            transcript = Theme.Editor("Editable source transcript"); draft = Theme.Editor("Editable clinical note");
            sourceEmpty = Empty("Start with a conversation.\nOr just the important details.\n\nHold Right Alt for Thai + medical English,\nor Right Ctrl for English.\nChoose Speech language for Record / WAV.\n\nReview names, numbers, and medications\nbefore creating a note.", transcript);
            draftEmpty = Empty("A clear note starts here.\n\nChoose a format, review the transcript,\nthen select Create note.\n\nThe draft uses only what was stated.\nReview it before use.", draft);
            var sourceCard = EditorCard("01   Source transcript", "ต้นฉบับ · editable", transcript, sourceEmpty); sourceCard.Margin = new Padding(0, 0, 10, 0);
            var noteCard = EditorCard("02   Note / letter", "บันทึก / จดหมาย · editable draft", draft, draftEmpty); noteCard.Margin = new Padding(10, 0, 0, 0);
            var sourceTools = new FlowLayoutPanel { Dock = DockStyle.Fill, WrapContents = false };
            importAudio = Theme.Button("Import WAV", false); importAudio.Click += async delegate { await ImportAudio(); };
            var copySource = Theme.Button("Copy transcript", false); copySource.Click += delegate { Copy(transcript.Text); };
            sourceTools.Controls.AddRange(new Control[] { importAudio, copySource }); sourceCard.Controls.Add(sourceTools, 0, 2);
            var noteTools = new FlowLayoutPanel { Dock = DockStyle.Fill, WrapContents = false };
            var copyNote = Theme.Button("Copy note", false); copyNote.Click += delegate { if (draft.TextLength > 0) Copy(ExportNote()); };
            var exportNote = Theme.Button("Export .txt", false); exportNote.Click += delegate { ExportText(); };
            reviewed = new CheckBox { Text = "Reviewed", AutoSize = true, ForeColor = Theme.Muted, Margin = new Padding(8, 9, 0, 0) };
            reviewed.CheckedChanged += delegate { if (!hydrating) changed = true; UpdateNoteState(); };
            noteTools.Controls.AddRange(new Control[] { copyNote, exportNote, reviewed }); noteCard.Controls.Add(noteTools, 0, 2);
            noteState = Theme.Label("DRAFT · clinician review required", 8.5f, Theme.Muted); noteState.Dock = DockStyle.Fill; noteCard.Controls.Add(noteState, 0, 3);
            editors.Controls.Add(sourceCard, 0, 0); editors.Controls.Add(noteCard, 1, 0); root.Controls.Add(editors, 0, 4);
            var transport = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 3, Padding = new Padding(0, 16, 0, 0) };
            transport.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 260)); transport.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100)); transport.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 410));
            record = Theme.Button("●  Record", true); record.Dock = DockStyle.Top; record.Click += async delegate { if (recorder.Recording) await FinishRecording(); else StartRecording(false, SelectedSpeechLanguage); };
            transport.Controls.Add(record, 0, 0);
            meter = new LevelMeter { Dock = DockStyle.Top, Margin = new Padding(18, 2, 18, 0) }; transport.Controls.Add(meter, 1, 0);
            var right = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.RightToLeft, WrapContents = false };
            generate = Theme.Button("Create note  →", true); generate.Click += async delegate { await GenerateNote(); };
            cancel = Theme.Button("Cancel", false); cancel.Click += delegate { if (operation != null) operation.Cancel(); if (!generating) speech.Dispose(); }; cancel.Visible = false;
            retry = Theme.Button("Retry audio", false); retry.Visible = false; retry.Click += async delegate { await TranscribePending(); };
            discard = Theme.Button("Discard audio", false); discard.Visible = false; discard.Click += delegate { if (MessageBox.Show(this, "Discard the unprocessed recording? Completed transcript text will remain.", "Discard audio", MessageBoxButtons.YesNo) == DialogResult.Yes) { ClearPending(); UpdateControls(); SetStatus("Unprocessed audio discarded."); } };
            right.Controls.AddRange(new Control[] { generate, cancel, retry, discard }); transport.Controls.Add(right, 2, 0); root.Controls.Add(transport, 0, 5);
            var footer = new TableLayoutPanel { Dock = DockStyle.Fill, RowCount = 2, ColumnCount = 1 };
            status = Theme.Label("Open Models & settings to prepare the speech and note models.", 9.5f, Theme.Ink); status.AutoSize = false; status.Dock = DockStyle.Fill;
            modelStatus = Theme.Label("Hold Right Alt: Thai  ·  Hold Right Ctrl: English  ·  Release to transcribe.", 8.5f, Theme.Muted); modelStatus.AutoSize = false; modelStatus.Dock = DockStyle.Fill;
            footer.Controls.Add(status, 0, 0); footer.Controls.Add(modelStatus, 0, 1); root.Controls.Add(footer, 0, 6);
            transcript.TextChanged += delegate { sourceEmpty.Visible = transcript.TextLength == 0; SourceChanged(); UpdateControls(); };
            draft.TextChanged += delegate { draftEmpty.Visible = draft.TextLength == 0; if (!hydrating && !generating) { changed = true; reviewed.Checked = false; } UpdateNoteState(); };
            foreach (var combo in new[] { mode, format, language, specialty }) combo.SelectedIndexChanged += delegate { SourceChanged(); UpdateVocabulary(); };
            speechLanguage.SelectedIndexChanged += delegate { UpdateVocabulary(); UpdateControls(); };
            patient.TextChanged += delegate { SourceChanged(); };
            keyboard.Changed += delegate(SpeechLanguage captureLanguage, bool down) { BeginInvoke(new Action(async delegate { if (down) StartRecording(true, captureLanguage); else if (hotkeyRecording && recorder.Recording && pendingLanguage == captureLanguage) await FinishRecording(); })); };
            var menu = new ContextMenuStrip(); menu.Items.Add("Open Med Scribe", null, delegate { ShowWindow(); });
            menu.Items.Add("Pause / resume dictation shortcuts", null, delegate { if (recorder.Recording || busy) return; preferences.HotkeyEnabled = !preferences.HotkeyEnabled; UpdateControls(); SetStatus(preferences.HotkeyEnabled ? "Right Alt / Right Ctrl enabled." : "Dictation shortcuts paused. Use the Record button."); });
            menu.Items.Add("Quit Med Scribe", null, delegate { Quit(); });
            tray = new NotifyIcon { Icon = Icon, Text = "Med Scribe", ContextMenuStrip = menu, Visible = true }; tray.DoubleClick += delegate { ShowWindow(); };
            timer = new System.Windows.Forms.Timer { Interval = 100 }; timer.Tick += async delegate {
                meter.Level = recorder.Level; meter.Recording = recorder.Recording; meter.Invalidate();
                if (recorder.Recording) {
                    var elapsed = DateTime.UtcNow - recordedAt;
                    record.Text = "■  Stop recording   " + elapsed.ToString(@"mm\:ss");
                    if (elapsed.TotalMinutes >= 30) await FinishRecording();
                }
            }; timer.Start();
            Shown += async delegate {
                try { keyboard.Start(); } catch (Exception ex) { preferences.HotkeyEnabled = false; SetStatus(ex.Message, true); }
                if (loadError != null) MessageBox.Show(this, loadError, "Preferences");
                if (File.Exists(preferences.PythonPath) && (File.Exists(Path.Combine(SpeechService.ModelPath(preferences, SpeechLanguage.Thai), "config.json")) || File.Exists(Path.Combine(SpeechService.ModelPath(preferences, SpeechLanguage.English), "config.json")))) await LoadModels();
                UpdateControls();
            };
            FormClosing += delegate(object sender, FormClosingEventArgs e) { if (!exiting && e.CloseReason != CloseReason.WindowsShutDown) { e.Cancel = true; Hide(); if (recorder.Recording) tray.ShowBalloonTip(1500, "Med Scribe is recording", "Release the recording shortcut or reopen Med Scribe to stop recording.", ToolTipIcon.Info); } };
            Microsoft.Win32.SystemEvents.SessionSwitch += SessionChanged;
            Microsoft.Win32.SystemEvents.PowerModeChanged += PowerChanged;
            UpdateVocabulary(); UpdateControls();
        }
        private void AddField(TableLayoutPanel root, int column, string caption, Control control) {
            var panel = new TableLayoutPanel { Dock = DockStyle.Fill, RowCount = 2, ColumnCount = 1, Margin = new Padding(0, 0, 16, 0) };
            panel.RowStyles.Add(new RowStyle(SizeType.Absolute, 23)); panel.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            panel.Controls.Add(Theme.Label(caption, 8.5f, Theme.Muted), 0, 0); panel.Controls.Add(control, 0, 1); root.Controls.Add(panel, column, 0);
        }
        private Label Empty(string text, RichTextBox editor) {
            var label = Theme.Label(text, 11, Theme.Muted); label.AutoSize = false; label.Dock = DockStyle.Fill; label.Padding = new Padding(10, 22, 0, 0); label.Cursor = Cursors.IBeam;
            label.Click += delegate { label.Visible = false; editor.Focus(); };
            editor.Leave += delegate { if (editor.TextLength == 0) label.Visible = true; }; return label;
        }
        private TableLayoutPanel EditorCard(string title, string subtitle, RichTextBox editor, Label empty) {
            var card = new TableLayoutPanel { Dock = DockStyle.Fill, BackColor = Color.White, Padding = new Padding(18, 14, 18, 8), RowCount = 4, ColumnCount = 1 };
            card.RowStyles.Add(new RowStyle(SizeType.Absolute, 54)); card.RowStyles.Add(new RowStyle(SizeType.Percent, 100)); card.RowStyles.Add(new RowStyle(SizeType.Absolute, 48)); card.RowStyles.Add(new RowStyle(SizeType.Absolute, 24));
            var heading = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false }; var name = Theme.Label(title, 13, Theme.Ink); name.Font = new Font("Segoe UI Semibold", 13); heading.Controls.Add(name); heading.Controls.Add(Theme.Label(subtitle, 9, Theme.Muted)); card.Controls.Add(heading, 0, 0);
            var surface = new Panel { Dock = DockStyle.Fill, Margin = new Padding(0, 0, 0, 10) }; surface.Controls.Add(editor); surface.Controls.Add(empty); empty.BringToFront(); card.Controls.Add(surface, 0, 1); return card;
        }
        private void SourceChanged() {
            if (hydrating) return;
            changed = true;
            if (draft.TextLength > 0) { outdated = true; reviewed.Checked = false; }
            UpdateNoteState();
        }
        private void UpdateNoteState() {
            if (reviewed == null || noteState == null) return;
            reviewed.Enabled = !busy && noteComplete && !outdated && draft.TextLength > 0;
            noteState.Text = generating ? "WRITING DRAFT…" : outdated ? "SOURCE CHANGED · regenerate the note" : !noteComplete && draft.TextLength > 0 ? "INCOMPLETE DRAFT · generate again" : reviewed.Checked ? "Reviewed by clinician" : "DRAFT · clinician review required";
            noteState.ForeColor = outdated || (!noteComplete && draft.TextLength > 0) ? Theme.Red : Theme.Muted;
        }
        private void UpdateVocabulary() {
            if (vocabStatus == null) return;
            if (SelectedSpeechLanguage == SpeechLanguage.English) { vocabStatus.Text = "English only  ·  Right Ctrl"; return; }
            string category = Convert.ToString(specialty.SelectedItem);
            int count = Vocabulary.Select(category, personal).Length;
            int active = personal.Count(p => p.Enabled && (p.Specialty == "All specialties" || p.Specialty == category));
            vocabStatus.Text = count + " spelling hints  ·  " + active + " personal  ·  Right Alt";
        }
        private void UpdateControls() {
            if (record == null) return;
            bool recording = recorder.Recording;
            foreach (Control control in new Control[] { mode, format, language, specialty, speechLanguage, patient, fresh, open, save, settings, dictionary, importAudio }) control.Enabled = !busy && !recording;
            transcript.ReadOnly = busy || recording; draft.ReadOnly = busy || recording;
            record.Enabled = recording || (!busy && pending == null && speech.ReadyFor(SelectedSpeechLanguage));
            if (!recording) record.Text = "●  Record " + (SelectedSpeechLanguage == SpeechLanguage.English ? "English" : "Thai");
            record.BackColor = recording ? Theme.Red : Theme.Teal;
            generate.Enabled = !busy && !recording && pending == null && !String.IsNullOrWhiteSpace(transcript.Text);
            cancel.Visible = busy; generate.Visible = !busy && pending == null;
            retry.Visible = !busy && pending != null; discard.Visible = !busy && pending != null;
            keyboard.ThaiEnabled = speech.ThaiReady; keyboard.EnglishEnabled = speech.EnglishReady;
            keyboard.Enabled = preferences.HotkeyEnabled && !busy && speech.AnyReady && pending == null;
            if (tray != null) { tray.Text = recording ? "Med Scribe · RECORDING" : busy ? "Med Scribe · processing" : "Med Scribe"; tray.Icon = recording ? recordingIcon : busy ? processingIcon : Icon; }
            UpdateNoteState();
        }
        private void SetStatus(string text, bool error = false) { status.Text = text; status.ForeColor = error ? Theme.Red : Theme.Ink; }
        private void BeginOperation(bool isGeneration) { busy = true; generating = isGeneration; operation = new CancellationTokenSource(); operation.CancelAfter(TimeSpan.FromMinutes(8)); UpdateControls(); }
        private void EndOperation() { busy = false; generating = false; if (operation != null) operation.Dispose(); operation = null; UpdateControls(); }
        private async Task LoadModels() {
            BeginOperation(false);
            try {
                var failures = new List<string>();
                foreach (var captureLanguage in new[] { SpeechLanguage.Thai, SpeechLanguage.English }) {
                    SetStatus("Loading " + (captureLanguage == SpeechLanguage.Thai ? "Typhoon CTX" : "Whisper base.en") + " on your GPU…");
                    try { await speech.Load(preferences, operation.Token, captureLanguage); }
                    catch (OperationCanceledException) { throw; }
                    catch (Exception ex) { failures.Add(ex.Message); }
                }
                string speechStatus = "Typhoon " + (speech.ThaiReady ? "ready" : "unavailable") + "  ·  Whisper " + (speech.EnglishReady ? "ready" : "unavailable");
                SetStatus(failures.Count == 0 ? "Speech ready. Hold Right Alt for Thai or Right Ctrl for English." : String.Join(" ", failures), failures.Count > 0);
                modelStatus.Text = speechStatus + "  ·  Checking MedGemma 2 E4B…";
                try {
                    await notes.EnsureServer(preferences, operation.Token);
                    bool installed = await notes.Installed(operation.Token);
                    modelStatus.Text = speechStatus + "  ·  MedGemma 2 E4B " + (installed ? "installed" : "needs setup") + "  ·  Shortcuts " + (preferences.HotkeyEnabled ? "enabled" : "paused");
                } catch (Exception ex) { modelStatus.Text = speechStatus + "  ·  Note model: " + ex.Message; }
            } catch (Exception ex) { SetStatus(operation.IsCancellationRequested ? "Model loading canceled." : ex.Message, true); modelStatus.Text = "Speech model unavailable  ·  Open Models & settings."; }
            finally { EndOperation(); }
        }
        private void StartRecording(bool fromHotkey, SpeechLanguage captureLanguage) {
            if (busy || recorder.Recording || pending != null) return;
            if (!speech.ReadyFor(captureLanguage)) { SetStatus("Load the " + SpeechLanguages.Name(captureLanguage) + " speech model in Models & settings first.", true); return; }
            try {
                speechLanguage.SelectedIndex = captureLanguage == SpeechLanguage.English ? 1 : 0;
                pendingLanguage = captureLanguage;
                pendingTerms = captureLanguage == SpeechLanguage.Thai ? Vocabulary.Select(Convert.ToString(specialty.SelectedItem), personal) : new string[0];
                recorder.Start(preferences.Microphone); hotkeyRecording = fromHotkey; recordedAt = DateTime.UtcNow;
                SourceChanged();
                string captureHint = captureLanguage == SpeechLanguage.English ? "Recording English. Release Right Ctrl or click Stop to transcribe." : "Recording Thai + medical English. Release Right Alt or click Stop to transcribe.";
                SetStatus(captureHint + (Convert.ToString(mode.SelectedItem) == Notes.Modes[1] ? " Speaker identities are not detected automatically." : ""));
                UpdateControls();
            } catch (Exception ex) { SetStatus(ex.Message, true); }
        }
        private async Task FinishRecording() {
            if (!recorder.Recording) return;
            hotkeyRecording = false;
            pending = recorder.Stop(); pendingOffset = 0;
            if (pending.Length < 9600) { ClearPending(); SetStatus("Recording was too short. Hold the shortcut a little longer."); UpdateControls(); return; }
            UpdateControls(); await TranscribePending();
        }
        internal static int ChunkLength(byte[] audio, int offset) {
            int remaining = audio.Length - offset;
            if (remaining <= 25 * 32000) return remaining;
            // Prefer a quiet 100 ms interval near 20 s, without dropping or repeating samples.
            int best = offset + 20 * 32000; double lowest = Double.MaxValue;
            for (int start = offset + 18 * 32000; start <= offset + 23 * 32000; start += 1600) {
                double energy = 0;
                for (int i = start; i < start + 3200; i += 2) { double sample = (short)(audio[i] | (audio[i + 1] << 8)); energy += sample * sample; }
                if (energy < lowest) { lowest = energy; best = start + 1600; }
            }
            return best - offset;
        }
        private async Task TranscribePending() {
            if (busy || pending == null) return;
            BeginOperation(false);
            try {
                if (!speech.ReadyFor(pendingLanguage)) { SetStatus("Reloading speech model…"); await speech.Load(preferences, operation.Token, pendingLanguage); }
                while (pendingOffset < pending.Length) {
                    operation.Token.ThrowIfCancellationRequested();
                    int length = ChunkLength(pending, pendingOffset);
                    byte[] chunk = new byte[length]; Buffer.BlockCopy(pending, pendingOffset, chunk, 0, length);
                    SetStatus("Transcribing " + TimeSpan.FromSeconds(pendingOffset / 32000.0).ToString(@"mm\:ss") + " / " + TimeSpan.FromSeconds(pending.Length / 32000.0).ToString(@"mm\:ss") + " · " + SpeechLanguages.Name(pendingLanguage) + "…");
                    string result;
                    try { result = await speech.Transcribe(chunk, pendingTerms, operation.Token, pendingLanguage); }
                    finally { Array.Clear(chunk, 0, chunk.Length); }
                    if (!String.IsNullOrWhiteSpace(result)) { transcript.AppendText((transcript.TextLength > 0 ? "\n" : "") + result); }
                    pendingOffset += length;
                }
                ClearPending(); SetStatus("Transcription complete. Review the source, then create your note.");
            } catch (Exception ex) {
                SetStatus(operation.IsCancellationRequested ? "Transcription canceled. Unprocessed audio is held in memory; retry or discard it." : ex.Message + " Audio remains in memory for retry.", true);
            } finally { EndOperation(); }
        }
        private void ClearPending() { if (pending != null) Array.Clear(pending, 0, pending.Length); pending = null; pendingOffset = 0; pendingTerms = null; }
        private async Task GenerateNote() {
            if (busy || recorder.Recording || pending != null) return;
            string source = transcript.Text, selectedFormat = Convert.ToString(format.SelectedItem), selectedLanguage = Convert.ToString(language.SelectedItem), selectedMode = Convert.ToString(mode.SelectedItem);
            try { Notes.UserPrompt(source, selectedFormat, selectedLanguage, selectedMode); }
            catch (Exception ex) { SetStatus(ex.Message, true); return; }
            BeginOperation(true);
            bool started = false;
            try {
                SetStatus("Preparing MedGemma 2 E4B…"); await notes.EnsureServer(preferences, operation.Token);
                if (!await notes.Installed(operation.Token)) throw new IOException("MedGemma 2 E4B is not installed. Run Setup models in Models & settings.");
                reviewed.Checked = false; noteComplete = false; outdated = false; generatedFormat = selectedFormat;
                draft.Clear(); started = true; SetStatus("Creating your " + selectedFormat.ToLowerInvariant() + "…");
                await notes.Generate(source, selectedFormat, selectedLanguage, selectedMode, delegate(string text) {
                    if (!IsDisposed) Invoke(new Action(delegate { draft.AppendText(text); }));
                }, operation.Token);
                if (String.IsNullOrWhiteSpace(draft.Text)) throw new IOException("The model returned no note. Try generating again.");
                generatedSource = source; noteComplete = true; changed = true;
                SetStatus("Draft ready. Review the source and verify the note before use.");
            } catch (Exception ex) {
                if (started && draft.TextLength > 0) { draft.AppendText("\n\n[INCOMPLETE DRAFT — generation did not finish]"); changed = true; }
                SetStatus(operation.IsCancellationRequested ? "Note generation canceled. Any partial note is marked incomplete." : ex.Message, true);
            } finally { EndOperation(); }
        }
        private void Copy(string text) {
            if (String.IsNullOrEmpty(text)) return;
            try { Clipboard.SetText(text); SetStatus("Copied to clipboard."); }
            catch (Exception ex) { SetStatus("Clipboard unavailable: " + ex.Message, true); }
        }
        private string ExportNote() {
            string state = !noteComplete ? "INCOMPLETE DRAFT" : outdated ? "OUTDATED DRAFT — source has changed" : reviewed.Checked ? "Reviewed by clinician" : "DRAFT — clinician review required";
            return (String.IsNullOrEmpty(generatedFormat) ? Convert.ToString(format.SelectedItem) : generatedFormat) + " · " + state + "\r\n" + (String.IsNullOrWhiteSpace(patient.Text) ? "" : "Reference: " + patient.Text + "\r\n") + "\r\n" + draft.Text;
        }
        private void ExportText() {
            if (draft.TextLength == 0 || busy) return;
            using (var dialog = new SaveFileDialog { Filter = "Text file (*.txt)|*.txt", FileName = "medscribe-note-" + DateTime.Now.ToString("yyyyMMdd-HHmm") + ".txt" }) {
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                try { Store.AtomicWrite(dialog.FileName, ExportNote()); SetStatus("Note exported."); } catch (Exception ex) { SetStatus(ex.Message, true); }
            }
        }
        private Encounter Snapshot() {
            return new Encounter { PatientReference = patient.Text, StartedAt = startedAt, Transcript = transcript.Text, Note = draft.Text, Format = Convert.ToString(format.SelectedItem), Language = Convert.ToString(language.SelectedItem), Mode = Convert.ToString(mode.SelectedItem), Specialty = Convert.ToString(specialty.SelectedItem), NoteNeedsReview = !reviewed.Checked || !noteComplete, NoteOutdated = outdated, NoteSource = generatedSource, NoteComplete = noteComplete, GeneratedFormat = generatedFormat, SpeechLanguage = SpeechLanguages.Code(SelectedSpeechLanguage) };
        }
        private bool SaveEncounter() {
            using (var dialog = new SaveFileDialog { Filter = "Med Scribe encounter (*.medscribe.json)|*.medscribe.json", FileName = "encounter-" + DateTime.Now.ToString("yyyyMMdd-HHmm") + ".medscribe.json" }) {
                if (dialog.ShowDialog(this) != DialogResult.OK) return false;
                try { Store.AtomicWrite(dialog.FileName, Store.Json().Serialize(Snapshot())); changed = false; SetStatus("Encounter saved to your selected file."); return true; }
                catch (Exception ex) { SetStatus(ex.Message, true); return false; }
            }
        }
        private bool CanReplace() {
            if (busy || recorder.Recording) return false;
            if (pending != null) { SetStatus("Retry or discard the unprocessed audio first.", true); return false; }
            if (!changed || (transcript.TextLength == 0 && draft.TextLength == 0 && patient.TextLength == 0)) return true;
            var choice = MessageBox.Show(this, "Save this encounter before continuing? Unsaved text will be cleared.", "Current encounter", MessageBoxButtons.YesNoCancel, MessageBoxIcon.Question);
            return choice == DialogResult.No || (choice == DialogResult.Yes && SaveEncounter());
        }
        private void NewEncounter() {
            if (!CanReplace()) return;
            hydrating = true;
            try { transcript.Clear(); draft.Clear(); patient.Clear(); reviewed.Checked = false; generatedSource = ""; generatedFormat = ""; noteComplete = false; outdated = false; startedAt = DateTimeOffset.Now.ToString("o"); changed = false; }
            finally { hydrating = false; }
            UpdateControls(); SetStatus("New encounter. Hold Right Alt for Thai or Right Ctrl for English.");
        }
        private void OpenEncounter() {
            if (!CanReplace()) return;
            using (var dialog = new OpenFileDialog { Filter = "Med Scribe encounter (*.medscribe.json)|*.medscribe.json" }) {
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                try {
                    if (new FileInfo(dialog.FileName).Length > 3000000) throw new IOException("Encounter file exceeds 3 MB.");
                    var encounter = Store.Json().Deserialize<Encounter>(File.ReadAllText(dialog.FileName, Encoding.UTF8));
                    if (encounter == null || encounter.Version != 1 || !Notes.Formats.Contains(encounter.Format) || !Notes.Languages.Contains(encounter.Language) || !Notes.Modes.Contains(encounter.Mode) || !Vocabulary.Specialties.Contains(encounter.Specialty)) throw new IOException("Unsupported or invalid encounter file.");
                    SpeechLanguage restoredSpeech = SpeechLanguages.Parse(encounter.SpeechLanguage);
                    hydrating = true;
                    transcript.Text = encounter.Transcript ?? ""; draft.Text = encounter.Note ?? ""; patient.Text = encounter.PatientReference ?? "";
                    format.SelectedItem = encounter.Format; language.SelectedItem = encounter.Language; mode.SelectedItem = encounter.Mode; specialty.SelectedItem = encounter.Specialty;
                    speechLanguage.SelectedIndex = restoredSpeech == SpeechLanguage.English ? 1 : 0;
                    startedAt = encounter.StartedAt; generatedSource = encounter.NoteSource ?? "";
                    outdated = encounter.NoteOutdated || generatedSource != transcript.Text; noteComplete = encounter.NoteComplete; generatedFormat = encounter.GeneratedFormat ?? encounter.Format;
                    reviewed.Checked = !encounter.NoteNeedsReview && !outdated && noteComplete; changed = false;
                    SetStatus("Encounter opened. Review the source and note before use.");
                } catch (Exception ex) { SetStatus(ex.Message, true); }
                finally { hydrating = false; UpdateVocabulary(); UpdateControls(); }
            }
        }
        private async Task ImportAudio() {
            if (busy || recorder.Recording || pending != null) return;
            using (var dialog = new OpenFileDialog { Filter = "16 kHz mono PCM16 WAV (*.wav)|*.wav", Title = "Import a 16 kHz mono PCM16 WAV (up to 30 minutes)" }) {
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                try { pending = WaveFile.Read(dialog.FileName); pendingOffset = 0; pendingLanguage = SelectedSpeechLanguage; pendingTerms = pendingLanguage == SpeechLanguage.Thai ? Vocabulary.Select(Convert.ToString(specialty.SelectedItem), personal) : new string[0]; SourceChanged(); }
                catch (Exception ex) { SetStatus(ex.Message, true); return; }
            }
            await TranscribePending();
        }
        private void EditDictionary() {
            using (var dialog = new DictionaryForm(personal)) if (dialog.ShowDialog(this) == DialogResult.OK) personal = dialog.Result;
            UpdateVocabulary();
        }
        private async Task EditSettings() {
            keyboard.Enabled = false;
            using (var dialog = new SettingsForm(preferences, modelStatus.Text)) {
                if (dialog.ShowDialog(this) == DialogResult.OK) { speech.Dispose(); notes.StopServer(); await LoadModels(); }
            }
            UpdateControls();
        }
        private void ShowWindow() { Show(); WindowState = FormWindowState.Normal; Activate(); }
        private void Quit() {
            if (recorder.Recording || busy) { ShowWindow(); SetStatus("Stop recording or cancel the current operation before quitting.", true); return; }
            if (!CanReplace()) return;
            preferences.Specialty = Convert.ToString(specialty.SelectedItem); preferences.CaptureMode = Convert.ToString(mode.SelectedItem); preferences.NoteFormat = Convert.ToString(format.SelectedItem); preferences.NoteLanguage = Convert.ToString(language.SelectedItem);
            preferences.SpeechLanguage = SpeechLanguages.Code(SelectedSpeechLanguage);
            try { Store.Save("preferences.json", preferences); } catch (Exception ex) { SetStatus("Preferences could not be saved: " + ex.Message, true); }
            exiting = true; Close();
        }
        private void SessionChanged(object sender, Microsoft.Win32.SessionSwitchEventArgs e) { if (e.Reason == Microsoft.Win32.SessionSwitchReason.SessionLock) StopForSuspend(); }
        private void PowerChanged(object sender, Microsoft.Win32.PowerModeChangedEventArgs e) { if (e.Mode == Microsoft.Win32.PowerModes.Suspend) StopForSuspend(); }
        private void StopForSuspend() {
            if (!IsDisposed) BeginInvoke(new Action(delegate {
                if (recorder.Recording) { hotkeyRecording = false; pending = recorder.Stop(); pendingOffset = 0; SetStatus("Recording stopped when Windows locked or suspended. Retry audio to transcribe it."); UpdateControls(); }
            }));
        }
        protected override void Dispose(bool disposing) {
            if (disposing) {
                Microsoft.Win32.SystemEvents.SessionSwitch -= SessionChanged; Microsoft.Win32.SystemEvents.PowerModeChanged -= PowerChanged;
                if (timer != null) timer.Dispose(); keyboard.Dispose(); recorder.Dispose(); speech.Dispose(); notes.Dispose(); ClearPending();
                if (tray != null) { tray.Visible = false; tray.Dispose(); }
                recordingIcon.Dispose(); processingIcon.Dispose();
            }
            base.Dispose(disposing);
        }
    }
    internal static class WaveFile {
        internal static byte[] Read(string path) {
            if (new FileInfo(path).Length > 32000L * 1800 + 65536) throw new IOException("Audio must be at most 30 minutes.");
            using (var reader = new BinaryReader(File.OpenRead(path))) {
                if (Encoding.ASCII.GetString(reader.ReadBytes(4)) != "RIFF") throw new IOException("Expected a WAV file.");
                reader.ReadUInt32();
                if (Encoding.ASCII.GetString(reader.ReadBytes(4)) != "WAVE") throw new IOException("Expected a WAV file.");
                bool valid = false; byte[] audio = null;
                while (reader.BaseStream.Position + 8 <= reader.BaseStream.Length) {
                    string tag = Encoding.ASCII.GetString(reader.ReadBytes(4)); uint length = reader.ReadUInt32(); long end = reader.BaseStream.Position + length;
                    if (end > reader.BaseStream.Length) throw new IOException("The WAV file is truncated.");
                    if (tag == "fmt ") {
                        if (length < 16) throw new IOException("Invalid WAV format.");
                        ushort codec = reader.ReadUInt16(), channels = reader.ReadUInt16(); uint rate = reader.ReadUInt32(), bytes = reader.ReadUInt32(); ushort align = reader.ReadUInt16(), bits = reader.ReadUInt16();
                        valid = codec == 1 && channels == 1 && rate == 16000 && bytes == 32000 && align == 2 && bits == 16;
                    } else if (tag == "data") {
                        if (audio != null || length < 1600 || length > 32000 * 1800 || length % 2 != 0) throw new IOException("Invalid audio data length.");
                        audio = reader.ReadBytes((int)length);
                    }
                    reader.BaseStream.Position = end + (length % 2);
                }
                if (!valid || audio == null) throw new IOException("Use uncompressed 16 kHz mono PCM16 WAV audio.");
                return audio;
            }
        }
    }
}
