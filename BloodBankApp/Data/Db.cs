using System.Data;
using Microsoft.Data.SqlClient;

namespace BloodBankApp.Data;


public class Db
{
    private readonly string _connectionString;
    private readonly SqlStore _sql;

    public Db(IConfiguration config, SqlStore sql)
    {
        _connectionString = config.GetConnectionString("BloodBank")
            ?? throw new InvalidOperationException("Connection string 'BloodBank' is missing in appsettings.json");
        _sql = sql;
    }

    public async Task<DbSession> OpenAsync()
    {
        var con = new SqlConnection(_connectionString);
        await con.OpenAsync();
        return new DbSession(con, _sql);
    }

    public async Task<List<Row>> QueryAsync(string name, object? p = null)
    { await using var s = await OpenAsync(); return await s.QueryAsync(name, p); }

    public async Task<int> ExecAsync(string name, object? p = null)
    { await using var s = await OpenAsync(); return await s.ExecAsync(name, p); }

    public async Task<T?> ScalarAsync<T>(string name, object? p = null)
    { await using var s = await OpenAsync(); return await s.ScalarAsync<T>(name, p); }
}

public class DbSession : IAsyncDisposable
{
    private readonly SqlConnection _con;
    private readonly SqlStore _sql;
    private SqlTransaction? _tx;

    public DbSession(SqlConnection con, SqlStore sql) { _con = con; _sql = sql; }

    public void Begin() => _tx = _con.BeginTransaction();
    public async Task CommitAsync() { if (_tx != null) { await _tx.CommitAsync(); _tx = null; } }

    private SqlCommand Make(string name, object? p)
    {
        var cmd = new SqlCommand(_sql[name], _con);
        if (_tx != null) cmd.Transaction = _tx;

        if (p != null)
        {
            IEnumerable<KeyValuePair<string, object?>> pairs = p is IDictionary<string, object?> d
                ? d
                : p.GetType().GetProperties().Select(x => new KeyValuePair<string, object?>(x.Name, x.GetValue(p)));
            foreach (var kv in pairs)
                cmd.Parameters.AddWithValue("@" + kv.Key, kv.Value ?? DBNull.Value);
        }
        return cmd;
    }

    public async Task<List<Row>> QueryAsync(string name, object? p = null)
    {
        using var cmd = Make(name, p);
        await using var reader = await cmd.ExecuteReaderAsync();
        var rows = new List<Row>();
        while (await reader.ReadAsync())
        {
            var row = new Row();
            for (int i = 0; i < reader.FieldCount; i++)
                row[reader.GetName(i)] = Convert(reader.GetValue(i), reader.GetDataTypeName(i));
            rows.Add(row);
        }
        return rows;
    }

    public async Task<int> ExecAsync(string name, object? p = null)
    {
        using var cmd = Make(name, p);
        return await cmd.ExecuteNonQueryAsync();
    }

    public async Task<T?> ScalarAsync<T>(string name, object? p = null)
    {
        using var cmd = Make(name, p);
        var value = await cmd.ExecuteScalarAsync();
        if (value == null || value is DBNull) return default;
        return (T)System.Convert.ChangeType(value, Nullable.GetUnderlyingType(typeof(T)) ?? typeof(T));
    }

    private static object? Convert(object value, string sqlType)
    {
        if (value is DBNull) return null;
        return value switch
        {
            DateTime dt when sqlType == "date" => dt.ToString("yyyy-MM-dd"),
            DateTime dt => dt.ToString("yyyy-MM-dd HH:mm"),
            TimeSpan ts => ts.ToString(@"hh\:mm"),
            _ => value
        };
    }

    public async ValueTask DisposeAsync() => await _con.DisposeAsync();
}
