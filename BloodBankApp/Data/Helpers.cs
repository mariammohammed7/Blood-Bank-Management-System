using Microsoft.AspNetCore.Authorization;

namespace BloodBankApp.Data;

public static class Lists
{
    public static readonly string[] BloodTypes = { "A+", "A-", "B+", "B-", "AB+", "AB-", "O+", "O-" };
    public static readonly string[] Genders = { "Male", "Female" };
}

public static class Qs
{
    public static int? Int(HttpRequest r, string key) => int.TryParse(r.Query[key], out var n) ? n : null;

    public static string? Str(HttpRequest r, string key)
    {
        var s = r.Query[key].ToString();
        return string.IsNullOrWhiteSpace(s) ? null : s.Trim();
    }

    public static DateTime? Date(HttpRequest r, string key) =>
        DateTime.TryParseExact(r.Query[key], "yyyy-MM-dd", null, System.Globalization.DateTimeStyles.None, out var d) ? d : null;
}

public static class RouteExtensions
{
    public static RouteHandlerBuilder For(this RouteHandlerBuilder b, string roles) =>
        b.RequireAuthorization(new AuthorizeAttribute { Roles = roles });

    public static RouteHandlerBuilder Authed(this RouteHandlerBuilder b) => b.RequireAuthorization();
}

public static class SessionExtensions
{
    public static async Task ReplaceListAsync(this DbSession s, string deleteQuery, string insertQuery, int id, IEnumerable<string> values)
    {
        await s.ExecAsync(deleteQuery, new { id });
        foreach (var v in values) await s.ExecAsync(insertQuery, new { id, value = v });
    }
}
