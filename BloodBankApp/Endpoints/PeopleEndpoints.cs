using System.Security.Claims;

namespace BloodBankApp.Endpoints;

public static class PeopleEndpoints
{
    public static void Map(WebApplication app)
    {
        MapPatients(app);
        MapStaff(app);
        MapHospitals(app);
    }

    private static void MapPatients(WebApplication app)
    {
        var g = app.MapGroup("/api/patients");

        g.MapGet("", async (HttpRequest r, ClaimsPrincipal user, Db db) =>
            Results.Ok(await db.QueryAsync("Patient_List", new
            { bank = CurrentUser.From(user).Scope(Qs.Int(r, "bank")), search = Qs.Str(r, "search") }))
        ).For("Admin,Employee,Doctor");

        g.MapPost("", async (JsonElement body, ClaimsPrincipal user, Db db) =>
        {
            var (p, phones) = ReadPatient(new Input(body));
            CurrentUser.From(user).RequireBank((int)p["bloodbank_id"]!);
            await using var s = await db.OpenAsync();
            s.Begin();
            var id = await s.ScalarAsync<int>("Patient_Insert", p);
            await s.ReplaceListAsync("Patient_Phones_Delete", "Patient_Phones_Insert", id, phones);
            await s.CommitAsync();
            return Results.Ok(new { id });
        }).For("Admin,Employee,Doctor");

        g.MapPut("/{id:int}", async (int id, JsonElement body, ClaimsPrincipal user, Db db) =>
        {
            var u = CurrentUser.From(user);
            var current = await db.ScalarAsync<int?>("Patient_Bank", new { id }) ?? throw new ApiException(404, "Patient not found.");
            u.RequireBank(current);
            var (p, phones) = ReadPatient(new Input(body));
            u.RequireBank((int)p["bloodbank_id"]!);
            p["id"] = id;
            await using var s = await db.OpenAsync();
            s.Begin();
            await s.ExecAsync("Patient_Update", p);
            await s.ReplaceListAsync("Patient_Phones_Delete", "Patient_Phones_Insert", id, phones);
            await s.CommitAsync();
            return Results.Ok(new { ok = true });
        }).For("Admin,Employee,Doctor");

        g.MapDelete("/{id:int}", async (int id, ClaimsPrincipal user, Db db) =>
        {
            var current = await db.ScalarAsync<int?>("Patient_Bank", new { id }) ?? throw new ApiException(404, "Patient not found.");
            CurrentUser.From(user).RequireBank(current);
            await db.ExecAsync("Patient_Delete", new { id });
            return Results.Ok(new { ok = true });
        }).For("Admin,Employee");
    }

    private static (Dictionary<string, object?> p, List<string> phones) ReadPatient(Input i)
    {
        var dob = i.Date("date_of_birth");
        if (dob > DateTime.Today) throw new ApiException(400, "Date of birth cannot be in the future.");
        var p = new Dictionary<string, object?>
        {
            ["f_name"] = i.PersonName("f_name"), ["m_name"] = i.PersonName("m_name"), ["l_name"] = i.PersonName("l_name"),
            ["date_of_birth"] = dob, ["gender"] = i.OneOf("gender", Lists.Genders), ["weight"] = i.Dec("weight", 1, 400),
            ["email"] = i.Email("email"), ["city"] = i.Str("city", 50), ["area"] = i.Str("area", 50),
            ["zip_code"] = i.Str("zip_code", 50), ["allergy_test"] = i.OptStr("allergy_test"),
            ["bloodbank_id"] = i.Int("bloodbank_id", 1)
        };
        return (p, i.Phones("phones", required: true));
    }

    private record Kind(string P, bool Job, bool ManagerFk, bool BankFk);

    private static readonly Dictionary<string, Kind> Kinds = new()
    {
        ["employees"] = new("Emp", Job: true, ManagerFk: true, BankFk: false),
        ["doctors"] = new("Doc", Job: false, ManagerFk: true, BankFk: false),
        ["managers"] = new("Mgr", Job: true, ManagerFk: false, BankFk: true)
    };

    private static Kind KindOf(string kind) =>
        Kinds.TryGetValue(kind, out var k) ? k : throw new ApiException(404, "Unknown staff type.");

