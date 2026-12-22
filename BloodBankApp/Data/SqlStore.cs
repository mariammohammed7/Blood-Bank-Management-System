using System.Text.RegularExpressions;

namespace BloodBankApp.Data;


public class SqlStore
{
    private readonly Dictionary<string, string> _queries = new(StringComparer.OrdinalIgnoreCase);

    public SqlStore(IWebHostEnvironment env)
    {
        var path = Path.Combine(AppContext.BaseDirectory, "Sql", "queries.sql");
        if (!File.Exists(path)) path = Path.Combine(env.ContentRootPath, "Sql", "queries.sql");

        var text = File.ReadAllText(path);
        var parts = Regex.Split(text, @"^-- name:[ \t]*(\w+)[ \t]*\r?$", RegexOptions.Multiline);
        for (int i = 1; i + 1 < parts.Length; i += 2)
            _queries[parts[i]] = parts[i + 1].Trim();
    }

    public string this[string name] =>
        _queries.TryGetValue(name, out var sql)
            ? sql
            : throw new InvalidOperationException($"Query '{name}' was not found in Sql/queries.sql");
}
