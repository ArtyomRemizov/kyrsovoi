using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Windows.Forms;
using System.Xml.Linq;
using MySql.Data.MySqlClient;

namespace remizov_prac
{
    internal sealed class DbOptions
    {
        public string Host = "127.0.0.1";
        public uint Port = 3306;
        public string Schema = "kids_clothing";
        public string User = "kids_app";
        public string Password = "";
        public bool Remember = true;

        public string ConnectionString()
        {
            bool local = Host == "localhost" || Host == "127.0.0.1" || Host == "::1";
            return new MySqlConnectionStringBuilder
            {
                Server = Host, Port = Port, Database = Schema, UserID = User, Password = Password,
                SslMode = local ? MySqlSslMode.Preferred : MySqlSslMode.VerifyFull,
                AllowPublicKeyRetrieval = local, CharacterSet = "utf8mb4", ConnectionTimeout = 5, Pooling = false
            }.ConnectionString;
        }

        public static DbOptions Read(string file)
        {
            var options = new DbOptions();
            if (!File.Exists(file)) return options;
            XElement xml = XElement.Load(file);
            options.Host = (string)xml.Element("server") ?? options.Host;
            options.Port = (uint?)xml.Element("port") ?? options.Port;
            if (options.Port < 1 || options.Port > 65535) options.Port = 3306;
            options.Schema = (string)xml.Element("database") ?? options.Schema;
            options.User = (string)xml.Element("user") ?? options.User;
            string password = (string)xml.Element("password") ?? "";
            options.Remember = password.Length > 0;
            if (options.Remember)
                options.Password = Encoding.UTF8.GetString(ProtectedData.Unprotect(Convert.FromBase64String(password), null, DataProtectionScope.CurrentUser));
            return options;
        }

        public void Save(string file)
        {
            string secret = Remember
                ? Convert.ToBase64String(ProtectedData.Protect(Encoding.UTF8.GetBytes(Password), null, DataProtectionScope.CurrentUser))
                : "";
            Directory.CreateDirectory(Path.GetDirectoryName(file));
            new XElement("MySql",
                new XElement("server", Host), new XElement("port", Port), new XElement("database", Schema),
                new XElement("user", User), new XElement("password", secret)).Save(file);
        }

        public bool Connect(string configFile, string folder, out Store store, string error = "")
        {
            Store connected = null;
            var host = Ui.Text(Host, 253);
            var port = Ui.Number(Port, 65535, 1);
            var schema = Ui.Text(Schema, 64);
            var user = Ui.Text(User, 64);
            var password = Ui.Text(Password, 256);
            password.UseSystemPasswordChar = true;
            var remember = new CheckBox { Text = "Запомнить пароль для этого пользователя Windows", Checked = Remember, AutoSize = true };
            using (var dialog = new Editor("Подключение к MySQL", "Подключить", () =>
            {
                if (host.Text.Trim().Length == 0 || schema.Text.Trim().Length == 0 || user.Text.Trim().Length == 0)
                    throw new ArgumentException("Укажите адрес сервера, название базы и пользователя MySQL.");
                var next = new DbOptions
                {
                    Host = host.Text.Trim(), Port = (uint)port.Value, Schema = schema.Text.Trim(),
                    User = user.Text.Trim(), Password = password.Text, Remember = remember.Checked
                };
                Store candidate = new Store(next.ConnectionString(), folder);
                try { next.Save(configFile); }
                catch { candidate.Dispose(); throw; }
                connected = candidate;
                Host = next.Host;
                Port = next.Port;
                Schema = next.Schema;
                User = next.User;
                Password = next.Password;
                Remember = next.Remember;
            }, 570))
            {
                dialog.AddWide(Ui.Label("Укажите учётные данные MySQL для базы магазина.", Ui.Small, Ui.Muted));
                dialog.Add("Сервер", host);
                dialog.Add("Порт", port);
                dialog.Add("База данных", schema);
                dialog.Add("Пользователь MySQL", user);
                dialog.Add("Пароль MySQL", password);
                dialog.AddWide(remember);
                dialog.SetError(error);
                dialog.ShowDialog();
            }
            store = connected;
            return store != null;
        }
    }
}
