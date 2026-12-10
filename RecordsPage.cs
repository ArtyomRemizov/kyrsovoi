using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace remizov_prac
{
    internal sealed class Column
    {
        public string Title { get; }
        public int Width { get; }
        public Func<Row, object> Value { get; }
        public Func<Row, object> SortKey { get; }
        public bool Right { get; }

        public Column(string title, int width, Func<Row, object> value, Func<Row, object> sortKey = null, bool right = false)
        {
            Title = title;
            Width = width;
            Value = value;
            SortKey = sortKey ?? value;
            Right = right;
        }
    }

    internal sealed class RecordsPage : UserControl
    {
        private const int PageSize = 10;
        private readonly Func<List<Row>> load;
        private readonly Func<Row, string> searchable;
        private readonly Func<Row, int> filterKey;
        private readonly IEnumerable<Choice> filters;
        private readonly Column[] columns;
        private readonly TableLayoutPanel layout;
        private readonly FlowLayoutPanel commands = Ui.Flow();
        private readonly FlowLayoutPanel filterBar = Ui.Flow();
        private readonly FlowLayoutPanel pager = Ui.Flow();
        private readonly Label count = Ui.Label("", Ui.Small, Ui.Muted);
        private readonly Label pageCount = Ui.Label("", Ui.Small, Ui.Muted);
        private readonly Label empty = Ui.Label("Записей нет", Ui.Strong, Ui.Muted);
        private readonly DataGridView grid = Ui.Grid();
        private readonly TextBox search = Ui.Text();
        private readonly NumericUpDown page = Ui.Number(1, 1, 1);
        private readonly Button previous;
        private readonly Button next;
        private readonly bool paging;
        private ComboBox filter;
        private List<Row> source = new List<Row>();
        private bool updating;
        private int sortColumn;
        private bool descending;

        public Row Current => grid.CurrentRow?.Tag as Row;
        public Action OpenSelected { get; set; }
        public Action<DataGridViewRow, Row> StyleRow { get; set; }

        public RecordsPage(string title, Func<List<Row>> load, Func<Row, string> searchable, Column[] columns,
            string filterLabel = "", IEnumerable<Choice> filters = null, Func<Row, int> filterKey = null, bool paging = false, bool descending = false)
        {
            this.load = load;
            this.searchable = searchable;
            this.columns = columns;
            this.filterKey = filterKey;
            this.filters = filters;
            this.paging = paging;
            this.descending = descending;
            Dock = DockStyle.Fill;
            Font = Ui.Normal;
            BackColor = Ui.Paper;
            Padding = new Padding(24, 14, 24, 12);
            layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 6, Margin = Padding.Empty };
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            Controls.Add(layout);

            var header = Ui.Label(title, Ui.Title);
            header.Margin = new Padding(0, 4, 0, 16);
            layout.Controls.Add(header, 0, 0);
            commands.Margin = new Padding(0, 0, 0, 12);
            layout.Controls.Add(commands, 0, 1);

            filterBar.Margin = new Padding(0, 0, 0, 10);
            filterBar.Controls.Add(Ui.Label("Поиск", Ui.Small, Ui.Muted));
            search.Width = 210;
            search.AccessibleName = "Поиск";
            search.Margin = new Padding(0, 3, 14, 0);
            filterBar.Controls.Add(search);
            search.TextChanged += (_, __) => FilterChanged();
            if (filters != null)
            {
                filterBar.Controls.Add(Ui.Label(filterLabel, Ui.Small, Ui.Muted));
                filter = Ui.Combo(new[] { new Choice(0, "Все") });
                filter.Width = 167;
                filter.Margin = new Padding(0, 2, 10, 0);
                filter.AccessibleName = filterLabel;
                filterBar.Controls.Add(filter);
                filter.SelectedIndexChanged += (_, __) => FilterChanged();
            }
            filterBar.Controls.Add(Ui.Button("Сбросить", () =>
            {
                updating = true;
                search.Clear();
                if (filter != null) filter.SelectedIndex = 0;
                updating = false;
                FilterChanged();
            }));
            layout.Controls.Add(filterBar, 0, 2);
            empty.Margin = new Padding(0, 5, 0, 9);
            layout.Controls.Add(empty, 0, 3);

            foreach (var column in columns) grid.Columns.Add(Ui.Column(column.Title, column.Width, true, column.Right));
            grid.ColumnHeaderMouseClick += (_, e) => Sort(e.ColumnIndex);
            grid.CellDoubleClick += (_, e) => { if (e.RowIndex >= 0) OpenSelected?.Invoke(); };
            grid.KeyDown += (_, e) =>
            {
                if (e.KeyCode == Keys.Enter && grid.CurrentRow != null && OpenSelected != null)
                {
                    e.Handled = true;
                    OpenSelected();
                }
            };
            layout.Controls.Add(grid, 0, 4);

            var footer = new TableLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, ColumnCount = 2, Margin = new Padding(0, 10, 0, 0) };
            footer.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            footer.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            footer.Controls.Add(count, 0, 0);
            footer.Controls.Add(pager, 1, 0);
            layout.Controls.Add(footer, 0, 5);
            page.Width = 62;
            page.AccessibleName = "Номер страницы";
            page.Margin = new Padding(0, 3, 6, 0);
            page.ValueChanged += (_, __) => { if (!updating) Render(false); };
            previous = Ui.Button("Назад", () => page.Value--);
            next = Ui.Button("Далее", () => page.Value++);
            pager.Controls.Add(previous);
            pager.Controls.Add(Ui.Label("Страница", Ui.Small, Ui.Muted));
            pager.Controls.Add(page);
            pager.Controls.Add(pageCount);
            pager.Controls.Add(next);
            pager.Visible = paging;
            if (paging) Resize += (_, __) =>
            {
                double scale = Math.Max(0.9, Math.Min(1.35, Height / 660d));
                grid.ColumnHeadersHeight = (int)Math.Round(38 * scale);
                grid.RowTemplate.Height = (int)Math.Round(36 * scale);
                foreach (DataGridViewRow row in grid.Rows) row.Height = grid.RowTemplate.Height;
            };
        }

        public void AddAction(string label, Action action, bool primary = false)
        {
            commands.Controls.Add(Ui.Button(label, () =>
            {
                try { action(); }
                catch (Exception ex) { Ui.ErrorBox(this, ex); }
            }, primary));
        }

        public void RequireSelection(Action<Row> action)
        {
            try
            {
                if (Current == null) throw new InvalidOperationException("Выберите запись в таблице.");
                action(Current);
            }
            catch (Exception ex) { Ui.ErrorBox(this, ex); }
        }

        public void Reload()
        {
            source = load();
            if (filter != null)
            {
                int selected = Ui.Pick(filter);
                updating = true;
                filter.Items.Clear();
                filter.Items.Add(new Choice(0, "Все"));
                foreach (var option in filters) filter.Items.Add(option);
                Ui.Select(filter, selected);
                updating = false;
            }
            Render(false);
        }

        private void FilterChanged() { if (!updating) Render(true); }

        private void Sort(int index)
        {
            if (sortColumn == index) descending = !descending;
            else { sortColumn = index; descending = false; }
            Render(true);
        }

        private void Render(bool firstPage)
        {
            int oldId = Current?.Number("id") ?? 0;
            string term = Store.Key(search.Text);
            int selectedFilter = filter == null ? 0 : Ui.Pick(filter);
            var filtered = source.Where(row =>
                (selectedFilter == 0 || filterKey(row) == selectedFilter) &&
                (term.Length == 0 || Store.Key(searchable(row)).Contains(term)));
            var order = columns[sortColumn].SortKey;
            var rows = (descending ? filtered.OrderByDescending(order, ValueComparer.Instance) : filtered.OrderBy(order, ValueComparer.Instance)).ToList();
            int pages = paging ? Math.Max(1, (rows.Count + PageSize - 1) / PageSize) : 1;
            updating = true;
            page.Maximum = pages;
            page.Value = firstPage ? 1 : Math.Min(page.Value, pages);
            updating = false;
            previous.Enabled = page.Value > 1;
            next.Enabled = page.Value < pages;
            pageCount.Text = "из " + pages;
            count.Text = "Записей: " + rows.Count + " из " + source.Count;
            empty.Visible = rows.Count == 0;
            empty.Text = source.Count == 0 ? "Записей пока нет." : "По заданным условиям записей нет. Измените поиск или фильтр.";
            grid.Rows.Clear();
            foreach (Row row in paging ? rows.Skip(((int)page.Value - 1) * PageSize).Take(PageSize) : rows.AsEnumerable())
            {
                int index = grid.Rows.Add(columns.Select(column => column.Value(row)).ToArray());
                var displayed = grid.Rows[index];
                displayed.Tag = row;
                StyleRow?.Invoke(displayed, row);
                if (row.Number("id") == oldId) grid.CurrentCell = displayed.Cells[0];
            }
            for (int i = 0; i < columns.Length; i++)
                grid.Columns[i].HeaderCell.SortGlyphDirection = i != sortColumn ? SortOrder.None : descending ? SortOrder.Descending : SortOrder.Ascending;
        }

        private sealed class ValueComparer : IComparer<object>
        {
            public static readonly ValueComparer Instance = new ValueComparer();
            public int Compare(object x, object y)
            {
                if (x is string first && y is string second)
                    return Ui.Russian.CompareInfo.Compare(first, second, System.Globalization.CompareOptions.IgnoreCase);
                return System.Collections.Comparer.Default.Compare(x, y);
            }
        }
    }
}

