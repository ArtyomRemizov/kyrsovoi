using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Windows.Forms;
using WinForm = System.Windows.Forms.Form;

namespace remizov_prac
{
    internal static class Ui
    {
        public const string AppName = "Детский гардероб";
        public const string Author = "Ремизов Артем";
        public static readonly Color Ink = Color.FromArgb(26, 48, 62);
        public static readonly Color Muted = Color.FromArgb(78, 99, 110);
        public static readonly Color Paper = Color.FromArgb(241, 246, 248);
        public static readonly Color Line = Color.FromArgb(219, 230, 233);
        public static readonly Color Accent = Color.FromArgb(0, 105, 101);
        public static readonly Color Error = Color.FromArgb(158, 42, 48);
        public static readonly Color Soft = Color.FromArgb(222, 241, 238);
        public static readonly Font Normal = new Font("Segoe UI", 10);
        public static readonly Font Small = new Font("Segoe UI", 9);
        public static readonly Font Title = new Font("Segoe UI", 21, FontStyle.Bold);
        public static readonly Font Strong = new Font("Segoe UI", 10, FontStyle.Bold);
        public static readonly CultureInfo Russian = CultureInfo.GetCultureInfo("ru-RU");

        public static Icon Logo { get; set; }
        public static string Money(long cents) => Store.Rubles(cents).ToString("N2", Russian) + " ₽";
        public static string Money(decimal rubles) => rubles.ToString("N2", Russian) + " ₽";

        public static Label Label(string text, Font font = null, Color? color = null) =>
            new Label { Text = text, AutoSize = true, Font = font ?? Normal, ForeColor = color ?? Ink, Margin = new Padding(0, 6, 8, 4) };

        public static Button Button(string text, Action action, bool primary = false)
        {
            var button = new Button
            {
                Text = text, AutoSize = true, MinimumSize = new Size(0, 35), Padding = new Padding(12, 0, 12, 0),
                FlatStyle = FlatStyle.Flat, Cursor = Cursors.Hand, Font = primary ? Strong : Normal,
                BackColor = primary ? Accent : Color.White, ForeColor = primary ? Color.White : Ink,
                Margin = new Padding(0, 0, 8, 0)
            };
            button.FlatAppearance.BorderColor = primary ? Accent : Line;
            button.FlatAppearance.MouseOverBackColor = primary ? Color.FromArgb(0, 84, 82) : Soft;
            button.FlatAppearance.MouseDownBackColor = primary ? Color.FromArgb(0, 76, 72) : Line;
            button.Click += (_, __) => action();
            return button;
        }

        public static FlowLayoutPanel Flow()
        {
            return new FlowLayoutPanel
            {
                AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, WrapContents = false, Dock = DockStyle.Fill,
                Margin = Padding.Empty
            };
        }

        public static TextBox Text(string initial = "", int max = 100)
        {
            return new TextBox
            {
                Text = initial, MaxLength = max, Width = 235, Font = Normal, ForeColor = Ink, BorderStyle = BorderStyle.FixedSingle
            };
        }

        public static TextBox Name(string initial)
        {
            var input = Text(initial, 90);
            input.KeyPress += (_, e) =>
            {
                if (!char.IsControl(e.KeyChar) && !NameChar(e.KeyChar)) e.Handled = true;
            };
            input.TextChanged += (_, __) =>
            {
                string clean = Store.FormatName(new string(input.Text.Where(NameChar).ToArray()));
                if (clean == input.Text) return;
                int position = input.Text.Take(input.SelectionStart).Count(NameChar);
                input.Text = clean;
                input.SelectionStart = Math.Min(position, clean.Length);
            };
            return input;
        }

        private static bool NameChar(char c) => (c >= 'А' && c <= 'я') || c == 'Ё' || c == 'ё' || c == ' ' || c == '-';

        public static ComboBox Combo(IEnumerable<Choice> choices, int selection = 0)
        {
            var box = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Font = Normal, Width = 180, MaxDropDownItems = 12 };
            foreach (var choice in choices) box.Items.Add(choice);
            Select(box, selection);
            return box;
        }

        public static int Pick(ComboBox combo) => (combo.SelectedItem as Choice)?.Id ?? 0;

        public static void Select(ComboBox combo, int id)
        {
            foreach (Choice choice in combo.Items)
            {
                if (choice.Id != id) continue;
                combo.SelectedItem = choice;
                return;
            }
            if (combo.Items.Count > 0) combo.SelectedIndex = 0;
        }

        public static NumericUpDown Number(decimal value, decimal maximum, decimal minimum = 0, int decimals = 0)
        {
            return new NumericUpDown
            {
                Minimum = minimum, Maximum = maximum, DecimalPlaces = decimals, Value = value,
                Width = 88, ThousandsSeparator = true, TextAlign = HorizontalAlignment.Right
            };
        }

        public static DateTimePicker Calendar(DateTime value)
        {
            return new DateTimePicker
            {
                Format = DateTimePickerFormat.Custom, CustomFormat = "dd.MM.yyyy", Value = value, MinDate = new DateTime(2000, 1, 1),
                MaxDate = DateTime.Today, Width = 115
            };
        }