    private static void MapStaff(WebApplication app)
    {
        var g = app.MapGroup("/api/staff");

        g.MapGet("/{kind}", async (string kind, HttpRequest r, Db db) =>
            Results.Ok(await db.QueryAsync($"{KindOf(kind).P}_List", new { bank = Qs.Int(r, "bank"), search = Qs.Str(r, "search") }))
        ).For("Admin");

        g.MapPost("/{kind}", async (string kind, JsonElement body, Db db) =>
        {
            var k = KindOf(kind);
            var i = new Input(body);
            var p = ReadStaff(i, k);
            var phones = i.Phones("phones", required: true);
            var days = i.WorkingDays("working_days");
            await using var s = await db.OpenAsync();
            s.Begin();
            var id = await s.ScalarAsync<int>($"{k.P}_Insert", p);
            await s.ReplaceListAsync($"{k.P}_Phones_Delete", $"{k.P}_Phones_Insert", id, phones);
            await s.ReplaceListAsync($"{k.P}_Days_Delete", $"{k.P}_Days_Insert", id, days);
            await s.CommitAsync();
            return Results.Ok(new { id });
        }).For("Admin");

        g.MapPut("/{kind}/{id:int}", async (string kind, int id, JsonElement body, Db db) =>
        {
            var k = KindOf(kind);
            var i = new Input(body);
            var p = ReadStaff(i, k);
            p["id"] = id;
            var phones = i.Phones("phones", required: true);
            var days = i.WorkingDays("working_days");
            await using var s = await db.OpenAsync();
            s.Begin();
            if (await s.ExecAsync($"{k.P}_Update", p) == 0) throw new ApiException(404, "Record not found.");
            await s.ReplaceListAsync($"{k.P}_Phones_Delete", $"{k.P}_Phones_Insert", id, phones);
            await s.ReplaceListAsync($"{k.P}_Days_Delete", $"{k.P}_Days_Insert", id, days);
            await s.CommitAsync();
            return Results.Ok(new { ok = true });
        }).For("Admin");

        g.MapDelete("/{kind}/{id:int}", async (string kind, int id, Db db) =>
        {
            var k = KindOf(kind);
            await using var s = await db.OpenAsync();
            s.Begin();
            await s.ExecAsync($"{k.P}_DeleteAccount", new { id });     
            if (await s.ExecAsync($"{k.P}_Delete", new { id }) == 0) throw new ApiException(404, "Record not found.");
            await s.CommitAsync();
            return Results.Ok(new { ok = true });
        }).For("Admin");
    }

    private static Dictionary<string, object?> ReadStaff(Input i, Kind k)
    {
        var dob = i.Date("date_of_birth");
        if (dob > DateTime.Today.AddYears(-18)) throw new ApiException(400, "Staff must be at least 18 years old.");
        var p = new Dictionary<string, object?>
        {
            ["f_name"] = i.PersonName("f_name"), ["m_name"] = i.PersonName("m_name"), ["l_name"] = i.PersonName("l_name"),
            ["date_of_birth"] = dob, ["gender"] = i.OneOf("gender", Lists.Genders), ["email"] = i.Email("email"),
            ["city"] = i.Str("city", 50), ["area"] = i.Str("area", 50), ["zip_code"] = i.Str("zip_code", 50),
            ["salary"] = i.Dec("salary", 0, 10000000), ["experience_years"] = i.Int("experience_years", 0, 60),
            ["working_hours"] = i.Int("working_hours", 0, 80)
        };
        if (k.Job) p["job_title"] = i.Str("job_title", 50);
        if (k.ManagerFk) p["manager_id"] = i.Int("manager_id", 1);
        if (k.BankFk) p["bank_id"] = i.Int("bank_id", 1);
        return p;
    }

    private static void MapHospitals(WebApplication app)
    {
        var g = app.MapGroup("/api/hospitals");

        g.MapGet("", async (HttpRequest r, Db db) =>
            Results.Ok(await db.QueryAsync("Hosp_List", new { id = (int?)null, search = Qs.Str(r, "search") }))
        ).For("Admin,Employee");

        g.MapPost("", async (JsonElement body, Db db) =>
        {
            var i = new Input(body);
            var phones = i.Phones("phones", required: true);
            await using var s = await db.OpenAsync();
            s.Begin();
            var id = await s.ScalarAsync<int>("Hosp_Insert", ReadHospital(i));
            await s.ReplaceListAsync("Hosp_Phones_Delete", "Hosp_Phones_Insert", id, phones);
            await s.CommitAsync();
            return Results.Ok(new { id });
        }).For("Admin");

        g.MapPut("/{id:int}", async (int id, JsonElement body, Db db) =>
        {
            await SaveHospital(db, new Input(body), id);
            return Results.Ok(new { ok = true });
        }).For("Admin");

        g.MapDelete("/{id:int}", async (int id, Db db) =>
        {
            await using var s = await db.OpenAsync();
            s.Begin();
            await s.ExecAsync("Hosp_DeleteAccount", new { id });
            if (await s.ExecAsync("Hosp_Delete", new { id }) == 0) throw new ApiException(404, "Hospital not found.");
            await s.CommitAsync();
            return Results.Ok(new { ok = true });
        }).For("Admin");
    }

    private static Dictionary<string, object?> ReadHospital(Input i) => new()
    {
        ["hospital_name"] = i.Str("hospital_name"), ["email"] = i.Email("email"), ["city"] = i.Str("city", 50),
        ["area"] = i.Str("area", 50), ["zip_code"] = i.Str("zip_code", 50)
    };

    public static async Task SaveHospital(Db db, Input i, int id)
    {
        var p = ReadHospital(i);
        p["id"] = id;
        var phones = i.Phones("phones", required: true);
        await using var s = await db.OpenAsync();
        s.Begin();
        if (await s.ExecAsync("Hosp_Update", p) == 0) throw new ApiException(404, "Hospital not found.");
        await s.ReplaceListAsync("Hosp_Phones_Delete", "Hosp_Phones_Insert", id, phones);
        await s.CommitAsync();
    }
}
