using System.Security.Claims;

namespace BloodBankApp.Endpoints;

public static class OperationsEndpoints
{
    public static void Map(WebApplication app)
    {
        MapBanks(app);
        MapCampaigns(app);
        MapSuppliers(app);
        MapSupplies(app);
        MapMachines(app);
    }

    private static void MapBanks(WebApplication app)
    {
        var g = app.MapGroup("/api/banks");

        g.MapGet("", async (Db db) => Results.Ok(await db.QueryAsync("Bank_List"))).For("Admin");

        g.MapPost("", async (JsonElement body, Db db) =>
        {
            var i = new Input(body);
            var email = i.Email("email");
            var phones = i.Phones("phones", required: true);
            await using var s = await db.OpenAsync();
            s.Begin();
            var id = await s.ScalarAsync<int>("Bank_Insert", new { email });
            await s.ReplaceListAsync("Bank_Phones_Delete", "Bank_Phones_Insert", id, phones);
            await s.CommitAsync();
            return Results.Ok(new { id });
        }).For("Admin");

        g.MapPut("/{id:int}", async (int id, JsonElement body, Db db) =>
        {
            var i = new Input(body);
            var email = i.Email("email");
            var phones = i.Phones("phones", required: true);
            await using var s = await db.OpenAsync();
            s.Begin();
            if (await s.ExecAsync("Bank_Update", new { id, email }) == 0) throw new ApiException(404, "Blood bank not found.");
            await s.ReplaceListAsync("Bank_Phones_Delete", "Bank_Phones_Insert", id, phones);
            await s.CommitAsync();
            return Results.Ok(new { ok = true });
        }).For("Admin");

        g.MapDelete("/{id:int}", async (int id, Db db) =>
        {
            await db.ExecAsync("Bank_Delete", new { id });
            return Results.Ok(new { ok = true });
        }).For("Admin");

        var br = app.MapGroup("/api/branches");

        br.MapGet("", async (HttpRequest r, Db db) =>
            Results.Ok(await db.QueryAsync("Branch_List", new { bank = Qs.Int(r, "bank") }))
        ).For("Admin");

        br.MapPost("", async (JsonElement body, Db db) =>
        {
            var i = new Input(body);
            var bank = i.Int("bank_id", 1);
            var locations = i.TextList("locations");
            var areas = i.TextList("service_areas");
            if (locations.Count == 0) throw new ApiException(400, "Enter at least one location.");
            await using var s = await db.OpenAsync();
            s.Begin();
            var no = await s.ScalarAsync<int>("Branch_NextNo", new { bank });
            await s.ExecAsync("Branch_Insert", new { branch_no = no, bank });
            foreach (var l in locations) await s.ExecAsync("Branch_Location_Insert", new { branch_no = no, bank, value = l });
            foreach (var a in areas) await s.ExecAsync("Branch_Area_Insert", new { branch_no = no, bank, value = a });
            await s.CommitAsync();
            return Results.Ok(new { branch_no = no });
        }).For("Admin");

        br.MapDelete("/{bank:int}/{branch:int}", async (int bank, int branch, Db db) =>
        {
            await db.ExecAsync("Branch_Delete", new { branch_no = branch, bank });
            return Results.Ok(new { ok = true });
        }).For("Admin");
    }

    private static void MapCampaigns(WebApplication app)
    {
        var g = app.MapGroup("/api/campaigns");

        g.MapGet("", async (HttpRequest r, ClaimsPrincipal user, Db db) =>
            Results.Ok(await db.QueryAsync("Camp_List", new
            { bank = CurrentUser.From(user).Scope(Qs.Int(r, "bank")), state = Qs.Str(r, "state") }))
        ).For("Admin,Employee,Doctor");

        g.MapGet("/open", async (Db db) => Results.Ok(await db.QueryAsync("Camp_Open"))).Authed();

        g.MapPost("", async (JsonElement body, Db db) =>
        {
            var p = ReadCampaign(new Input(body));
            await using var s = await db.OpenAsync();
            s.Begin();
            var id = await s.ScalarAsync<int>("Camp_Insert", p);
            await s.ExecAsync("Market_Insert", new { id, bank_id = p["bank_id"] });   
            await s.CommitAsync();
            return Results.Ok(new { id });
        }).For("Admin");

        g.MapPut("/{id:int}", async (int id, JsonElement body, Db db) =>
        {
            var p = ReadCampaign(new Input(body));
            p["id"] = id;
            await using var s = await db.OpenAsync();
            s.Begin();
            if (await s.ExecAsync("Camp_Update", p) == 0) throw new ApiException(404, "Campaign not found.");
            await s.ExecAsync("Market_Update", new { id, bank_id = p["bank_id"] });
            await s.CommitAsync();
            return Results.Ok(new { ok = true });
        }).For("Admin");

        g.MapDelete("/{id:int}", async (int id, Db db) =>
        {
            await db.ExecAsync("Camp_Delete", new { id });
            return Results.Ok(new { ok = true });
        }).For("Admin");

        g.MapPost("/refresh", async (Db db) => Results.Ok(new { updated = await db.ExecAsync("Camp_RefreshStates") })).For("Admin");
    }

