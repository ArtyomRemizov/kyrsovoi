using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace remizov_prac
{
    internal static class Editors
    {
        public static bool User(IWin32Window owner, Store store, Account account, Row row)
        {
            int id = row?.Number("id") ?? 0;
            var name = Ui.Name(row?.Text("name") ?? "");
            var role = Ui.Combo(Store.RoleNames.Select((label, index) => new Choice(index + 1, label)), row?.Number("role") ?? 1);
            role.Enabled = id != account.Id;
            var login = Ui.Text(row?.Text("login") ?? "", 30);
            var password = Ui.Text("", 100);
            password.UseSystemPasswordChar = true;
            using (var dialog = new Editor(id == 0 ? "Новый пользователь" : "Редактирование пользователя", "Сохранить",
                () => store.SaveUser(account, id, name.Text, (Role)Ui.Pick(role), login.Text, password.Text)))
            {
                dialog.ClientSize = new Size(540, 332);
                dialog.Add("ФИО", name);
                dialog.Add("Роль", role);
                dialog.Add("Логин", login);
                dialog.Add(id == 0 ? "Пароль" : "Новый пароль", password);
                if (id > 0) dialog.AddWide(Ui.Label("Оставьте пароль пустым, чтобы сохранить текущий.", Ui.Small, Ui.Muted));
                return dialog.ShowDialog(owner) == DialogResult.OK;
            }
        }

        public static bool Category(IWin32Window owner, Store store, Account account, Row row)
        {
            int id = row?.Number("id") ?? 0;
            var input = Ui.Text(row?.Text("name") ?? "", 70);
            using (var dialog = new Editor(id == 0 ? "Новая категория" : "Редактирование категории", "Сохранить",
                () => store.SaveCategory(account, id, input.Text)))
            {
                dialog.MinimumSize = new Size(520, 200);
                dialog.ClientSize = new Size(540, 208);
                dialog.Add("Название категории", input);
                return dialog.ShowDialog(owner) == DialogResult.OK;
            }
        }

        public static bool Client(IWin32Window owner, Store store, Account account, Row row)
        {
            int id = row?.Number("id") ?? 0;
            var name = Ui.Name(row?.Text("name") ?? "");
            var phone = new MaskedTextBox(@"+7 (000) 000-00-00") { TextMaskFormat = MaskFormat.ExcludePromptAndLiterals, Font = Ui.Normal };
            if (row != null) phone.Text = row.Text("phone").Substring(2);
            using (var dialog = new Editor(id == 0 ? "Новый клиент" : "Редактирование клиента", "Сохранить",
                () => store.SaveClient(account, id, name.Text, "+7" + phone.Text)))
            {
                dialog.MinimumSize = new Size(520, 215);
                dialog.ClientSize = new Size(540, 228);
                dialog.Add("ФИО", name);
                dialog.Add("Телефон", phone);
                return dialog.ShowDialog(owner) == DialogResult.OK;
            }
        }

        public static bool Product(IWin32Window owner, Store store, Account account, Row row, bool readOnly)
        {
            int id = row?.Number("id") ?? 0;
            var sku = Ui.Text(row?.Text("sku") ?? "", 24);
            var name = Ui.Text(row?.Text("name") ?? "");
            var category = Ui.Combo(Choice.Rows(store.Categories().OrderBy(item => item.Text("name"), StringComparer.CurrentCultureIgnoreCase)), row?.Number("category_id") ?? 0);
            var sizes = new[] { new Choice(0, "Выберите размер") }.Concat(Store.Sizes.Select((value, index) => new Choice(index + 1, value)));
            var size = Ui.Combo(sizes, Array.IndexOf(Store.Sizes, row?.Text("size_label")) + 1);
            var description = Ui.Text(row?.Text("description") ?? "", 500);
            description.Multiline = true;
            description.ScrollBars = ScrollBars.Vertical;
            description.Height = 66;
            int currentStock = row?.Number("stock") ?? 0;
            var stock = Ui.Number(currentStock, Math.Max(Store.MaxStock, currentStock));
            var price = Ui.Number(Store.Rubles(row?.Number("price") ?? 100), Store.Rubles(Store.MaxPrice), 0.01m, 2);
            var photo = new PictureBox { Height = 145, SizeMode = PictureBoxSizeMode.Zoom, BackColor = Color.White };
            var photoStatus = Ui.Label("", Ui.Small, Ui.Muted);
            byte[] image = id == 0 ? null : store.ProductImage(id);
            if (readOnly)
            {
                foreach (var input in new[] { sku, name, description }) input.ReadOnly = true;
                foreach (Control control in new Control[] { category, size, stock, price }) control.Enabled = false;
            }
            Action save = readOnly ? null : (Action)(() =>
                store.SaveProduct(account, id, sku.Text, name.Text, Ui.Pick(category), Ui.Pick(size) == 0 ? "" : ((Choice)size.SelectedItem).Name, description.Text, (int)stock.Value, (int)(price.Value * 100), image, row?.Number("stock")));
            using (var dialog = new Editor(readOnly ? "Карточка товара" : id == 0 ? "Новый товар" : "Редактирование товара", "Сохранить", save, 600))
            {
                dialog.ClientSize = new Size(600, 650);
                dialog.Add("Артикул", sku);
                dialog.Add("Наименование", name);
                dialog.Add("Категория", category);
                dialog.Add("Размер", size);
                dialog.Add("Описание", description);
                dialog.Add("Остаток, шт.", stock);
                dialog.Add("Цена, ₽", price);
                dialog.Add("Изображение", photo);
                var actions = Ui.Flow();
                if (!readOnly)
                {
                    actions.Controls.Add(Ui.Button("Выбрать файл", () =>
                    {
                        using (var file = new OpenFileDialog { Filter = "Изображения (*.jpg;*.jpeg;*.png;*.bmp)|*.jpg;*.jpeg;*.png;*.bmp" })
                        {
                            if (file.ShowDialog(dialog) != DialogResult.OK) return;
                            try
                            {
                                if (new FileInfo(file.FileName).Length > 3 * 1024 * 1024)
                                    throw new ArgumentException("Выберите изображение размером до 3 МБ.");
                                byte[] chosen = File.ReadAllBytes(file.FileName);
                                SetPreview(photo, chosen);
                                image = chosen;
                                photoStatus.Text = "";
                                dialog.SetError("");
                            }
                            catch (Exception ex) { dialog.SetError(ex.Message); }
                        }
                    }));
                    actions.Controls.Add(Ui.Button("Удалить фото", () =>
                    {
                        image = null;
                        SetPreview(photo, null);
                        photoStatus.Text = "Фото отсутствует";
                    }));
                }
                actions.Controls.Add(photoStatus);
                dialog.AddWide(actions);
                try
                {
                    SetPreview(photo, image);
                    photoStatus.Text = image == null ? "Фото отсутствует" : "";
                    return dialog.ShowDialog(owner) == DialogResult.OK;
                }
                finally { photo.Image?.Dispose(); }
            }
        }

        private static void SetPreview(PictureBox photo, byte[] bytes)
        {
            Image preview = null;
            if (bytes != null)
            {
                using (var stream = new MemoryStream(bytes, false))
                using (var decoded = Image.FromStream(stream, false, true))
                {
                    if (decoded.Width > 4096 || decoded.Height > 4096)
                        throw new ArgumentException("Размер изображения должен быть не более 4096 × 4096 пикселей.");
                    preview = new Bitmap(decoded);
                }
            }
            var old = photo.Image;
            photo.Image = preview;
            old?.Dispose();
        }

        public static int NewOrder(IWin32Window owner, Store store, Account account)
        {
            var clients = store.Clients(account);
            if (clients.Count == 0) throw new InvalidOperationException("Сначала добавьте клиента в разделе «Клиенты».");
            var products = store.Products().Where(row => row.Number("stock") > 0)
                .OrderBy(row => row.Text("name"), StringComparer.Create(Ui.Russian, true)).ToDictionary(row => row.Number("id"));
            if (products.Count == 0) throw new InvalidOperationException("На складе нет товаров с доступным остатком.");

            var client = Ui.Combo(clients.Select(row => new Choice(row.Number("id"), row.Text("name") + " · " + Store.MaskPhone(row.Text("phone")))));
            var date = Ui.Calendar(DateTime.Today);
            var discount = Ui.Number(0, 100);
            var product = Ui.Combo(products.Values.Select(row =>
                new Choice(row.Number("id"), row.Text("sku") + "  " + row.Text("name") + " · " + row.Text("size_label"))));
            product.Width = 305;
            product.AccessibleName = "Добавить товар";
            var quantity = Ui.Number(1, Store.MaxStock, 1);
            quantity.Width = 70;
            quantity.AccessibleName = "Количество товара";
            var items = new Dictionary<int, OrderItem>();
            var grid = ItemsGrid();
            grid.MinimumSize = new Size(0, 172);
            var summary = Ui.Label("", Ui.Strong);
            var stock = Ui.Label("", Ui.Small, Ui.Muted);
            int order = 0;
            void Render()
            {
                grid.Rows.Clear();
                long subtotal = 0;
                foreach (var item in items.Values)
                {
                    Row selected = products[item.ProductId];
                    long cost = (long)selected.Number("price") * item.Quantity;
                    subtotal += cost;
                    int index = grid.Rows.Add(selected.Text("name"), selected.Text("size_label"), item.Quantity, Ui.Money(selected.Number("price")), Ui.Money(cost));
                    grid.Rows[index].Tag = item.ProductId;
                }
                summary.Text = "Без скидки  " + Ui.Money(subtotal) + "     Итого  " + Ui.Money(Store.Discounted(subtotal, (int)discount.Value));
                int productId = Ui.Pick(product);
                int remaining = products[productId].Number("stock") - (items.TryGetValue(productId, out var current) ? current.Quantity : 0);
                quantity.Maximum = Math.Max(1, remaining);
                stock.Text = "Доступно: " + remaining + " шт.";
            }

            using (var dialog = new Editor("Новый заказ", "Оформить заказ",
                () => { order = store.CreateOrder(account, Ui.Pick(client), date.Value, (int)discount.Value, items.Values.ToList()); }, 740))
            {
                dialog.ClientSize = new Size(740, 558);
                dialog.Add("Клиент", client);
                dialog.Add("Дата заказа", date);
                dialog.Add("Скидка, %", discount);
                var add = Ui.Flow();
                add.Controls.Add(product);
                add.Controls.Add(quantity);
                add.Controls.Add(Ui.Button("Добавить", () =>
                {
                    int id = Ui.Pick(product);
                    int existing = items.TryGetValue(id, out var current) ? current.Quantity : 0;
                    int combined = existing + (int)quantity.Value;
                    if (combined > products[id].Number("stock"))
                    {
                        dialog.SetError("На складе недостаточно выбранного товара.");
                        return;
                    }
                    items[id] = new OrderItem(id, combined, products[id].Number("price"), products[id].Text("size_label"));
                    dialog.SetError("");
                    Render();
                }));
                dialog.Add("Товар", add);
                dialog.AddWide(stock);
                dialog.AddWide(grid, true);
                var bottom = Ui.Flow();
                bottom.Margin = new Padding(0, 8, 0, 0);
                bottom.Controls.Add(Ui.Button("Убрать позицию", () =>
                {
                    if (grid.CurrentRow?.Tag is int id) { items.Remove(id); Render(); }
                }));
                bottom.Controls.Add(summary);
                dialog.AddWide(bottom);
                product.SelectedIndexChanged += (_, __) => Render();
                discount.ValueChanged += (_, __) => Render();
                Render();
                dialog.ShowDialog(owner);
                return order;
            }
        }

        public static bool Order(IWin32Window owner, Store store, Account account, Row row)
        {
            int id = row.Number("id");
            int status = row.Number("status");
            var statuses = Store.NextStatuses((OrderStatus)status);
            bool canChange = account.Role == Role.Seller && statuses.Length > 0;
            var next = Ui.Combo(new[] { new Choice(0, "Выберите статус") }.Concat(statuses.Select(value => new Choice((int)value, Store.StatusName((int)value)))));
            Editor dialog = null;
            Action save = canChange ? (Action)(() =>
            {
                var selected = (OrderStatus)Ui.Pick(next);
                if (selected == 0) throw new ArgumentException("Выберите новый статус.");
                if (selected == OrderStatus.Cancelled && !Ui.Confirm(dialog, "Отменить заказ № " + id + " и вернуть товары на склад?"))
                    throw new ArgumentException("Статус заказа сохранён.");
                store.UpdateStatus(account, id, selected);
            }) : null;

            using (dialog = new Editor("Заказ № " + id, "Сохранить статус", save, 690))
            {
                dialog.ClientSize = new Size(690, 500);
                dialog.Add("Клиент", Ui.Label(row.Text("client")));
                dialog.Add("Дата заказа", Ui.Label(Store.Date(row.Text("order_date"))));
                dialog.Add("Статус", Ui.Label(Store.StatusName(status), Ui.Strong, Ui.Accent));
                var grid = ItemsGrid();
                grid.MinimumSize = new Size(0, 155);
                foreach (var item in store.Items(account, id))
                {
                    int quantity = item.Number("quantity");
                    long price = item.Number("price");
                    grid.Rows.Add(item.Text("name"), item.Text("size_label"), quantity, Ui.Money(price), Ui.Money(price * quantity));
                }
                dialog.AddWide(grid, true);
                dialog.AddWide(Ui.Label("Скидка  " + row.Number("discount") + "%     Итого  " + Ui.Money(Convert.ToInt64(row["total"])), Ui.Strong));
                if (canChange) dialog.Add("Новый статус", next);
                return dialog.ShowDialog(owner) == DialogResult.OK;
            }
        }

        private static DataGridView ItemsGrid()
        {
            var grid = Ui.Grid();
            grid.Columns.Add(Ui.Column("Наименование", 39));
            grid.Columns.Add(Ui.Column("Размер", 13));
            grid.Columns.Add(Ui.Column("Шт.", 9, right: true));
            grid.Columns.Add(Ui.Column("Цена", 19, right: true));
            grid.Columns.Add(Ui.Column("Сумма", 20, right: true));
            return grid;
        }
    }
}