        public static DataGridView Grid()
        {
            var grid = new DataGridView
            {
                Dock = DockStyle.Fill, BackgroundColor = Color.White, BorderStyle = BorderStyle.None, ReadOnly = true,
                RowHeadersVisible = false, AllowUserToAddRows = false, AllowUserToDeleteRows = false, AllowUserToResizeRows = false,
                MultiSelect = false, SelectionMode = DataGridViewSelectionMode.FullRowSelect, AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill,
                ColumnHeadersBorderStyle = DataGridViewHeaderBorderStyle.None, CellBorderStyle = DataGridViewCellBorderStyle.SingleHorizontal,
                GridColor = Line, EnableHeadersVisualStyles = false, Margin = Padding.Empty
            };
            grid.ColumnHeadersHeight = 38;
            grid.ColumnHeadersDefaultCellStyle.BackColor = Color.FromArgb(229, 239, 242);
            grid.ColumnHeadersDefaultCellStyle.ForeColor = Ink;
            grid.ColumnHeadersDefaultCellStyle.SelectionBackColor = grid.ColumnHeadersDefaultCellStyle.BackColor;
            grid.ColumnHeadersDefaultCellStyle.SelectionForeColor = Ink;
            grid.ColumnHeadersDefaultCellStyle.Font = Strong;
            grid.RowTemplate.Height = 36;
            grid.DefaultCellStyle.ForeColor = Ink;
            grid.DefaultCellStyle.BackColor = Color.White;
            grid.DefaultCellStyle.SelectionBackColor = Soft;
            grid.DefaultCellStyle.SelectionForeColor = Ink;
            grid.DefaultCellStyle.Padding = new Padding(6, 0, 6, 0);
            grid.AlternatingRowsDefaultCellStyle.BackColor = Color.FromArgb(249, 252, 252);
            return grid;
        }

        public static DataGridViewTextBoxColumn Column(string text, int weight, bool sortable = false, bool right = false)
        {
            var column = new DataGridViewTextBoxColumn
            {
                HeaderText = text, FillWeight = weight, SortMode = sortable ? DataGridViewColumnSortMode.Programmatic : DataGridViewColumnSortMode.NotSortable
            };
            if (right) column.DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleRight;
            return column;
        }

        public static bool Confirm(IWin32Window owner, string message) =>
            MessageBox.Show(owner, message, AppName, MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) == DialogResult.Yes;

        public static void ErrorBox(IWin32Window owner, Exception error) =>
            MessageBox.Show(owner, error.Message, AppName, MessageBoxButtons.OK, MessageBoxIcon.Warning);
    }

    internal sealed class Choice
    {
        public int Id { get; }
        public string Name { get; }
        public Choice(int id, string name) { Id = id; Name = name; }
        public override string ToString() => Name;
        public static IEnumerable<Choice> Rows(IEnumerable<Row> rows) => rows.Select(row => new Choice(row.Number("id"), row.Text("name")));
    }

    internal class Editor : WinForm
    {
        private readonly TableLayoutPanel fields;
        private readonly Label error;
        protected Button SaveButton { get; }

        public Editor(string caption, string action, Action save = null, int width = 540)
        {
            Text = caption;
            Icon = Ui.Logo;
            Font = Ui.Normal;
            StartPosition = FormStartPosition.CenterParent;
            FormBorderStyle = FormBorderStyle.Sizable;
            MaximizeBox = false;
            MinimizeBox = false;
            BackColor = Ui.Paper;
            Padding = new Padding(20);
            ClientSize = new Size(width, 420);
            MinimumSize = new Size(width, 300);

            var host = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 4, Margin = Padding.Empty };
            host.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            host.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            host.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            host.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            Controls.Add(host);
            host.Controls.Add(Ui.Label(caption, Ui.Title), 0, 0);
            fields = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, AutoScroll = true, Padding = new Padding(0, 12, 0, 0) };
            fields.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            fields.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            host.Controls.Add(fields, 0, 1);

            error = Ui.Label("", Ui.Small, Ui.Error);
            error.Dock = DockStyle.Fill;
            error.Margin = new Padding(0, 6, 0, 8);
            host.Controls.Add(error, 0, 2);
            var actions = Ui.Flow();
            actions.FlowDirection = FlowDirection.RightToLeft;
            host.Controls.Add(actions, 0, 3);

            var close = Ui.Button(save == null ? "Закрыть" : "Отмена", Close);
            close.DialogResult = DialogResult.Cancel;
            CancelButton = close;
            if (save != null)
            {
                SaveButton = Ui.Button(action, () =>
                {
                    try { save(); DialogResult = DialogResult.OK; }
                    catch (Exception ex) { SetError(ex.Message); }
                }, true);
                actions.Controls.Add(SaveButton);
                AcceptButton = SaveButton;
            }
            actions.Controls.Add(close);
            SizeChanged += (_, __) => error.MaximumSize = new Size(Math.Max(180, ClientSize.Width - 50), 0);
        }

        public void SetError(string message)
        {
            error.MaximumSize = new Size(Math.Max(180, ClientSize.Width - 50), 0);
            error.Text = message;
        }

        public void Add(string label, Control field)
        {
            int row = fields.RowCount++;
            fields.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            fields.Controls.Add(Ui.Label(label), 0, row);
            field.AccessibleName = label;
            field.Dock = DockStyle.Fill;
            field.Margin = new Padding(8, 2, 0, 7);
            fields.Controls.Add(field, 1, row);
        }

        public void AddWide(Control field, bool grow = false)
        {
            int row = fields.RowCount++;
            fields.RowStyles.Add(new RowStyle(grow ? SizeType.Percent : SizeType.AutoSize, grow ? 100 : 0));
            field.Dock = DockStyle.Fill;
            fields.Controls.Add(field, 0, row);
            fields.SetColumnSpan(field, 2);
        }
    }
}
