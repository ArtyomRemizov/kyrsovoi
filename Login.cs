using System;
using System.Diagnostics;
using System.Drawing;
using System.Security.Cryptography;
using System.Windows.Forms;
using WinForm = System.Windows.Forms.Form;

namespace remizov_prac
{
    internal sealed class Login : WinForm
    {
        private readonly Store store;
        private readonly TextBox login = Ui.Text("", 30);
        private readonly TextBox password = Ui.Text("", 100);
        private readonly TextBox answer = Ui.Text("", 5);
        private readonly Label error = Ui.Label("", Ui.Small, Ui.Error);
        private readonly PictureBox challenge = new PictureBox { Size = new Size(160, 39), BackColor = Ui.Soft, Margin = new Padding(0, 0, 10, 0), AccessibleName = "Проверочный код" };
        private readonly Label challengeLabel = Ui.Label("Код с изображения");
        private readonly FlowLayoutPanel challengeRow = Ui.Flow();
        private readonly Stopwatch lockout = new Stopwatch();
        private readonly Timer timer = new Timer { Interval = 200 };
        private readonly Button submit;
        private readonly Button settings;
        private bool closing;
        private string code = "";
        public Account Account { get; private set; }

        public Login(Store store, string notice)
        {
            this.store = store;
            Text = Ui.AppName + " — вход";
            Icon = Ui.Logo;
            StartPosition = FormStartPosition.CenterScreen;
            ClientSize = new Size(460, 500);
            FormBorderStyle = FormBorderStyle.FixedSingle;
            MaximizeBox = false;
            MinimizeBox = false;
            ControlBox = false;
            Font = Ui.Normal;
            BackColor = Color.White;
            Padding = new Padding(32, 24, 32, 20);

            var host = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 12 };
            for (int i = 0; i < 10; i++) host.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            host.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            host.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            Controls.Add(host);
            var brand = Ui.Flow();
            var badge = new PictureBox { Width = 48, Height = 48, SizeMode = PictureBoxSizeMode.Zoom, Margin = new Padding(0, 0, 10, 0), Image = Ui.Logo?.ToBitmap() };
            brand.Controls.Add(badge);
            brand.Controls.Add(Ui.Label(Ui.AppName, Ui.Title));
            host.Controls.Add(brand, 0, 0);
            var description = Ui.Label("Учёт товаров и заказов магазина детской одежды", Ui.Normal, Ui.Muted);
            description.Margin = new Padding(0, 6, 0, 20);
            host.Controls.Add(description, 0, 1);
            host.Controls.Add(Ui.Label("Логин"), 0, 2);
            login.Dock = DockStyle.Top;
            login.AccessibleName = "Логин";
            host.Controls.Add(login, 0, 3);
            host.Controls.Add(Ui.Label("Пароль"), 0, 4);
            password.Dock = DockStyle.Top;
            password.AccessibleName = "Пароль";
            password.UseSystemPasswordChar = true;
            host.Controls.Add(password, 0, 5);
            host.Controls.Add(challengeLabel, 0, 6);
            answer.Width = 98;
            answer.Margin = new Padding(0, 6, 0, 0);
            answer.AccessibleName = "Код с изображения";
            answer.CharacterCasing = CharacterCasing.Upper;
            challenge.Paint += DrawChallenge;
            challengeRow.Controls.Add(challenge);
            challengeRow.Controls.Add(answer);
            host.Controls.Add(challengeRow, 0, 7);
            error.MaximumSize = new Size(385, 0);
            error.Text = notice;
            host.Controls.Add(error, 0, 8);

            var row = Ui.Flow();
            row.Margin = new Padding(0, 12, 0, 0);
            submit = Ui.Button("Войти", SignIn, true);
            row.Controls.Add(submit);
            settings = Ui.Button("Настройки MySQL", () => Finish(DialogResult.Ignore));
            row.Controls.Add(settings);
            row.Controls.Add(Ui.Button("Выход", () => Finish(DialogResult.Cancel)));
            host.Controls.Add(row, 0, 9);
            host.Controls.Add(Ui.Label("Автор  ·  " + Ui.Author, Ui.Small, Ui.Muted), 0, 11);
            AcceptButton = submit;
            Shown += (_, __) => login.Focus();
            ShowChallenge(false);
            timer.Tick += (_, __) => ShowLockout();
            Disposed += (_, __) => { timer.Dispose(); badge.Image?.Dispose(); };
            FormClosing += (_, e) =>
            {
                if (e.CloseReason == CloseReason.UserClosing && !closing) e.Cancel = true;
            };
        }

        private void SignIn()
        {
            if (lockout.IsRunning) return;
            try
            {
                bool hadChallenge = code.Length != 0;
                if (!hadChallenge || string.Equals(answer.Text.Trim(), code, StringComparison.OrdinalIgnoreCase))
                    Account = store.Authenticate(login.Text, password.Text);
                if (Account != null)
                {
                    Finish(DialogResult.OK);
                    return;
                }
                password.Clear();
                NewChallenge();
                ShowChallenge(true);
                if (hadChallenge)
                {
                    lockout.Restart();
                    submit.Enabled = false;
                    timer.Start();
                    ShowLockout();
                }
                else
                {
                    error.Text = "Неверный логин или пароль. При повторном входе введите код с изображения.";
                    password.Focus();
                }
            }
            catch (Exception ex) { error.Text = ex.Message; }
        }

        private void Finish(DialogResult result)
        {
            closing = true;
            DialogResult = result;
        }

        private void NewChallenge()
        {
            const string symbols = "23456789ABCDEFGHJKMNPQRSTUVWXYZ";
            using (var rng = RandomNumberGenerator.Create())
            {
                var values = new byte[5];
                rng.GetBytes(values);
                var letters = new char[values.Length];
                for (int i = 0; i < values.Length; i++) letters[i] = symbols[values[i] % symbols.Length];
                code = new string(letters);
            }
            answer.Clear();
            challenge.Invalidate();
        }

        private void ShowChallenge(bool visible)
        {
            settings.Enabled = !visible;
            challengeLabel.Visible = visible;
            challengeRow.Visible = visible;
        }

        private void ShowLockout()
        {
            int remaining = 10 - (int)lockout.Elapsed.TotalSeconds;
            if (remaining > 0)
            {
                error.Text = "Вход заблокирован. Следующая попытка через " + remaining + " сек.";
                return;
            }
            timer.Stop();
            lockout.Reset();
            submit.Enabled = true;
            error.Text = "Введите логин, пароль и новый код с изображения.";
            password.Focus();
        }

        private void DrawChallenge(object sender, PaintEventArgs e)
        {
            using (var pen = new Pen(Color.FromArgb(153, 198, 192), 1.3f))
            using (var font = new Font("Consolas", 18, FontStyle.Bold))
            using (var brush = new SolidBrush(Ui.Ink))
            {
                e.Graphics.DrawLine(pen, 4, 30, 154, 11);
                e.Graphics.DrawLine(pen, 6, 14, 147, 29);
                for (int i = 0; i < code.Length; i++)
                    e.Graphics.DrawString(code[i].ToString(), font, brush, 12 + i * 27, 4 + ((code[i] + i) % 7));
            }
        }
    }
}
