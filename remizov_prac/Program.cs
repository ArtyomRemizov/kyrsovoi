using System;
using System.Drawing;
using System.IO;
using System.Windows.Forms;

namespace remizov_prac
{
    internal static class Program
    {
        [STAThread]
        private static void Main()
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Ui.Logo = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
            string folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "KidsWardrobe");
            string config = Path.Combine(folder, "mysql.xml");
            var options = new DbOptions();
            Store store = null;
            string failed = "";
            try
            {
                options = DbOptions.Read(config);
                if (File.Exists(config) && options.Remember) store = new Store(options.ConnectionString(), folder);
            }
            catch (Exception ex) { failed = ex.Message; }

            if (store == null && !options.Connect(config, folder, out store, failed)) return;
            string notice = "";
            try
            {
                try { store.BackupDaily(); }
                catch (Exception ex) { notice = "Не удалось создать автоматическую копию. " + ex.Message; }

                while (true)
                {
                    using (var login = new Login(store, notice))
                    {
                        notice = "";
                        var result = login.ShowDialog();
                        if (result == DialogResult.Ignore)
                        {
                            if (options.Connect(config, folder, out Store replacement))
                            {
                                store.Dispose();
                                store = replacement;
                                try { store.BackupDaily(); }
                                catch (Exception ex) { notice = "Не удалось создать автоматическую копию. " + ex.Message; }
                            }
                            continue;
                        }
                        if (result != DialogResult.OK) return;
                        using (var desk = new Desk(store, login.Account))
                        {
                            if (desk.ShowDialog() != DialogResult.Retry) return;
                            notice = desk.LoginNotice;
                        }
                    }
                }
            }
            finally
            {
                store.Dispose();
                Ui.Logo?.Dispose();
            }
        }
    }
}
