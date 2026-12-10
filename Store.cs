using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text.RegularExpressions;

namespace remizov_prac
{
    internal enum Role { Administrator = 1, Inventory, Seller }
    internal enum OrderStatus { New = 1, Paid, Issued, Cancelled }

    internal sealed class Account
    {
        public int Id { get; }
        public string Name { get; }
        public Role Role { get; }

        public Account(Row row)
        {
            Id = row.Number("id");
            Name = row.Text("name");
            Role = (Role)row.Number("role");
        }
    }

    internal sealed class OrderItem
    {
        public int ProductId { get; }
        public int Quantity { get; }
        public int? ExpectedPrice { get; }
        public string ExpectedSize { get; }
        public OrderItem(int productId, int quantity, int? expectedPrice = null, string expectedSize = null)
        {
            ProductId = productId;
            Quantity = quantity;
            ExpectedPrice = expectedPrice;
            ExpectedSize = expectedSize;
        }
    }

    internal sealed partial class Store : IDisposable
    {
        public const int MaxPrice = 100000000;
        public const int MaxStock = 100000;
        private const int SchemaVersion = 2;
        public static readonly string[] Sizes = Enumerable.Range(0, 21).Select(index => (56 + index * 6).ToString(CultureInfo.InvariantCulture))
            .Concat(new[] { "Единый" }).ToArray();
        public static readonly string[] RoleNames = { "Администратор", "Товаровед", "Продавец" };
        public static readonly string[] StatusNames = { "Новый", "Оплачен", "Выдан", "Отменён" };
        private static readonly Regex NamePattern = new Regex(@"^[А-ЯЁа-яё]+(?:[- ][А-ЯЁа-яё]+)*$", RegexOptions.CultureInvariant);
        private readonly Database db;
        public string Folder { get; }
        public string BackupFolder { get; }

        public Store(string connectionString, string folder)
        {
            Folder = folder;
            var options = new MySql.Data.MySqlClient.MySqlConnectionStringBuilder(connectionString);
            byte[] fingerprint;
            using (var sha = SHA256.Create())
                fingerprint = sha.ComputeHash(System.Text.Encoding.UTF8.GetBytes(options.Server.ToLowerInvariant() + ":" + options.Port + "/" + options.Database));
            BackupFolder = Path.Combine(Folder, "Резервные копии", BitConverter.ToString(fingerprint, 0, 6).Replace("-", ""));
            Directory.CreateDirectory(Folder);
            db = new Database(connectionString);
            try
            {
                Initialize();
            }
            catch
            {
                db.Dispose();
                throw;
            }
        }

        public static string RoleName(Role role) => RoleNames[(int)role - 1];
        public static string StatusName(int status) => StatusNames[status - 1];
        public static string Key(string value) => value.Trim().ToUpperInvariant();
        public static string Iso(DateTime date) => date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        public static string Date(string iso) => DateTime.ParseExact(iso, "yyyy-MM-dd", CultureInfo.InvariantCulture).ToString("dd.MM.yyyy");
        public static decimal Rubles(long cents) => cents / 100m;
        public static string MaskPhone(string phone) => phone.Substring(0, 5) + " ••• •• " + phone.Substring(phone.Length - 2);

        public static string FormatName(string name) =>
            Regex.Replace(name, @"(^|[- ])([а-яё])", match => match.Groups[1].Value + match.Groups[2].Value.ToUpperInvariant());

        private static string ValidName(string name)
        {
            name = FormatName(name.Trim());
            if (name.Length > 90 || !NamePattern.IsMatch(name))
                throw new ArgumentException("Введите ФИО кириллицей. Допустимы пробелы, дефисы и до 90 символов.");
            return name;
        }

        private static string Required(string value, int max, string field)
        {
            string trimmed = value.Trim();
            if (trimmed.Length == 0 || trimmed.Length > max)
                throw new ArgumentException("Заполните поле «" + field + "» (до " + max + " символов).");
            System.Xml.XmlConvert.VerifyXmlChars(trimmed);
            return trimmed;
        }

        private void Allow(Account account, params Role[] roles)
        {
            if (account == null || !roles.Contains(account.Role) ||
                db.Query("SELECT id FROM users WHERE id=? AND role=?", account.Id, (int)account.Role).Count == 0)
                throw new InvalidOperationException("Для этого действия недостаточно прав.");
        }

