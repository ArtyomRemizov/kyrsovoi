using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Windows.Forms;
using WinForm = System.Windows.Forms.Form;

namespace remizov_prac
{
    internal sealed class Desk : WinForm, IMessageFilter
    {
        private readonly Store store;
        private readonly Account account;
        private readonly FlowLayoutPanel navigation;
        private readonly Panel content;
        private readonly Label status;
        private readonly TableLayoutPanel frame;
        private readonly Dictionary<string, Button> navigationButtons = new Dictionary<string, Button>();
        private readonly Stopwatch inactivity = Stopwatch.StartNew();
        private readonly Timer timer = new Timer { Interval = 1000 };
        private DateTime backupDate = DateTime.MinValue;
        private DateTime nextBackupCheck = DateTime.Now.AddMinutes(1);
        private bool closing;
        public string LoginNotice { get; private set; }

        public Desk(Store store, Account account)
        {
            this.store = store;
            this.account = account;
            Text = Ui.AppName + " — " + Store.RoleName(account.Role);
            Icon = Ui.Logo;
            Font = Ui.Normal;
            AutoScaleMode = AutoScaleMode.Font;
            StartPosition = FormStartPosition.CenterScreen;
            Rectangle workArea = Screen.PrimaryScreen.WorkingArea;
            ClientSize = new Size(Math.Min(1140, workArea.Width - 24), Math.Min(710, workArea.Height - 44));
            MinimumSize = new Size(920, 590);
            BackColor = Ui.Paper;

            frame = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 3, Margin = Padding.Empty };
            frame.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 194));
            frame.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            frame.RowStyles.Add(new RowStyle(SizeType.Absolute, 65));
            frame.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            frame.RowStyles.Add(new RowStyle(SizeType.Absolute, 28));
            Controls.Add(frame);
            Resize += (_, __) =>
            {
                double scale = Math.Max(0.9, Math.Min(1.25, ClientSize.Width / 1100d));
                frame.ColumnStyles[0].Width = (float)Math.Round(194 * scale);
                frame.RowStyles[0].Height = (float)Math.Round(65 * scale);
                foreach (Button button in navigationButtons.Values) button.Width = (int)frame.ColumnStyles[0].Width - 24;
            };

            var top = new TableLayoutPanel { BackColor = Color.White, Dock = DockStyle.Fill, Margin = Padding.Empty, ColumnCount = 2, Padding = new Padding(17, 7, 18, 3) };
            top.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 58));
            top.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 42));
            var brand = Ui.Flow();
            var badge = new PictureBox { Size = new Size(44, 44), Image = Ui.Logo?.ToBitmap(), SizeMode = PictureBoxSizeMode.Zoom, Margin = new Padding(0, 0, 9, 0) };
            brand.Controls.Add(badge);
            brand.Controls.Add(Ui.Label(Ui.AppName, Ui.Title));
            top.Controls.Add(brand, 0, 0);
            var identity = new Label
            {
                Text = account.Name + Environment.NewLine + Store.RoleName(account.Role), Dock = DockStyle.Fill,
                Font = Ui.Normal, ForeColor = Ui.Muted, TextAlign = ContentAlignment.MiddleRight, AutoEllipsis = true
            };
            top.Controls.Add(identity, 1, 0);
            frame.Controls.Add(top, 0, 0);
            frame.SetColumnSpan(top, 2);

            navigation = Ui.Flow();
            navigation.AutoSize = false;
            navigation.FlowDirection = FlowDirection.TopDown;
            navigation.Padding = new Padding(11, 16, 11, 8);
            navigation.BackColor = Color.FromArgb(20, 54, 67);
            navigation.Margin = Padding.Empty;
            frame.Controls.Add(navigation, 0, 1);

            content = new Panel { Dock = DockStyle.Fill, Margin = Padding.Empty };
            frame.Controls.Add(content, 1, 1);
            status = new Label
            {
                Dock = DockStyle.Fill, BackColor = Color.White, ForeColor = Ui.Muted, Font = Ui.Small,
                TextAlign = ContentAlignment.MiddleLeft, Padding = new Padding(14, 0, 0, 0), Margin = Padding.Empty,
                Text = "Автор  ·  " + Ui.Author
            };
            frame.Controls.Add(status, 0, 2);
            frame.SetColumnSpan(status, 2);

            switch (account.Role)
            {
                case Role.Administrator:
                    AddPage("Пользователи", UsersPage);
                    AddPage("Категории", CategoriesPage);
                    AddPage("Справочники", DirectoryPage);
                    AddPage("Товары", ProductsPage);
                    AddPage("Импорт и копии", ToolsPage);
                    break;
                case Role.Inventory:
                    AddPage("Товары", ProductsPage);
                    AddPage("Учёт заказов", OrdersPage);
                    AddPage("Отчёты", ReportsPage);
                    break;
                case Role.Seller:
                    AddPage("Учёт заказов", OrdersPage);
                    AddPage("Товары", ProductsPage);
                    AddPage("Клиенты", ClientsPage);
                    AddPage("Отчёты", ReportsPage);
                    break;
            }
            var separator = new Panel { Height = 1, Width = 145, BackColor = Color.FromArgb(62, 94, 103), Margin = new Padding(4, 17, 0, 13) };
            navigation.Controls.Add(separator);
            AddNavigation("Сменить аккаунт", () =>
            {
                if (Ui.Confirm(this, "Выйти из этой учётной записи?")) End(DialogResult.Retry);
            });
            AddNavigation("Выход", () =>
            {
                if (Ui.Confirm(this, "Завершить работу с приложением?")) End(DialogResult.OK);
            });

            Shown += (_, __) =>
            {
                string start = account.Role == Role.Administrator ? "Пользователи" : account.Role == Role.Inventory ? "Товары" : "Учёт заказов";
                navigationButtons[start].PerformClick();
                inactivity.Restart();
                timer.Start();
            };
            FormClosing += (_, e) =>
            {
                if (e.CloseReason != CloseReason.UserClosing || closing) return;
                e.Cancel = true;
                status.Text = "Для завершения работы выберите «Выход» в меню.";
            };
            timer.Tick += (_, __) => CheckActivity();
            Application.AddMessageFilter(this);
            Disposed += (_, __) =>
            {
                Application.RemoveMessageFilter(this);
                timer.Dispose();
                badge.Image?.Dispose();
            };
        }

        public bool PreFilterMessage(ref Message message)
        {
            if ((message.Msg >= 0x100 && message.Msg <= 0x109) || (message.Msg >= 0x200 && message.Msg <= 0x20E))
                inactivity.Restart();
            return false;
        }

        private void CheckActivity()
        {
            if (inactivity.Elapsed >= TimeSpan.FromMinutes(5))
            {
                LoginNotice = "Сеанс завершён после 5 минут бездействия. Войдите снова.";
                foreach (WinForm child in Application.OpenForms.Cast<WinForm>().Where(form => form != this).ToArray())
                    if (child is Editor) child.Close();
                End(DialogResult.Retry);
                return;
            }
            DateTime now = DateTime.Now;
            if (backupDate == now.Date || now < nextBackupCheck) return;
            nextBackupCheck = now.AddMinutes(1);
            try { store.BackupDaily(); backupDate = now.Date; }
            catch (Exception ex) { status.Text = "Резервная копия: " + ex.Message; }
        }

        private void End(DialogResult result)
        {
            closing = true;
            timer.Stop();
            DialogResult = result;
        }

        private void AddPage(string label, Func<Control> page) => AddNavigation(label, () =>
        {
            try
            {
                Control next = page();
                foreach (Control previous in content.Controls.Cast<Control>().ToArray()) previous.Dispose();
                next.Dock = DockStyle.Fill;
                content.Controls.Add(next);
                foreach (var item in navigationButtons)
                    item.Value.BackColor = item.Key == label ? Ui.Accent : navigation.BackColor;
                status.Text = "Автор  ·  " + Ui.Author;
            }
            catch (Exception ex) { Ui.ErrorBox(this, ex); }
        });

        private void AddNavigation(string label, Action click)
        {
            var button = Ui.Button(label, click);
            button.AutoSize = false;
            button.Width = (int)frame.ColumnStyles[0].Width - 24;
            button.Height = 40;
            button.TextAlign = ContentAlignment.MiddleLeft;
            button.Padding = new Padding(7, 0, 0, 0);
            button.Margin = new Padding(0, 0, 0, 3);
            button.BackColor = navigation.BackColor;
            button.ForeColor = Color.White;
            button.FlatAppearance.BorderSize = 0;
            button.FlatAppearance.MouseOverBackColor = Color.FromArgb(39, 78, 89);
            navigation.Controls.Add(button);
            navigationButtons.Add(label, button);
        }

        private Control UsersPage()
        {
            var page = new RecordsPage("Пользователи", () => store.Users(account), row => row.Text("name") + " " + row.Text("login"),
                new[] { Plain("ФИО", "name", 46), new Column("Роль", 32, row => Store.RoleName((Role)row.Number("role"))), Plain("Логин", "login", 22) },
                "Роль", Store.RoleNames.Select((label, index) => new Choice(index + 1, label)), row => row.Number("role"));
            page.AddAction("Добавить", () => { if (Editors.User(this, store, account, null)) page.Reload(); }, true);
            page.OpenSelected = () => page.RequireSelection(row => { if (Editors.User(this, store, account, row)) page.Reload(); });
            page.AddAction("Редактировать", page.OpenSelected);
            page.AddAction("Удалить", () => page.RequireSelection(row =>
            {
                if (!Ui.Confirm(this, "Удалить пользователя «" + row.Text("name") + "»?")) return;
                store.DeleteUser(account, row.Number("id"));
                page.Reload();
            }));
            page.Reload();
            return page;
        }

        private Control CategoriesPage()
        {
            var page = new RecordsPage("Категории", store.Categories, row => row.Text("name"), new[] { Plain("Название", "name", 100) });
            page.AddAction("Добавить", () => { if (Editors.Category(this, store, account, null)) page.Reload(); }, true);
            page.OpenSelected = () => page.RequireSelection(row => { if (Editors.Category(this, store, account, row)) page.Reload(); });
            page.AddAction("Редактировать", page.OpenSelected);
            page.AddAction("Удалить", () => page.RequireSelection(row =>
            {
                if (!Ui.Confirm(this, "Удалить категорию «" + row.Text("name") + "»?")) return;
                store.DeleteCategory(account, row.Number("id"));
                page.Reload();
            }));
            page.Reload();
            return page;
        }

        private Control ProductsPage()
        {
            bool manage = account.Role != Role.Seller;
            var page = new RecordsPage("Товары", store.Products, row => row.Text("sku") + " " + row.Text("name") + " " + row.Text("size_label") + " " + row.Text("description"),
                new[] { Plain("Артикул", "sku", 13), Plain("Наименование", "name", 33), Plain("Категория", "category", 23), new Column("Размер", 10, row => row.Text("size_label"), row => int.TryParse(row.Text("size_label"), out int size) ? size : int.MaxValue),
                    new Column("Остаток", 11, row => row.Number("stock"), right: true), Price("Цена", "price", 14) },
                "Категория", Choice.Rows(store.Categories()), row => row.Number("category_id"));

            page.OpenSelected = () => page.RequireSelection(row => { if (Editors.Product(this, store, account, row, !manage)) page.Reload(); });
            if (manage)
            {
                page.AddAction("Добавить", () => { if (Editors.Product(this, store, account, null, false)) page.Reload(); }, true);
                page.AddAction("Редактировать", page.OpenSelected);
                page.AddAction("Удалить", () => page.RequireSelection(row =>
                {
                    if (!Ui.Confirm(this, "Удалить товар «" + row.Text("name") + "»?")) return;
                    store.DeleteProduct(account, row.Number("id"));
                    page.Reload();
                }));
            }
            else page.AddAction("Открыть карточку", page.OpenSelected, true);
            page.StyleRow = (view, row) =>
            {
                int stock = row.Number("stock");
                if (stock <= 3)
                {
                    view.Cells[4].Style.BackColor = stock == 0 ? Color.FromArgb(254, 226, 226) : Color.FromArgb(255, 242, 208);
                    view.Cells[4].Style.ForeColor = stock == 0 ? Ui.Error : Color.FromArgb(116, 71, 0);
                }
            };
            page.Reload();
            return page;
        }

        private Control ClientsPage()
        {
            var page = new RecordsPage("Клиенты", () => store.Clients(account), row => row.Text("name") + " " + Store.MaskPhone(row.Text("phone")),
                new[] { Plain("ФИО", "name", 70), new Column("Телефон", 30, row => Store.MaskPhone(row.Text("phone"))) });
            page.AddAction("Добавить", () => { if (Editors.Client(this, store, account, null)) page.Reload(); }, true);
            page.OpenSelected = () => page.RequireSelection(row => { if (Editors.Client(this, store, account, row)) page.Reload(); });
            page.AddAction("Редактировать", page.OpenSelected);
            page.AddAction("Удалить", () => page.RequireSelection(row =>
            {
                if (!Ui.Confirm(this, "Удалить клиента «" + row.Text("name") + "»?")) return;
                store.DeleteClient(account, row.Number("id"));
                page.Reload();
            }));
            page.Reload();
            return page;
        }

        private Control OrdersPage()
        {
            var page = new RecordsPage("Учёт заказов", () => store.Orders(account),
                row => row.Number("id") + " " + row.Text("client") + " " + Store.Date(row.Text("order_date")) + " " + row.Text("seller"),
                new[] { new Column("№", 8, row => row.Number("id")), new Column("Дата", 16, row => Store.Date(row.Text("order_date")), row => row.Text("order_date")),
                    Plain("Клиент", "client", 33), new Column("Статус", 20, row => Store.StatusName(row.Number("status"))),
                    new Column("Позиций", 12, row => row.Number("items"), right: true), Price("Итого", "total", 18) },
                "Статус", Store.StatusNames.Select((label, index) => new Choice(index + 1, label)), row => row.Number("status"), true, true);
            page.OpenSelected = () => page.RequireSelection(row => { if (Editors.Order(this, store, account, row)) page.Reload(); });
            if (account.Role == Role.Seller)
            {
                page.AddAction("Новый заказ", () =>
                {
                    int order = Editors.NewOrder(this, store, account);
                    if (order == 0) return;
                    page.Reload();
                    status.Text = "Оформлен заказ № " + order;
                }, true);
            }
            page.AddAction("Открыть заказ", page.OpenSelected, account.Role != Role.Seller);
            page.AddAction("Обновить", page.Reload);
            page.StyleRow = (view, row) =>
            {
                var cell = view.Cells[3].Style;
                switch ((OrderStatus)row.Number("status"))
                {
                    case OrderStatus.New: cell.BackColor = Color.FromArgb(226, 239, 251); cell.ForeColor = Color.FromArgb(28, 73, 110); break;
                    case OrderStatus.Paid:
                    case OrderStatus.Issued: cell.BackColor = Ui.Soft; cell.ForeColor = Color.FromArgb(3, 87, 72); break;
                    case OrderStatus.Cancelled: cell.BackColor = Color.FromArgb(250, 229, 228); cell.ForeColor = Ui.Error; break;
                }
            };
            page.Reload();
            return page;
        }

        private Control DirectoryPage()
        {
            var panel = StandardPage("Справочники");
            panel.Controls.Add(Ui.Label("Роли пользователей", Ui.Strong), 0, panel.RowCount++);
            var roles = Ui.Label("Администратор — пользователи, категории, товары и резервные копии." + Environment.NewLine +
                "Товаровед — каталог, остатки, просмотр заказов и отчёты." + Environment.NewLine +
                "Продавец — клиенты, оформление и обработка заказов, отчёты.", Ui.Normal, Ui.Muted);
            roles.Margin = new Padding(0, 3, 0, 18);
            panel.Controls.Add(roles, 0, panel.RowCount++);
            panel.Controls.Add(Ui.Label("Статусы заказов", Ui.Strong), 0, panel.RowCount++);
            panel.Controls.Add(Ui.Label("Новый → Оплачен → Выдан" + Environment.NewLine +
                "Отмена нового или оплаченного заказа возвращает товар на склад.", Ui.Normal, Ui.Muted), 0, panel.RowCount++);
            return panel;
        }

        private Control ToolsPage()
        {
            var panel = StandardPage("Импорт и резервные копии");
            panel.Controls.Add(Ui.Label("Обмен данными CSV", Ui.Strong), 0, panel.RowCount++);
            var commands = Ui.Flow();
            var table = Ui.Combo(new[] { new Choice(1, "Товары"), new Choice(2, "Категории") });
            table.AccessibleName = "Таблица";
            commands.Controls.Add(table);
            commands.Controls.Add(Ui.Button("Экспорт CSV", () => Try(() =>
            {
                bool products = Ui.Pick(table) == 1;
                using (var file = SaveFile("Таблица CSV (*.csv)|*.csv", products ? "Товары.csv" : "Категории.csv"))
                {
                    if (file.ShowDialog(this) != DialogResult.OK) return;
                    if (products)
                        Csv.Write(file.FileName, Csv.ProductHeader, store.Products().Select(row => new[]
                        {
                            row.Text("sku"), row.Text("name"), row.Text("category"), row.Text("size_label"), row.Text("description"), row.Number("stock").ToString(CultureInfo.InvariantCulture),
                            Store.Rubles(row.Number("price")).ToString("F2", Ui.Russian)
                        }));
                    else Csv.Write(file.FileName, Csv.CategoryHeader, store.Categories().Select(row => new[] { row.Text("name") }));
                    status.Text = "Экспорт CSV завершён.";
                }
            })));
            commands.Controls.Add(Ui.Button("Импорт CSV", () => Try(() =>
            {
                bool products = Ui.Pick(table) == 1;
                using (var file = new OpenFileDialog { Filter = "Таблица CSV (*.csv)|*.csv" })
                {
                    if (file.ShowDialog(this) != DialogResult.OK) return;
                    var records = Csv.Read(file.FileName, products ? Csv.ProductHeader : Csv.CategoryHeader);
                    if (!Ui.Confirm(this, products ? "Загрузить товары? Строки с существующими артикулами обновят данные каталога." : "Загрузить новые категории из файла?")) return;
                    if (products) store.ImportProducts(account, records);
                    else store.ImportCategories(account, records);
                    status.Text = "Импорт завершён. Строк прочитано: " + records.Count;
                }
            }), true));
            panel.Controls.Add(commands, 0, panel.RowCount++);
            var help = Ui.Label("Файл CSV в UTF-8. Разделитель — точка с запятой." + Environment.NewLine +
                "Чтобы получить шаблон, экспортируйте нужную таблицу.", Ui.Small, Ui.Muted);
            help.Margin = new Padding(0, 7, 0, 22);
            panel.Controls.Add(help, 0, panel.RowCount++);

            panel.Controls.Add(Ui.Label("Резервное копирование MySQL", Ui.Strong), 0, panel.RowCount++);
            var backup = Ui.Flow();
            backup.Controls.Add(Ui.Button("Создать копию", () => Try(() =>
            {
                using (var file = SaveFile("Резервная копия (*.xml)|*.xml", "Детский гардероб-" + Store.Iso(DateTime.Today) + ".xml", store.BackupFolder))
                {
                    if (file.ShowDialog(this) != DialogResult.OK) return;
                    store.Backup(account, file.FileName);
                    status.Text = "Резервная копия создана.";
                }
            }), true));
            backup.Controls.Add(Ui.Button("Восстановить", () => Try(() =>
            {
                using (var file = new OpenFileDialog { Filter = "Резервная копия (*.xml)|*.xml", InitialDirectory = store.BackupFolder })
                {
                    if (file.ShowDialog(this) != DialogResult.OK ||
                        !Ui.Confirm(this, "Заменить текущие данные выбранной копией? Текущее состояние будет сохранено отдельно.")) return;
                    store.Restore(account, file.FileName);
                    LoginNotice = "Резервная копия восстановлена. Войдите снова.";
                    End(DialogResult.Retry);
                }
            })));
            panel.Controls.Add(backup, 0, panel.RowCount++);
            panel.Controls.Add(Ui.Label("Автоматически — один раз в день при открытом приложении." + Environment.NewLine + store.BackupFolder,
                Ui.Small, Ui.Muted), 0, panel.RowCount++);
            return panel;
        }

        private Control ReportsPage()
        {
            var panel = StandardPage("Отчёты");
            DateTime today = DateTime.Today;
            var first = Ui.Calendar(today.AddDays(-29));
            var last = Ui.Calendar(today);
            first.AccessibleName = "Начало периода";
            last.AccessibleName = "Конец периода";
            var date = Ui.Flow();
            date.Controls.Add(Ui.Label("С"));
            date.Controls.Add(first);
            date.Controls.Add(Ui.Label("по"));
            date.Controls.Add(last);
            panel.Controls.Add(date, 0, panel.RowCount++);

            var orderCount = Ui.Label("", Ui.Strong);
            var revenue = Ui.Label("", Ui.Strong, Ui.Accent);
            var explanation = Ui.Label("В выручку входят оплаченные и выданные заказы по дате оплаты.", Ui.Small, Ui.Muted);
            explanation.Margin = new Padding(0, 3, 0, 18);
            panel.Controls.Add(orderCount, 0, panel.RowCount++);
            panel.Controls.Add(revenue, 0, panel.RowCount++);
            panel.Controls.Add(explanation, 0, panel.RowCount++);
            var formats = Ui.Flow();
            void Export(bool excel)
            {
                Try(() =>
                {
                    var report = new SalesReport(store.Orders(account), first.Value, last.Value);
                    string extension = excel ? "xlsx" : "docx";
                    using (var file = SaveFile((excel ? "Microsoft Excel" : "Microsoft Word") + " (*." + extension + ")|*." + extension,
                        "Отчёт по заказам " + Store.Iso(last.Value) + "." + extension))
                    {
                        if (file.ShowDialog(this) != DialogResult.OK) return;
                        if (excel) OfficeFiles.Excel(file.FileName, report);
                        else OfficeFiles.Word(file.FileName, report);
                        status.Text = "Отчёт сохранён.";
                    }
                });
            }
            formats.Controls.Add(Ui.Button("Excel (.xlsx)", () => Export(true), true));
            formats.Controls.Add(Ui.Button("Word (.docx)", () => Export(false)));
            panel.Controls.Add(formats, 0, panel.RowCount++);
            panel.Controls.Add(Ui.Label("Форматы Microsoft Excel и Word 2016 и новее.", Ui.Small, Ui.Muted), 0, panel.RowCount++);
            var orders = store.Orders(account);
            void UpdateReport()
            {
                if (first.Value.Date > last.Value.Date)
                {
                    orderCount.Text = "Начальная дата должна быть не позже конечной.";
                    revenue.Text = "";
                    formats.Enabled = false;
                    return;
                }
                var report = new SalesReport(orders, first.Value, last.Value);
                orderCount.Text = "Заказов в периоде  " + report.Lines.Count;
                revenue.Text = "Выручка  " + Ui.Money(report.Revenue);
                formats.Enabled = true;
            }
            first.ValueChanged += (_, __) => UpdateReport();
            last.ValueChanged += (_, __) => UpdateReport();
            UpdateReport();
            return panel;
        }

        private static TableLayoutPanel StandardPage(string title)
        {
            var panel = new TableLayoutPanel { ColumnCount = 1, RowCount = 1, Dock = DockStyle.Fill, Padding = new Padding(24, 14, 24, 12), AutoScroll = true };
            var header = Ui.Label(title, Ui.Title);
            header.Margin = new Padding(0, 4, 0, 16);
            panel.Controls.Add(header, 0, 0);
            return panel;
        }

        private void Try(Action action)
        {
            try { action(); }
            catch (Exception ex) { Ui.ErrorBox(this, ex); }
        }

        private static SaveFileDialog SaveFile(string filter, string file, string folder = "") =>
            new SaveFileDialog { Filter = filter, FileName = file, InitialDirectory = folder, AddExtension = true, OverwritePrompt = true };

        private static Column Plain(string label, string field, int weight) => new Column(label, weight, row => row.Text(field));
        private static Column Price(string label, string field, int weight) =>
            new Column(label, weight, row => Ui.Money(Convert.ToInt64(row[field])), row => Convert.ToInt64(row[field]), true);
    }
}
