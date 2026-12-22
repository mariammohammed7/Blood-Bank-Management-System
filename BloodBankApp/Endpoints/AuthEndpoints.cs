using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.Data.SqlClient;

namespace BloodBankApp.Endpoints;

public static class AuthEndpoints
{
    public static void Map(WebApplication app)
    {
        var auth = app.MapGroup("/api/auth");

        auth.MapPost("/login", async (JsonElement body, Db db, HttpContext ctx) =>
        {
            var i = new Input(body);
            var username = i.Str("username", 50);
            var password = i.Str("password", 100);

            var acc = (await db.QueryAsync("Auth_GetByUsername", new { username })).FirstOrDefault();
            if (acc == null || !PasswordHasher.Verify(password, (string)acc["Password_Hash"]!))
                throw new ApiException(401, "Wrong username or password.");
            if (!(bool)acc["Is_Active"]!)
                throw new ApiException(403, "This account is disabled. Please contact an administrator.");

            var role = (string)acc["Role"]!;
            var linked = Convert.ToInt32(acc[role switch
            {
                "Admin" => "Manager_ID", "Employee" => "Employee_ID", "Doctor" => "Doctor_ID",
                "Hospital" => "Hospital_ID", _ => "Donor_ID"
            }]);
            return Results.Ok(await StartSession(ctx, db, Convert.ToInt32(acc["Account_ID"]), (string)acc["Username"]!, role, linked));
        });

        auth.MapPost("/logout", async (HttpContext ctx) =>
        {
            await ctx.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
            return Results.Ok(new { ok = true });
        });

        auth.MapGet("/me", async (ClaimsPrincipal user, Db db) =>
        {
            var u = CurrentUser.From(user);
            return Results.Ok(await Describe(db, u.AccountId, u.Username, u.Role, u.BankId));
        }).Authed();

        auth.MapPost("/signup/donor", async (JsonElement body, Db db, HttpContext ctx) =>
        {
            var i = new Input(body);
            var (username, password) = ReadCredentials(i);
            await using var s = await db.OpenAsync();
            var donorId = await s.ScalarAsync<int>("Auth_NextDonorId");
            int accountId;
            try
            {
                accountId = await s.ScalarAsync<int>("Acct_Insert", AccountParams(username, password, "Donor", donor: donorId));
            }
            catch (SqlException e) when (e.Number is 2627 or 2601) { throw new ApiException(409, "That username is already taken."); }
            return Results.Ok(await StartSession(ctx, db, accountId, username, "Donor", donorId));
        });

        auth.MapPost("/signup/hospital", async (JsonElement body, Db db, HttpContext ctx) =>
        {
            var i = new Input(body);
            var (username, password) = ReadCredentials(i);
            var hospital = new
            {
                hospital_name = i.Str("hospital_name"), email = i.Email("email"), city = i.Str("city", 50),
                area = i.Str("area", 50), zip_code = i.Str("zip_code", 50)
            };
            var phones = i.Phones("phones", required: true);

            await using var s = await db.OpenAsync();
            s.Begin();
            int hospitalId, accountId;
            try
            {
                hospitalId = await s.ScalarAsync<int>("Hosp_Insert", hospital);
                foreach (var phone in phones) await s.ExecAsync("Hosp_Phones_Insert", new { id = hospitalId, value = phone });
                accountId = await s.ScalarAsync<int>("Acct_Insert", AccountParams(username, password, "Hospital", hospital: hospitalId));
                await s.CommitAsync();
            }
            catch (SqlException e) when (e.Number is 2627 or 2601)
            { throw new ApiException(409, "That username or hospital email is already registered."); }
            return Results.Ok(await StartSession(ctx, db, accountId, username, "Hospital", hospitalId));
        });

        auth.MapPost("/change-password", async (JsonElement body, ClaimsPrincipal user, Db db) =>
        {
            var u = CurrentUser.From(user);
            var i = new Input(body);
            var current = i.Str("current_password", 100);
            var next = i.Str("new_password", 100);
            PasswordHasher.CheckStrength(next);

            var stored = await db.ScalarAsync<string>("Auth_GetHash", new { id = u.AccountId });
            if (stored == null || !PasswordHasher.Verify(current, stored)) throw new ApiException(400, "Your current password is not correct.");
            await db.ExecAsync("Acct_UpdatePassword", new { id = u.AccountId, hash = PasswordHasher.Hash(next) });
            return Results.Ok(new { ok = true });
        }).Authed();

        var acct = app.MapGroup("/api/accounts");

        acct.MapGet("", async (Db db) => Results.Ok(await db.QueryAsync("Acct_List", new { id = (int?)null }))).For("Admin");

        acct.MapGet("/linkable/{role}", async (string role, Db db) =>
        {
            var query = role switch
            {
                "Admin" => "Link_Managers", "Employee" => "Link_Employees", "Doctor" => "Link_Doctors",
                "Hospital" => "Link_Hospitals", "Donor" => "Link_Donors", _ => throw new ApiException(400, "Unknown role.")
            };
            return Results.Ok(await db.QueryAsync(query));
        }).For("Admin");

        acct.MapPost("", async (JsonElement body, Db db) =>
        {
            var i = new Input(body);
            var (username, password) = ReadCredentials(i);
            var role = i.OneOf("role", "Admin", "Employee", "Doctor", "Hospital", "Donor");
            var linked = i.Int("linked_id", 1);
            var p = role switch
            {
                "Admin" => AccountParams(username, password, role, manager: linked),
                "Employee" => AccountParams(username, password, role, employee: linked),
                "Doctor" => AccountParams(username, password, role, doctor: linked),
                "Hospital" => AccountParams(username, password, role, hospital: linked),
                _ => AccountParams(username, password, role, donor: linked)
            };
            try { await db.ScalarAsync<int>("Acct_Insert", p); }
            catch (SqlException e) when (e.Number is 2627 or 2601)
            { throw new ApiException(409, "That username is taken, or this person already has an account."); }
            catch (SqlException e) when (e.Number == 547)
            { throw new ApiException(400, "The selected person does not exist."); }
            return Results.Ok(new { ok = true });
        }).For("Admin");

        acct.MapPut("/{id:int}/active", async (int id, JsonElement body, ClaimsPrincipal user, Db db) =>
        {
            var active = new Input(body).OneOf("active", "true", "false") == "true";
            if (id == CurrentUser.From(user).AccountId && !active) throw new ApiException(400, "You cannot disable your own account.");
            await db.ExecAsync("Acct_SetActive", new { id, active });
            return Results.Ok(new { ok = true });
        }).For("Admin");

        acct.MapDelete("/{id:int}", async (int id, ClaimsPrincipal user, Db db) =>
        {
            if (id == CurrentUser.From(user).AccountId) throw new ApiException(400, "You cannot delete your own account.");
            await db.ExecAsync("Acct_Delete", new { id });
            return Results.Ok(new { ok = true });
        }).For("Admin");
    }