        public Account Authenticate(string login, string password)
        {
            var rows = db.Query("SELECT id,name,role,password FROM users WHERE login=?", login.Trim().ToLowerInvariant());
            return rows.Count == 1 && VerifyPassword(rows[0].Bytes("password"), password) ? new Account(rows[0]) : null;
        }

        public List<Row> Users(Account account)
        {
            Allow(account, Role.Administrator);
            return db.Query("SELECT id,name,role,login FROM users ORDER BY id");
        }

        public void SaveUser(Account account, int id, string name, Role role, string login, string password)
        {
            Allow(account, Role.Administrator);
            if (!Enum.IsDefined(typeof(Role), role)) throw new ArgumentException("Выберите роль пользователя.");
            if (id == account.Id && role != account.Role) throw new ArgumentException("Роль текущей учётной записи изменить нельзя.");
            name = ValidName(name);
            login = login.Trim().ToLowerInvariant();
            if (!Regex.IsMatch(login, @"^[a-z0-9._-]{3,30}$"))
                throw new ArgumentException("Логин должен содержать от 3 до 30 латинских букв, цифр, точек, дефисов или знаков подчёркивания.");
            if (db.Query("SELECT id FROM users WHERE login=? AND id<>?", login, id).Count != 0)
                throw new ArgumentException("Такой логин уже используется.");
            if ((id == 0 || password.Length != 0) && (password.Length < 8 || password.Length > 100))
                throw new ArgumentException("Пароль должен содержать от 8 до 100 символов.");

            if (id == 0)
                db.Execute("INSERT INTO users(name,role,login,password) VALUES(?,?,?,?)", name, (int)role, login, HashPassword(password));
            else if (password.Length == 0)
                db.Execute("UPDATE users SET name=?,role=?,login=? WHERE id=?", name, (int)role, login, id);
            else
                db.Execute("UPDATE users SET name=?,role=?,login=?,password=? WHERE id=?", name, (int)role, login, HashPassword(password), id);
        }

        public void DeleteUser(Account account, int id)
        {
            Allow(account, Role.Administrator);
            if (account.Id == id) throw new ArgumentException("Текущую учётную запись удалить нельзя.");
            if (db.Query("SELECT id FROM orders WHERE seller_id=? LIMIT 1", id).Count > 0)
                throw new ArgumentException("У сотрудника есть оформленные заказы.");
            db.Execute("DELETE FROM users WHERE id=?", id);
        }

        public List<Row> Categories() => db.Query("SELECT id,name FROM categories ORDER BY name");

        public void SaveCategory(Account account, int id, string name)
        {
            Allow(account, Role.Administrator);
            name = Required(name, 70, "Категория");
            if (db.Query("SELECT id FROM categories WHERE name_key=? AND id<>?", Key(name), id).Count > 0)
                throw new ArgumentException("Категория с таким названием уже есть.");
            if (id == 0) db.Execute("INSERT INTO categories(name,name_key) VALUES(?,?)", name, Key(name));
            else db.Execute("UPDATE categories SET name=?,name_key=? WHERE id=?", name, Key(name), id);
        }

        public void DeleteCategory(Account account, int id)
        {
            Allow(account, Role.Administrator);
            if (db.Query("SELECT id FROM products WHERE category_id=? LIMIT 1", id).Count > 0)
                throw new ArgumentException("В категории есть товары. Сначала перенесите их в другую категорию.");
            db.Execute("DELETE FROM categories WHERE id=?", id);
        }

