using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows.Forms;

namespace MedScribe {
    internal sealed class DictionaryForm : Form {
        private readonly List<PersonalTerm> terms;
        private readonly DataGridView grid;
        private readonly TextBox entry;
        private readonly ComboBox specialty;
        internal List<PersonalTerm> Result { get; private set; }
        internal DictionaryForm(List<PersonalTerm> original) {
            Text = "Personal medical dictionary · Med Scribe"; Size = new Size(800, 650); MinimumSize = new Size(680, 540);
            StartPosition = FormStartPosition.CenterParent; Font = new Font("Segoe UI", 10); BackColor = Theme.Background;
            terms = original.Select(t => new PersonalTerm { Term = t.Term, Specialty = t.Specialty, Enabled = t.Enabled }).ToList();
            var root = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(24), RowCount = 6, ColumnCount = 1 };
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 42)); root.RowStyles.Add(new RowStyle(SizeType.Absolute, 66));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 45)); root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 48)); root.RowStyles.Add(new RowStyle(SizeType.Absolute, 46));
            Controls.Add(root);
            root.Controls.Add(Theme.Label("Words you use. Spelled your way.", 19, Theme.Ink), 0, 0);
            var hint = Theme.Label("Add preferred spellings for medical terms, names, and abbreviations.\nEnabled personal terms are prioritized within the 50-term speech context. These are spelling hints, not text replacements.", 10, Theme.Muted);
            hint.AutoSize = false; hint.Dock = DockStyle.Fill; root.Controls.Add(hint, 0, 1);
            var input = new FlowLayoutPanel { Dock = DockStyle.Fill, WrapContents = false };
            entry = new TextBox { Width = 280, MaxLength = 100, AccessibleName = "Preferred spelling", Margin = new Padding(0, 4, 8, 0) };
            specialty = Theme.Combo(new[] { "All specialties" }.Concat(Vocabulary.Specialties).ToArray(), "All specialties"); specialty.Width = 190;
            var add = Theme.Button("Add term", true); add.Click += delegate { AddEntry(); };
            input.Controls.AddRange(new Control[] { entry, specialty, add }); root.Controls.Add(input, 0, 2);
            grid = new DataGridView { Dock = DockStyle.Fill, BackgroundColor = Color.White, BorderStyle = BorderStyle.None, AllowUserToAddRows = false, AllowUserToDeleteRows = false, RowHeadersVisible = false, AutoGenerateColumns = false, SelectionMode = DataGridViewSelectionMode.FullRowSelect, MultiSelect = true, AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill, AccessibleName = "Personal terms" };
            grid.Columns.Add(new DataGridViewCheckBoxColumn { HeaderText = "Use", Width = 55, FillWeight = 15 });
            grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Preferred spelling", ReadOnly = true, FillWeight = 55 });
            grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Specialty", ReadOnly = true, FillWeight = 40 });
            grid.RowTemplate.Height = 30; root.Controls.Add(grid, 0, 3);
            var tools = new FlowLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(0, 6, 0, 0) };
            var remove = Theme.Button("Remove selected", false); remove.Click += delegate {
                foreach (DataGridViewRow row in grid.SelectedRows.Cast<DataGridViewRow>().OrderByDescending(r => r.Index).ToArray()) { terms.RemoveAt(row.Index); grid.Rows.RemoveAt(row.Index); }
            };
            var import = Theme.Button("Import .txt", false); import.Click += delegate { Import(); };
            var export = Theme.Button("Export .txt", false); export.Click += delegate { Export(); };
            tools.Controls.AddRange(new Control[] { remove, import, export }); root.Controls.Add(tools, 0, 4);
            var footer = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.RightToLeft, Padding = new Padding(0, 8, 0, 0) };
            var save = Theme.Button("Save dictionary", true); save.Click += delegate {
                grid.EndEdit();
                for (int i = 0; i < terms.Count; i++) terms[i].Enabled = Convert.ToBoolean(grid.Rows[i].Cells[0].Value);
                try { Store.Save("dictionary.json", terms); Result = terms; DialogResult = DialogResult.OK; Close(); }
                catch (Exception ex) { MessageBox.Show(this, ex.Message, "Could not save dictionary"); }
            };
            var cancel = Theme.Button("Cancel", false); cancel.DialogResult = DialogResult.Cancel;
            footer.Controls.AddRange(new Control[] { save, cancel }); root.Controls.Add(footer, 0, 5);
            foreach (var term in terms) grid.Rows.Add(term.Enabled, term.Term, term.Specialty);
            CancelButton = cancel;
        }
        private void AddEntry() {
            try {
                string text = Vocabulary.Clean(entry.Text);
                if (text.Length == 0) return;
                string category = Convert.ToString(specialty.SelectedItem);
                if (terms.Any(t => t.Term.Equals(text, StringComparison.OrdinalIgnoreCase) && t.Specialty == category)) return;
                if (terms.Count >= 1000) throw new InvalidDataException("The personal dictionary supports up to 1,000 entries.");
                terms.Add(new PersonalTerm { Term = text, Specialty = category, Enabled = true });
                grid.Rows.Add(true, text, category); entry.Clear(); entry.Focus();
            } catch (Exception ex) { MessageBox.Show(this, ex.Message, "Dictionary"); }
        }
        private void Import() {
            using (var dialog = new OpenFileDialog { Filter = "Vocabulary text (*.txt)|*.txt", Title = "One preferred spelling per line (UTF-8)" }) {
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                try {
                    if (new FileInfo(dialog.FileName).Length > 200000) throw new InvalidDataException("Dictionary files must be under 200 KB.");
                    var imported = File.ReadAllLines(dialog.FileName, Encoding.UTF8).Where(l => !String.IsNullOrWhiteSpace(l)).Select(Vocabulary.Clean).ToArray();
                    if (terms.Count + imported.Length > 1000) throw new InvalidDataException("Import would exceed 1,000 entries.");
                    foreach (string term in imported) { entry.Text = term; AddEntry(); }
                } catch (Exception ex) { MessageBox.Show(this, ex.Message, "Could not import dictionary"); }
            }
        }
        private void Export() {
            using (var dialog = new SaveFileDialog { Filter = "Vocabulary text (*.txt)|*.txt", FileName = "medscribe-dictionary.txt" }) {
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                try { Store.AtomicWrite(dialog.FileName, String.Join(Environment.NewLine, terms.Select(t => t.Term))); }
                catch (Exception ex) { MessageBox.Show(this, ex.Message, "Could not export dictionary"); }
            }
        }
    }
}
