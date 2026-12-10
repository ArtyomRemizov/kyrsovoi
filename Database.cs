using System;
using System.Collections.Generic;
using System.Data;
using System.Globalization;
using System.Text.RegularExpressions;
using MySql.Data.MySqlClient;

namespace remizov_prac
{
    internal sealed class Row : Dictionary<string, object>
    {
        public int Number(string name) => Convert.ToInt32(this[name], CultureInfo.InvariantCulture);
        public string Text(string name) => this[name] is DateTime date ? Store.Iso(date) : Convert.ToString(this[name], CultureInfo.InvariantCulture);
        public byte[] Bytes(string name) => this[name] as byte[];
    }

    internal sealed class Database : IDisposable
    {
        private readonly MySqlConnection connection;
        private MySqlTransaction transaction;
        public long LastId { get; private set; }

        public Database(string connectionString)
        {
            connection = new MySqlConnection(connectionString);
            try { connection.Open(); }
            catch { connection.Dispose(); throw; }
        }

        public int Execute(string sql, params object[] args)
        {
            using (var command = Command(sql, args))
            {
                int affected = command.ExecuteNonQuery();
                LastId = command.LastInsertedId;
                return affected;
            }
        }

        public List<Row> Query(string sql, params object[] args)
        {
            using (var command = Command(sql, args))
            using (var reader = command.ExecuteReader())
            {
                var rows = new List<Row>();
                while (reader.Read())
                {
                    var row = new Row();
                    for (int i = 0; i < reader.FieldCount; i++)
                        row.Add(reader.GetName(i), reader.IsDBNull(i) ? null : reader.GetValue(i));
                    rows.Add(row);
                }
                return rows;
            }
        }

        private MySqlCommand Command(string sql, object[] args)
        {
            if (connection.State == ConnectionState.Closed && transaction == null) connection.Open();
            int index = 0;
            string parameterized = Regex.Replace(sql, @"\?", _ => "@p" + index++);
            if (index != args.Length) throw new ArgumentException("Неверное количество параметров запроса.");
            var command = new MySqlCommand(parameterized, connection, transaction);
            for (int i = 0; i < args.Length; i++)
                command.Parameters.AddWithValue("@p" + i, args[i] ?? DBNull.Value);
            return command;
        }

        public void Transaction(Action action)
        {
            if (connection.State == ConnectionState.Closed) connection.Open();
            using (var active = connection.BeginTransaction(IsolationLevel.RepeatableRead))
            {
                transaction = active;
                try
                {
                    action();
                    active.Commit();
                }
                finally
                {
                    transaction = null;
                }
            }
        }

        public void Dispose() => connection.Dispose();
    }

}