        public List<Row> Products() => db.Query(@"SELECT p.id,p.sku,p.name,p.category_id,p.size_label,p.description,p.stock,p.price,c.name AS category
            FROM products p JOIN categories c ON c.id=p.category_id ORDER BY p.id");

        public byte[] ProductImage(int id) => db.Query("SELECT image FROM products WHERE id=?", id).Single().Bytes("image");

        public void SaveProduct(Account account, int id, string sku, string name, int category, string size, string description, int stock, int price, byte[] image, int? expectedStock = null)
        {
            Allow(account, Role.Inventory, Role.Administrator);
            SaveProduct(id, sku, name, category, size, description, stock, price, image, expectedStock);
        }

        private void SaveProduct(int id, string sku, string name, int category, string size, string description, int stock, int price, byte[] image, int? expectedStock = null)
        {
            sku = Key(Required(sku, 24, "Артикул"));
            name = Required(name, 100, "Наименование");
            size = Sizes.FirstOrDefault(option => string.Equals(option, (size ?? "").Trim(), StringComparison.OrdinalIgnoreCase));
            if (size == null) throw new ArgumentException("Выберите размер одежды из списка.");
            System.Xml.XmlConvert.VerifyXmlChars(description);
            if (description.Length > 500) throw new ArgumentException("Описание должно содержать до 500 символов.");
            if (stock < 0 || stock > MaxStock || price < 1 || price > MaxPrice)
                throw new ArgumentException("Проверьте цену и остаток товара.");
            if (image != null && image.Length > 3 * 1024 * 1024)
                throw new ArgumentException("Размер изображения превышает 3 МБ.");
            if (db.Query("SELECT id FROM products WHERE sku=? AND id<>?", sku, id).Count > 0)
                throw new ArgumentException("Этот артикул уже используется.");
            if (db.Query("SELECT id FROM categories WHERE id=?", category).Count == 0)
                throw new ArgumentException("Выберите категорию товара.");
            if (id == 0)
                db.Execute("INSERT INTO products(sku,name,category_id,size_label,description,stock,price,image) VALUES(?,?,?,?,?,?,?,?)", sku, name, category, size, description.Trim(), stock, price, image);
            else
                if (db.Execute("UPDATE products SET sku=?,name=?,category_id=?,size_label=?,description=?,stock=?,price=?,image=? WHERE id=? AND stock=COALESCE(?,stock)",
                sku, name, category, size, description.Trim(), stock, price, image, id, expectedStock) == 0)
                throw new InvalidOperationException("Карточка товара изменилась. Обновите список и откройте её снова.");
        }

        public void DeleteProduct(Account account, int id)
        {
            Allow(account, Role.Administrator, Role.Inventory);
            if (db.Query("SELECT id FROM order_items WHERE product_id=? LIMIT 1", id).Count > 0)
                throw new ArgumentException("Товар входит в зарегистрированные заказы.");
            db.Execute("DELETE FROM products WHERE id=?", id);
        }

        public void ImportProducts(Account account, List<string[]> records)
        {
            Allow(account, Role.Administrator);
            var categories = Categories().ToDictionary(row => Key(row.Text("name")), row => row.Number("id"));
            var existing = Products().ToDictionary(row => row.Text("sku"), row => row.Number("id"));
            var seen = new HashSet<string>();
            db.Transaction(() =>
            {
                for (int i = 0; i < records.Count; i++)
                {
                    try
                    {
                        string[] fields = records[i];
                        if (fields.Length != 7) throw new ArgumentException("Ожидается семь столбцов.");
                        string sku = Key(fields[0]);
                        if (!seen.Add(sku)) throw new ArgumentException("Артикул повторяется в файле.");
                        if (!categories.TryGetValue(Key(fields[2]), out int category)) throw new ArgumentException("Категория «" + fields[2] + "» отсутствует.");
                        if (!int.TryParse(fields[5], out int stock) ||
                            !decimal.TryParse(fields[6].Replace(',', '.'), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out decimal price) ||
                            price < 0.01m || price > Rubles(MaxPrice) || decimal.Round(price, 2) != price)
                            throw new ArgumentException("Проверьте остаток и цену.");
                        existing.TryGetValue(sku, out int id);
                        SaveProduct(id, sku, fields[1], category, fields[3], fields[4], stock, (int)(price * 100), id == 0 ? null : ProductImage(id));
                    }
                    catch (ArgumentException error)
                    {
                        throw new ArgumentException("Запись CSV № " + (i + 2) + ". " + error.Message, error);
                    }
                }
            });
        }

        public void ImportCategories(Account account, List<string[]> records)
        {
            Allow(account, Role.Administrator);
            var known = new HashSet<string>(Categories().Select(row => Key(row.Text("name"))));
            db.Transaction(() =>
            {
                for (int i = 0; i < records.Count; i++)
                {
                    var fields = records[i];
                    if (fields.Length != 1 || fields[0].Trim().Length == 0 || fields[0].Trim().Length > 70)
                        throw new ArgumentException("Проверьте название категории в записи CSV № " + (i + 2) + ".");
                    if (known.Add(Key(fields[0]))) SaveCategory(account, 0, fields[0]);
                }
            });
        }

        public List<Row> Clients(Account account)
        {
            Allow(account, Role.Seller);
            return db.Query("SELECT id,name,phone FROM clients ORDER BY id");
        }

        public void SaveClient(Account account, int id, string name, string phone)
        {
            Allow(account, Role.Seller);
            name = ValidName(name);
            if (!Regex.IsMatch(phone, @"^\+7[0-9]{10}$")) throw new ArgumentException("Введите телефон полностью.");
            if (id == 0) db.Execute("INSERT INTO clients(name,phone) VALUES(?,?)", name, phone);
            else db.Execute("UPDATE clients SET name=?,phone=? WHERE id=?", name, phone, id);
        }

        public void DeleteClient(Account account, int id)
        {
            Allow(account, Role.Seller);
            if (db.Query("SELECT id FROM orders WHERE client_id=? LIMIT 1", id).Count > 0)
                throw new ArgumentException("У клиента есть зарегистрированные заказы.");
            db.Execute("DELETE FROM clients WHERE id=?", id);
        }

        public List<Row> Orders(Account account)
        {
            Allow(account, Role.Seller, Role.Inventory);
            string clientColumn = account.Role == Role.Seller ? "c.name" : "c.id";
            var orders = db.Query(@"SELECT o.id,o.order_date,o.status,o.paid_date,o.discount,o.subtotal,o.total," + clientColumn + @" AS client,
                u.name AS seller, (SELECT count(*) FROM order_items i WHERE i.order_id=o.id) AS items
                FROM orders o JOIN clients c ON c.id=o.client_id JOIN users u ON u.id=o.seller_id ORDER BY o.id DESC");
            if (account.Role == Role.Inventory)
                foreach (var order in orders) order["client"] = "Клиент № " + order.Number("client");
            return orders;
        }

        public List<Row> Items(Account account, int orderId)
        {
            Allow(account, Role.Seller, Role.Inventory);
            return db.Query("SELECT * FROM order_items WHERE order_id=? ORDER BY id", orderId);
        }

        public int CreateOrder(Account account, int client, DateTime date, int discount, IReadOnlyList<OrderItem> items)
        {
            Allow(account, Role.Seller);
            if (date.Date > DateTime.Today || date.Year < 2000)
                throw new ArgumentException("Укажите дату заказа с 01.01.2000 по сегодняшний день.");
            if (discount < 0 || discount > 100) throw new ArgumentException("Скидка должна быть от 0 до 100%.");
            if (items.Count == 0) throw new ArgumentException("Добавьте хотя бы один товар.");
            int orderId = 0;
            db.Transaction(() =>
            {
                db.Execute("INSERT INTO orders(client_id,seller_id,order_date,status,discount,subtotal,total) VALUES(?,?,?,?,?,0,0)",
                    client, account.Id, Iso(date), (int)OrderStatus.New, discount);
                orderId = (int)db.LastId;
                long subtotal = 0;
                foreach (var item in items.OrderBy(item => item.ProductId))
                {
                    var rows = db.Query("SELECT sku,name,size_label,stock,price FROM products WHERE id=? FOR UPDATE", item.ProductId);
                    if (rows.Count == 0) throw new ArgumentException("Выбранный товар удалён.");
                    Row product = rows[0];
                    if (item.Quantity < 1 || item.Quantity > product.Number("stock"))
                        throw new ArgumentException("Недостаточно товара «" + product.Text("name") + "».");
                    int price = product.Number("price");
                    if (item.ExpectedPrice.HasValue && item.ExpectedPrice.Value != price)
                        throw new ArgumentException("Изменилась цена товара «" + product.Text("name") + "». Откройте форму заказа заново.");
                    if (item.ExpectedSize != null && item.ExpectedSize != product.Text("size_label"))
                        throw new ArgumentException("Размер товара изменился. Откройте форму заказа заново.");
                    subtotal += (long)price * item.Quantity;
                    db.Execute("UPDATE products SET stock=stock-? WHERE id=?", item.Quantity, item.ProductId);
                    db.Execute("INSERT INTO order_items(order_id,product_id,sku,name,size_label,quantity,price) VALUES(?,?,?,?,?,?,?)",
                        orderId, item.ProductId, product.Text("sku"), product.Text("name"), product.Text("size_label"), item.Quantity, price);
                }
                db.Execute("UPDATE orders SET subtotal=?,total=? WHERE id=?", subtotal, Discounted(subtotal, discount), orderId);
            });
            return orderId;
        }

        public static long Discounted(long subtotal, int discount) => (subtotal * (100 - discount) + 50) / 100;

        public void UpdateStatus(Account account, int orderId, OrderStatus next)
        {
            Allow(account, Role.Seller);
            db.Transaction(() =>
            {
                var order = db.Query("SELECT status FROM orders WHERE id=? FOR UPDATE", orderId).Single();
                var current = (OrderStatus)order.Number("status");
                if (!NextStatuses(current).Contains(next))
                    throw new ArgumentException("Переход между выбранными статусами недоступен.");
                if (next == OrderStatus.Cancelled)
                    db.Execute(@"UPDATE products p JOIN (
                        SELECT product_id,SUM(quantity) AS returned FROM order_items WHERE order_id=? GROUP BY product_id
                        ) i ON i.product_id=p.id SET p.stock=p.stock+i.returned", orderId);
                if (next == OrderStatus.Paid)
                    db.Execute("UPDATE orders SET status=?,paid_date=? WHERE id=?", (int)next, Iso(DateTime.Today), orderId);
                else
                    db.Execute("UPDATE orders SET status=? WHERE id=?", (int)next, orderId);
            });
        }

        public static OrderStatus[] NextStatuses(OrderStatus current)
        {
            switch (current)
            {
                case OrderStatus.New: return new[] { OrderStatus.Paid, OrderStatus.Cancelled };
                case OrderStatus.Paid: return new[] { OrderStatus.Issued, OrderStatus.Cancelled };
                default: return new OrderStatus[0];
            }
        }

        private static byte[] HashPassword(string password)
        {
            using (var pbkdf = new Rfc2898DeriveBytes(password, 16, 120000, HashAlgorithmName.SHA256))
                return pbkdf.Salt.Concat(pbkdf.GetBytes(32)).ToArray();
        }

        private static bool VerifyPassword(byte[] stored, string input)
        {
            if (input.Length > 100 || stored == null || stored.Length != 48) return false;
            using (var pbkdf = new Rfc2898DeriveBytes(input, stored.Take(16).ToArray(), 120000, HashAlgorithmName.SHA256))
            {
                byte[] candidate = pbkdf.GetBytes(32);
                int difference = 0;
                for (int i = 0; i < candidate.Length; i++) difference |= stored[i + 16] ^ candidate[i];
                return difference == 0;
            }
        }

        private void Initialize()
        {
            if (db.Query("SELECT GET_LOCK(SHA2(CONCAT('kids-wardrobe-init:',DATABASE()),256),8) AS acquired").Single().Number("acquired") != 1)
                throw new InvalidOperationException("Схема базы занята. Повторите подключение.");
            try
            {
                using (var stream = typeof(Store).Assembly.GetManifestResourceStream("remizov_prac.Schema.sql"))
                using (var reader = new StreamReader(stream))
                    foreach (string statement in reader.ReadToEnd().Split(';').Where(x => x.Trim().Length != 0))
                        db.Execute(statement);

                var metadata = db.Query("SELECT schema_version FROM metadata WHERE id=1");
                if (metadata.Count == 0)
                    db.Transaction(() => {
                        Seed();
                        db.Execute("INSERT INTO metadata(id,schema_version) VALUES(1,?)", SchemaVersion);
                    });
                else if (metadata[0].Number("schema_version") != SchemaVersion)
                    throw new InvalidOperationException("Версия схемы базы данных несовместима с приложением.");
            }
            finally
            {
                db.Query("SELECT RELEASE_LOCK(SHA2(CONCAT('kids-wardrobe-init:',DATABASE()),256)) AS released");
            }
        }

        private void Seed()
        {
            string[] names = { "Ремизов Артем", "Волков Денис", "Орлова Анна" };
            string[] logins = { "admin", "inventory", "seller" };
            string[] passwords = { "Admin123", "Stock123", "Seller123" };
            int sellerId = 0;
            for (int i = 0; i < names.Length; i++)
            {
                db.Execute("INSERT INTO users(name,role,login,password) VALUES(?,?,?,?)", names[i], i + 1, logins[i], HashPassword(passwords[i]));
                sellerId = (int)db.LastId;
            }

            string[] categories = { "Одежда для малышей", "Футболки и лонгсливы", "Брюки и легинсы", "Платья и юбки", "Верхняя одежда" };
            var categoryIds = new List<int>();
            foreach (string category in categories)
            {
                db.Execute("INSERT INTO categories(name,name_key) VALUES(?,?)", category, Key(category));
                categoryIds.Add((int)db.LastId);
            }
            string[] products = {
                "Боди с длинным рукавом", "Слип хлопковый", "Песочник летний",
                "Футболка с принтом", "Лонгслив в полоску", "Поло школьное",
                "Джоггеры трикотажные", "Легинсы хлопковые", "Джинсы прямые",
                "Платье из хлопка", "Юбка плиссированная", "Сарафан школьный",
                "Куртка демисезонная", "Жилет стёганый", "Ветровка с капюшоном"
            };
            string[] sizes = { "62", "68", "74", "104", "110", "122", "116", "104", "128", "110", "134", "128", "116", "122", "140" };
            int[] prices = { 690, 990, 850, 790, 1050, 1190, 1390, 790, 1890, 1590, 1290, 1890, 3490, 2490, 2790 };
            string[] descriptions = {
                "Хлопковый трикотаж, застёжка на кнопках.", "Хлопковый слип с закрытыми стопами.", "Лёгкая модель из хлопка для тёплой погоды.",
                "Свободный крой, принт спереди.", "Хлопковый лонгслив с длинным рукавом.", "Отложной воротник и застёжка на пуговицах.",
                "Эластичный пояс, карманы по бокам.", "Хлопковый трикотаж с эластаном.", "Прямой крой, регулируемый пояс.",
                "Лёгкое платье со сборкой на талии.", "Плиссированная юбка на эластичном поясе.", "Сарафан без рукавов с застёжкой на молнию.",
                "Куртка на молнии с утеплителем.", "Стёганый жилет с боковыми карманами.", "Ветрозащитная ткань, несъёмный капюшон."
            };
            var productIds = new List<int>();
            for (int i = 0; i < products.Length; i++)
            {
                SaveProduct(0, "KID-" + (101 + i), products[i], categoryIds[i / 3], sizes[i], descriptions[i], i == 7 ? 2 : 12 + i, prices[i] * 100, null);
                productIds.Add((int)db.LastId);
            }

            string[] clients = { "Абрамов Илья", "Белова Мария", "Васильев Олег", "Данилова Ирина", "Зайцев Павел", "Крылова София",
                "Лебедев Иван", "Морозова Лидия", "Петров Степан", "Семенова Елена", "Тихонов Андрей", "Фомина Ольга" };
            var clientIds = new List<int>();
            for (int i = 0; i < clients.Length; i++)
            {
                db.Execute("INSERT INTO clients(name,phone) VALUES(?,?)", clients[i], "+700000000" + (10 + i));
                clientIds.Add((int)db.LastId);
            }

            for (int i = 0; i < 60; i++)
            {
                DateTime date = DateTime.Today.AddDays(i / 2 - 29);
                int status = i % 11 == 0 ? 4 : i >= 54 ? 1 : i % 5 == 0 ? 2 : 3;
                int first = i % products.Length;
                int second = (i + 7) % products.Length;
                int quantity = i % 3 + 1;
                int discount = i % 4 == 0 ? 5 : i % 7 == 0 ? 10 : 0;
                int subtotal = (prices[first] * quantity + prices[second]) * 100;
                string paid = status == 2 || status == 3 ? Iso(date) : null;
                db.Execute("INSERT INTO orders(client_id,seller_id,order_date,status,discount,subtotal,total,paid_date) VALUES(?,?,?,?,?,?,?,?)",
                    clientIds[i % clients.Length], sellerId, Iso(date), status, discount, subtotal, Discounted(subtotal, discount), paid);
                long order = db.LastId;
                db.Execute("INSERT INTO order_items(order_id,product_id,sku,name,size_label,quantity,price) VALUES(?,?,?,?,?,?,?)",
                    order, productIds[first], "KID-" + (101 + first), products[first], sizes[first], quantity, prices[first] * 100);
                db.Execute("INSERT INTO order_items(order_id,product_id,sku,name,size_label,quantity,price) VALUES(?,?,?,?,?,?,?)",
                    order, productIds[second], "KID-" + (101 + second), products[second], sizes[second], 1, prices[second] * 100);
            }
        }

        public void Dispose() => db.Dispose();
    }
}