    private static Dictionary<string, object?> ReadCampaign(Input i)
    {
        var start = i.Date("start_date");
        var end = i.Date("end_date");
        if (end < start) throw new ApiException(400, "The end date cannot be before the start date.");
        return new Dictionary<string, object?>
        {
            ["campaign_name"] = i.Str("campaign_name", 200), ["start_date"] = start, ["end_date"] = end,
            ["budget"] = i.Dec("budget", 0, 1000000000), ["target_location"] = i.Str("target_location", 150),
            ["state"] = i.OneOf("state", "Planned", "Active", "Completed", "Cancelled"), ["bank_id"] = i.Int("bank_id", 1)
        };
    }

    private static void MapSuppliers(WebApplication app)
    {
        var g = app.MapGroup("/api/suppliers");

        g.MapGet("", async (HttpRequest r, Db db) =>
            Results.Ok(await db.QueryAsync("Sup_List", new { search = Qs.Str(r, "search") }))
        ).For("Admin,Employee");

        g.MapPost("", async (JsonElement body, Db db) =>
        {
            var i = new Input(body);
            var p = ReadSupplier(i);
            var phones = i.Phones("phones", required: true);
            await using var s = await db.OpenAsync();
            s.Begin();
            var id = await s.ScalarAsync<int>("Sup_Insert", p);
            await s.ReplaceListAsync("Sup_Phones_Delete", "Sup_Phones_Insert", id, phones);
            await s.CommitAsync();
            return Results.Ok(new { id });
        }).For("Admin");

        g.MapPut("/{id:int}", async (int id, JsonElement body, Db db) =>
        {
            var i = new Input(body);
            var p = ReadSupplier(i);
            p["id"] = id;
            var phones = i.Phones("phones", required: true);
            await using var s = await db.OpenAsync();
            s.Begin();
            if (await s.ExecAsync("Sup_Update", p) == 0) throw new ApiException(404, "Supplier not found.");
            await s.ReplaceListAsync("Sup_Phones_Delete", "Sup_Phones_Insert", id, phones);
            await s.CommitAsync();
            return Results.Ok(new { ok = true });
        }).For("Admin");

        g.MapDelete("/{id:int}", async (int id, Db db) =>
        {
            await db.ExecAsync("Sup_Delete", new { id });   
            return Results.Ok(new { ok = true });
        }).For("Admin");
    }

    private static Dictionary<string, object?> ReadSupplier(Input i) => new()
    {
        ["supplier_name"] = i.Str("supplier_name"), ["email"] = i.Email("email"), ["city"] = i.Str("city", 50),
        ["area"] = i.Str("area", 50), ["zip_code"] = i.Str("zip_code", 50)
    };

