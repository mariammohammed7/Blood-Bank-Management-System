using System.Security.Claims;

namespace BloodBankApp.Endpoints;

public static class LookupEndpoints
{
    public static void Map(WebApplication app)
    {
        app.MapGet("/api/lookups/{name}", async (string name, Db db) =>
        {
            var query = name switch
            {
                "banks" => "Lookup_Banks", "managers" => "Lookup_Managers", "hospitals" => "Lookup_Hospitals",
                "suppliers" => "Lookup_Suppliers", "categories" => "Lookup_Categories",
                _ => throw new ApiException(404, "Unknown list.")
            };
            return Results.Ok(await db.QueryAsync(query));
        }).Authed();

        app.MapGet("/api/dashboard", async (HttpRequest req, ClaimsPrincipal user, Db db) =>
        {
            var u = CurrentUser.From(user);
            var bank = u.Scope(Qs.Int(req, "bank"));
            var overview = (await db.QueryAsync("Dash_Overview", new { bank, low = 1000 })).First();
            var stock = await db.QueryAsync("Stock_ByType", new { bank });
            return Results.Ok(new { overview, stock });
        }).For("Admin,Employee,Doctor");
    }
}
