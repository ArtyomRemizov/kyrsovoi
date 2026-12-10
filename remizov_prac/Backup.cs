using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Xml;
using System.Xml.Linq;

namespace remizov_prac
{
    internal sealed partial class Store
    {
        private static readonly string[][] BackupTables =
        {
            new[] { "users", "id", "name", "role", "login", "password" },
            new[] { "categories", "id", "name", "name_key" },
            new[] { "products", "id", "sku", "name", "category_id", "size_label", "description", "stock", "price", "image" },
            new[] { "clients", "id", "name", "phone" },
            new[] { "orders", "id", "client_id", "seller_id", "order_date", "status", "discount", "subtotal", "total", "paid_date" },
            new[] { "order_items", "id", "order_id", "product_id", "sku", "name", "size_label", "quantity", "price" }
        };

        public void Backup(Account account, string path)
        {
            Allow(account, Role.Administrator);
            WriteBackup(path);
        }

        public void BackupDaily()
        {
            Directory.CreateDirectory(BackupFolder);
            string path = Path.Combine(BackupFolder, "kids-wardrobe-" + Iso(DateTime.Today) + ".xml");
            if (!File.Exists(path)) WriteBackup(path);
        }

        private void WriteBackup(string path)
        {
            var root = new XElement("KidsWardrobe", new XAttribute("version", SchemaVersion));
            db.Transaction(() =>
            {
                foreach (var definition in BackupTables)
                {
                    string table = definition[0];
                    string[] columns = definition.Skip(1).ToArray();
                    var records = db.Query("SELECT " + string.Join(",", columns) + " FROM " + table + " ORDER BY id");
                    root.Add(new XElement(table, records.Select(row => new XElement("row", columns.Select(column =>
                        row[column] == null ? new XElement(column, new XAttribute("null", "true")) :
                        new XElement(column, row[column] is byte[] bytes ? Convert.ToBase64String(bytes) : row.Text(column)))))));
                }
            });
            string temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                root.Save(temporary);
                if (File.Exists(path)) File.Replace(temporary, path, null);
                else File.Move(temporary, path);
            }
            finally
            {
                if (File.Exists(temporary)) File.Delete(temporary);
            }
        }

        public void Restore(Account account, string path)
        {
            Allow(account, Role.Administrator);
            XElement root;
            var settings = new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null };
            using (var reader = XmlReader.Create(path, settings))
                root = XElement.Load(reader);

            if (root.Name != "KidsWardrobe" || (int?)root.Attribute("version") != SchemaVersion ||
                !root.Elements().Select(table => table.Name.LocalName).SequenceEqual(BackupTables.Select(table => table[0])))
                throw new ArgumentException("Выберите резервную копию этой АИС.");
            if (!root.Element("users").Elements("row").Any(row => (string)row.Element("role") == "1"))
                throw new ArgumentException("В резервной копии должна быть учётная запись администратора.");

            var tables = new List<List<object[]>>();
            foreach (var definition in BackupTables)
            {
                var columns = definition.Skip(1).ToArray();
                var records = new List<object[]>();
                foreach (var row in root.Element(definition[0]).Elements())
                {
                    if (row.Name != "row" || !row.Elements().Select(field => field.Name.LocalName).SequenceEqual(columns))
                        throw new ArgumentException("Неверная структура таблицы в резервной копии.");
                    records.Add(row.Elements().Select(ReadBackupValue).ToArray());
                }
                tables.Add(records);
            }

            Directory.CreateDirectory(BackupFolder);
            WriteBackup(Path.Combine(BackupFolder, "до-восстановления-" + DateTime.Now.ToString("yyyyMMdd-HHmmssfff") + ".xml"));
            db.Transaction(() =>
            {
                foreach (var table in BackupTables.Reverse()) db.Execute("DELETE FROM " + table[0]);
                for (int i = 0; i < BackupTables.Length; i++)
                {
                    string[] definition = BackupTables[i];
                    string sql = "INSERT INTO " + definition[0] + "(" + string.Join(",", definition.Skip(1)) +
                        ") VALUES(" + string.Join(",", Enumerable.Repeat("?", definition.Length - 1)) + ")";
                    foreach (object[] row in tables[i]) db.Execute(sql, row);
                }
            });
        }

        private static object ReadBackupValue(XElement field)
        {
            if ((bool?)field.Attribute("null") == true) return null;
            switch (field.Name.LocalName)
            {
                case "image":
                    var image = Convert.FromBase64String(field.Value);
                    if (image.Length > 3 * 1024 * 1024) throw new ArgumentException("В копии есть изображение размером более 3 МБ.");
                    return image;
                case "password":
                    var password = Convert.FromBase64String(field.Value);
                    if (password.Length != 48) throw new ArgumentException("Некорректная запись пароля в копии базы.");
                    return password;
                case "id":
                case "role":
                case "category_id":
                case "stock":
                case "price":
                case "client_id":
                case "seller_id":
                case "status":
                case "discount":
                case "subtotal":
                case "total":
                case "order_id":
                case "product_id":
                case "quantity":
                    return long.Parse(field.Value, NumberStyles.None, CultureInfo.InvariantCulture);
                default:
                    return field.Value;
            }
        }
    }
}