    private static void MapSupplies(WebApplication app)
    {
        var g = app.MapGroup("/api/supplies");

        g.MapGet("", async (HttpRequest r, ClaimsPrincipal user, Db db) =>
            Results.Ok(await db.QueryAsync("Supply_List", new
            {
                bank = CurrentUser.From(user).Scope(Qs.Int(r, "bank")), category = Qs.Str(r, "category"), search = Qs.Str(r, "search")
            }))
        ).For("Admin,Employee");

        g.MapPost("", async (JsonElement body, ClaimsPrincipal user, Db db) =>
        {
            var p = ReadSupply(new Input(body));
            CurrentUser.From(user).RequireBank((int)p["bank_id"]!);
            return Results.Ok(new { id = await db.ScalarAsync<int>("Supply_Insert", p) });
        }).For("Admin,Employee");

        g.MapPut("/{id:int}", async (int id, JsonElement body, ClaimsPrincipal user, Db db) =>
        {
            var u = CurrentUser.From(user);
            u.RequireBank(await db.ScalarAsync<int?>("Supply_Bank", new { id }) ?? throw new ApiException(404, "Item not found."));
            var p = ReadSupply(new Input(body));
            u.RequireBank((int)p["bank_id"]!);
            p["id"] = id;
            await db.ExecAsync("Supply_Update", p);
            return Results.Ok(new { ok = true });
        }).For("Admin,Employee");

        g.MapPut("/{id:int}/restock", async (int id, JsonElement body, ClaimsPrincipal user, Db db) =>
        {
            CurrentUser.From(user).RequireBank(await db.ScalarAsync<int?>("Supply_Bank", new { id }) ?? throw new ApiException(404, "Item not found."));
            await db.ExecAsync("Supply_Restock", new { id, qty = new Input(body).Int("qty", 1, 100000) });
            return Results.Ok(new { ok = true });
        }).For("Admin,Employee");

        g.MapDelete("/{id:int}", async (int id, Db db) =>
        {
            await db.ExecAsync("Supply_Delete", new { id });
            return Results.Ok(new { ok = true });
        }).For("Admin");
    }

    private static Dictionary<string, object?> ReadSupply(Input i) => new()
    {
        ["supplies_name"] = i.Str("supplies_name"), ["email"] = i.Email("email"), ["city"] = i.Str("city", 50),
        ["area"] = i.Str("area", 50), ["zip_code"] = i.Str("zip_code", 50), ["cost"] = i.Dec("cost", 0, 10000000),
        ["quantity"] = i.Int("quantity", 0, 10000000), ["expiry_date"] = i.Date("expiry_date"),
        ["category"] = i.Str("category", 50), ["bank_id"] = i.Int("bank_id", 1), ["supplier_id"] = i.Int("supplier_id", 1)
    };

    private static void MapMachines(WebApplication app)
    {
        var g = app.MapGroup("/api/machines");

        g.MapGet("", async (HttpRequest r, ClaimsPrincipal user, Db db) =>
            Results.Ok(await db.QueryAsync("Mach_List", new
            { bank = CurrentUser.From(user).Scope(Qs.Int(r, "bank")), status = Qs.Str(r, "status") }))
        ).For("Admin,Employee");

        g.MapPost("", async (JsonElement body, Db db) =>
            Results.Ok(new { id = await db.ScalarAsync<int>("Mach_Insert", ReadMachine(new Input(body))) })
        ).For("Admin");

        g.MapPut("/{id:int}", async (int id, JsonElement body, Db db) =>
        {
            var p = ReadMachine(new Input(body));
            p["id"] = id;
            if (await db.ExecAsync("Mach_Update", p) == 0) throw new ApiException(404, "Machine not found.");
            return Results.Ok(new { ok = true });
        }).For("Admin");

        g.MapPut("/{id:int}/status", async (int id, JsonElement body, ClaimsPrincipal user, Db db) =>
        {
            CurrentUser.From(user).RequireBank(await db.ScalarAsync<int?>("Mach_Bank", new { id }) ?? throw new ApiException(404, "Machine not found."));
            await db.ExecAsync("Mach_SetStatus", new { id, status = new Input(body).OneOf("status", "Working", "Under Maintenance", "Out of service") });
            return Results.Ok(new { ok = true });
        }).For("Admin,Employee");

        g.MapDelete("/{id:int}", async (int id, Db db) =>
        {
            await db.ExecAsync("Mach_Delete", new { id });
            return Results.Ok(new { ok = true });
        }).For("Admin");
    }

    private static Dictionary<string, object?> ReadMachine(Input i)
    {
        var bought = i.Date("purchase_date");
        if (bought > DateTime.Today) throw new ApiException(400, "The purchase date cannot be in the future.");
        return new Dictionary<string, object?>
        {
            ["machine_name"] = i.Str("machine_name"), ["model"] = i.OptStr("model", 100), ["purchase_date"] = bought,
            ["purchase_cost"] = i.Dec("purchase_cost", 0, 10000000),
            ["status"] = i.OneOf("status", "Working", "Under Maintenance", "Out of service"),
            ["life_cycle"] = i.Int("life_cycle", 1, 50), ["bank_id"] = i.Int("bank_id", 1)
        };
    }
}