    private static (string username, string password) ReadCredentials(Input i)
    {
        var username = i.Str("username", 50);
        if (username.Length < 3 || !System.Text.RegularExpressions.Regex.IsMatch(username, @"^[A-Za-z0-9_.-]+$"))
            throw new ApiException(400, "Username must be at least 3 characters: letters, digits, dot, dash or underscore.");
        var password = i.Str("password", 100);
        PasswordHasher.CheckStrength(password);
        return (username, password);
    }

    private static object AccountParams(string username, string password, string role, int? manager = null,
        int? employee = null, int? doctor = null, int? hospital = null, int? donor = null) => new
    {
        username, hash = PasswordHasher.Hash(password), role,
        manager_id = manager, employee_id = employee, doctor_id = doctor, hospital_id = hospital, donor_id = donor
    };

    private static async Task<object> StartSession(HttpContext ctx, Db db, int accountId, string username, string role, int linked)
    {
        int? bank = role switch
        {
            "Admin" => await db.ScalarAsync<int?>("Auth_BankOfManager", new { id = linked }),
            "Employee" => await db.ScalarAsync<int?>("Auth_BankOfEmployee", new { id = linked }),
            "Doctor" => await db.ScalarAsync<int?>("Auth_BankOfDoctor", new { id = linked }),
            _ => null
        };
        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, accountId.ToString()), new(ClaimTypes.Name, username),
            new(ClaimTypes.Role, role), new("linked", linked.ToString())
        };
        if (bank != null) claims.Add(new Claim("bank", bank.Value.ToString()));
        await ctx.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme,
            new ClaimsPrincipal(new ClaimsIdentity(claims, CookieAuthenticationDefaults.AuthenticationScheme)));
        return await Describe(db, accountId, username, role, bank);
    }

    private static async Task<object> Describe(Db db, int accountId, string username, string role, int? bank)
    {
        var row = (await db.QueryAsync("Acct_List", new { id = accountId })).FirstOrDefault();
        return new { username, role, display_name = row?["linked_to"], bank_id = bank };
    }
}
