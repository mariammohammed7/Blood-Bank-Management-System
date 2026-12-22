using System.Security.Claims;
using Microsoft.Data.SqlClient;

namespace BloodBankApp.Endpoints;

public static class BloodEndpoints
{
    public static void Map(WebApplication app)
    {
        MapBags(app);
        MapAppointments(app);
        MapDonor(app);
        MapRequests(app);
        MapHospital(app);
    }

    private static void MapBags(WebApplication app)
    {
        var g = app.MapGroup("/api/bags");

        g.MapGet("", async (HttpRequest r, ClaimsPrincipal user, Db db) =>
        {
            var u = CurrentUser.From(user);
            return Results.Ok(await db.QueryAsync("Bag_List", new
            {
                bank = u.Scope(Qs.Int(r, "bank")), type = Qs.Str(r, "type"),
                availability = Qs.Str(r, "availability"), testing = Qs.Str(r, "testing")
            }));
        }).For("Admin,Employee,Doctor");

        g.MapGet("/pending-tests", async (ClaimsPrincipal user, Db db) =>
            Results.Ok(await db.QueryAsync("Bag_PendingTests", new { bank = CurrentUser.From(user).Scope(null) }))
        ).For("Admin,Doctor");

        g.MapPost("", async (JsonElement body, ClaimsPrincipal user, Db db) =>
        {
            var p = await ReadBag(new Input(body), db);
            CurrentUser.From(user).RequireBank((int)p["bank_id"]!);
            var id = await db.ScalarAsync<int>("Bag_Insert", p);
            return Results.Ok(new { id });
        }).For("Admin,Employee");

        g.MapPut("/{id:int}", async (int id, JsonElement body, ClaimsPrincipal user, Db db) =>
        {
            var u = CurrentUser.From(user);
            var existing = (await db.QueryAsync("Bag_Get", new { id })).FirstOrDefault()
                           ?? throw new ApiException(404, "Blood bag not found.");
            u.RequireBank(Convert.ToInt32(existing["bank_id"]));
            var p = await ReadBag(new Input(body), db);
            u.RequireBank((int)p["bank_id"]!);
            p["id"] = id;
            await db.ExecAsync("Bag_Update", p);
            return Results.Ok(new { ok = true });
        }).For("Admin,Employee");

        g.MapDelete("/{id:int}", async (int id, Db db) =>
        {
            await db.ExecAsync("Bag_Delete", new { id });
            return Results.Ok(new { ok = true });
        }).For("Admin");

        g.MapPut("/{id:int}/testing", async (int id, JsonElement body, ClaimsPrincipal user, Db db) =>
        {
            var u = CurrentUser.From(user);
            var testing = new Input(body).OneOf("testing", "Passed", "Failed", "Pending");
            var existing = (await db.QueryAsync("Bag_Get", new { id })).FirstOrDefault()
                           ?? throw new ApiException(404, "Blood bag not found.");
            u.RequireBank(Convert.ToInt32(existing["bank_id"]));
            var changed = await db.ExecAsync("Bag_SetTesting", new { id, testing });
            if (changed == 0) throw new ApiException(409, "This bag is already Used or Expired, so its test cannot change.");
            return Results.Ok(new { ok = true });
        }).For("Admin,Doctor");

        g.MapPost("/expire", async (ClaimsPrincipal user, Db db) =>
        {
            var updated = await db.ExecAsync("Bag_MarkExpired", new { bank = CurrentUser.From(user).Scope(null) });
            return Results.Ok(new { updated });
        }).For("Admin,Employee");

        app.MapGet("/api/stock/by-bank", async (HttpRequest r, Db db) =>
            Results.Ok(await db.QueryAsync("Stock_ByBank", new { type = Qs.Str(r, "type") }))
        ).Authed();
    }

    private static async Task<Dictionary<string, object?>> ReadBag(Input i, Db db)
    {
        var bank = i.Int("bank_id", 1);
        var donor = i.Int("donor_id", 1);
        var receive = i.Date("receive_date");
        var expiry = i.Date("expiry_date");
        if (expiry <= receive) throw new ApiException(400, "The expiry date must be after the receive date.");
        var testing = i.OneOf("testing", "Pending", "Passed", "Failed");
        var availability = i.OneOf("availability", "Available", "Unavailable", "Used", "Expired");
        if (availability == "Available" && testing != "Passed")
            throw new ApiException(400, "A bag can only be Available after its test has Passed.");
        if (await db.ScalarAsync<int>("Donor_Exists", new { donor_id = donor }) == 0)
            throw new ApiException(400, "No donor with that number exists in the appointment records.");

        return new Dictionary<string, object?>
        {
            ["bank_id"] = bank, ["donor_id"] = donor, ["blood_type"] = i.OneOf("blood_type", Lists.BloodTypes),
            ["receive_date"] = receive, ["expiry_date"] = expiry, ["volume"] = i.Int("volume", 50, 1000),
            ["testing"] = testing, ["availability"] = availability, ["cost"] = i.Dec("cost", 0, 100000)
        };
    }

    private static void MapAppointments(WebApplication app)
    {
        var g = app.MapGroup("/api/appointments");

        g.MapGet("", async (HttpRequest r, ClaimsPrincipal user, Db db) =>
        {
            var u = CurrentUser.From(user);
            return Results.Ok(await db.QueryAsync("Appt_List", new
            {
                bank = u.Scope(Qs.Int(r, "bank")), status = Qs.Str(r, "status"),
                donor = (int?)null, date = Qs.Date(r, "date")
            }));
        }).For("Admin,Employee,Doctor");

        g.MapPut("/{donor:int}/{appt:int}/status", async (int donor, int appt, JsonElement body, ClaimsPrincipal user, Db db) =>
        {
            var u = CurrentUser.From(user);
            var i = new Input(body);
            var status = i.OneOf("status", "Completed", "Cancelled", "No-Show");
            var existing = (await db.QueryAsync("Appt_One", new { donor, appt })).FirstOrDefault()
                           ?? throw new ApiException(404, "Appointment not found.");
            u.RequireBank(Convert.ToInt32(existing["bank_id"]));

            await using var s = await db.OpenAsync();
            s.Begin();
            if (await s.ExecAsync("Appt_SetStatus", new { donor, appt, status }) == 0)
                throw new ApiException(409, "Only a Scheduled appointment can be changed.");
            if (status == "Completed")
                await s.ExecAsync("Appt_CreateBag", new { donor, appt, volume = i.Int("volume", 50, 1000), cost = i.Dec("cost", 0, 100000) });
            await s.CommitAsync();
            return Results.Ok(new { ok = true });
        }).For("Admin,Employee");

        g.MapPut("/{donor:int}/{appt:int}/reschedule", async (int donor, int appt, JsonElement body, ClaimsPrincipal user, Db db) =>
        {
            var existing = (await db.QueryAsync("Appt_One", new { donor, appt })).FirstOrDefault()
                           ?? throw new ApiException(404, "Appointment not found.");
            var bank = Convert.ToInt32(existing["bank_id"]);
            CurrentUser.From(user).RequireBank(bank);
            await Reschedule(db, new Input(body), donor, appt, bank);
            return Results.Ok(new { ok = true });
        }).For("Admin,Employee");

        g.MapDelete("/{donor:int}/{appt:int}", async (int donor, int appt, Db db) =>
        {
            await db.ExecAsync("Appt_Delete", new { donor, appt });
            return Results.Ok(new { ok = true });
        }).For("Admin");
    }

    private static async Task Reschedule(Db db, Input i, int donor, int appt, int bank)
    {
        var date = i.Date("appointment_date");
        var time = i.Time("appointment_time");
        await CheckSlot(db, bank, date, time);
        if (await db.ExecAsync("Appt_Reschedule", new { donor, appt, date, time }) == 0)
            throw new ApiException(409, "Only a Scheduled appointment can be moved.");
    }

    private static async Task CheckSlot(Db db, int bank, DateTime date, TimeSpan time)
    {
        if (date.Date < DateTime.Today) throw new ApiException(400, "The appointment date cannot be in the past.");
        if (date.Date > DateTime.Today.AddDays(90)) throw new ApiException(400, "Appointments can be booked up to 90 days ahead.");
        if (time < TimeSpan.FromHours(8) || time > TimeSpan.FromHours(17))
            throw new ApiException(400, "Appointments are between 08:00 and 17:00.");
        if (await db.ScalarAsync<int>("Appt_SlotCount", new { bank, date, time }) >= 3)
            throw new ApiException(409, "That time slot is full. Please choose another time.");
    }

    private static void MapDonor(WebApplication app)
    {
        var g = app.MapGroup("/api/donor");

        g.MapGet("/appointments", async (ClaimsPrincipal user, Db db) =>
            Results.Ok(await db.QueryAsync("Appt_List", new
            { bank = (int?)null, status = (string?)null, donor = CurrentUser.From(user).LinkedId, date = (DateTime?)null }))
        ).For("Donor");

        g.MapGet("/profile", async (ClaimsPrincipal user, Db db) =>
        {
            var row = (await db.QueryAsync("Appt_LastProfile", new { donor = CurrentUser.From(user).LinkedId })).FirstOrDefault();
            return Results.Ok(new { donor_id = CurrentUser.From(user).LinkedId, profile = row });
        }).For("Donor");

        g.MapPost("/appointments", async (JsonElement body, ClaimsPrincipal user, Db db) =>
        {
            var donor = CurrentUser.From(user).LinkedId;
            var i = new Input(body);
            var dob = i.Date("date_of_birth");
            var weight = i.Dec("weight", 20, 300);
            var bank = i.Int("bank_id", 1);
            var date = i.Date("appointment_date");
            var time = i.Time("appointment_time");

            int age = date.Year - dob.Year;
            if (dob.Date > date.AddYears(-age)) age--;
            if (age < 18 || age > 65) throw new ApiException(400, "Donors must be between 18 and 65 years old on the appointment day.");
            if (weight < 50) throw new ApiException(400, "Donors must weigh at least 50 kg.");

            await CheckSlot(db, bank, date, time);
            if (await db.ScalarAsync<int>("Appt_CountScheduled", new { donor }) > 0)
                throw new ApiException(409, "You already have a scheduled appointment. Cancel or move it first.");

            var phones = i.Phones("phones", required: true);
            await using var s = await db.OpenAsync();
            s.Begin();
            var appt = await s.ScalarAsync<int>("Appt_NextId", new { donor });
            try
            {
                await s.ExecAsync("Appt_Insert", new
                {
                    donor, appt, f_name = i.PersonName("f_name"), m_name = i.PersonName("m_name"), l_name = i.PersonName("l_name"),
                    date_of_birth = dob, gender = i.OneOf("gender", Lists.Genders), weight, email = i.Email("email"),
                    blood_type = i.OneOf("blood_type", Lists.BloodTypes), bank_id = bank,
                    appointment_date = date, appointment_time = time
                });
            }
            catch (SqlException e) when (e.Number is 2627 or 2601)
            {
                throw new ApiException(409, "The database allows only one appointment per email address, and this email was already used. " +
                    "Ask the administrator about Database/02_OPTIONAL_allow_repeat_donor_appointments.sql.");
            }
            foreach (var phone in phones) await s.ExecAsync("ApptPhone_Insert", new { donor, appt, phone });
            await s.CommitAsync();
            return Results.Ok(new { appointment_id = appt });
        }).For("Donor");

        g.MapPut("/appointments/{appt:int}/reschedule", async (int appt, JsonElement body, ClaimsPrincipal user, Db db) =>
        {
            var donor = CurrentUser.From(user).LinkedId;
            var existing = (await db.QueryAsync("Appt_One", new { donor, appt })).FirstOrDefault()
                           ?? throw new ApiException(404, "Appointment not found.");
            await Reschedule(db, new Input(body), donor, appt, Convert.ToInt32(existing["bank_id"]));
            return Results.Ok(new { ok = true });
        }).For("Donor");

        g.MapPut("/appointments/{appt:int}/cancel", async (int appt, ClaimsPrincipal user, Db db) =>
        {
            var donor = CurrentUser.From(user).LinkedId;
            if (await db.ExecAsync("Appt_SetStatus", new { donor, appt, status = "Cancelled" }) == 0)
                throw new ApiException(409, "Only a Scheduled appointment can be cancelled.");
            return Results.Ok(new { ok = true });
        }).For("Donor");

        g.MapGet("/history", async (ClaimsPrincipal user, Db db) =>
            Results.Ok(await db.QueryAsync("Bag_ByDonor", new { donor = CurrentUser.From(user).LinkedId }))
        ).For("Donor");
    }

    private static void MapRequests(WebApplication app)
    {
        var g = app.MapGroup("/api/requests");

        g.MapGet("", async (HttpRequest r, ClaimsPrincipal user, Db db) =>
            Results.Ok(await db.QueryAsync("Req_List", new
            {
                bank = CurrentUser.From(user).Scope(Qs.Int(r, "bank")), hospital = Qs.Int(r, "hospital"), type = Qs.Str(r, "type")
            }))
        ).For("Admin,Employee");

        g.MapPost("/{id:int}/fulfill", async (int id, ClaimsPrincipal user, Db db) =>
        {
            var req = (await db.QueryAsync("Req_Get", new { id })).FirstOrDefault()
                      ?? throw new ApiException(404, "Request not found (it may already be fulfilled).");
            var bank = Convert.ToInt32(req["bank_id"]);
            CurrentUser.From(user).RequireBank(bank);
            var type = (string)req["blood_type"]!;
            var volume = Convert.ToInt32(req["volume"]);

            await using var s = await db.OpenAsync();
            s.Begin();
            var available = await s.ScalarAsync<int>("Req_AvailableVolume", new { bank, type });
            if (available < volume)
                throw new ApiException(409, $"Not enough usable {type} blood: {available} ml available, {volume} ml requested.");
            await s.ExecAsync("Req_UseBags", new { bank, type, volume });
            await s.ExecAsync("Req_Delete", new { id, hospital_id = (int?)null });
            await s.CommitAsync();
            return Results.Ok(new { ok = true });
        }).For("Admin,Employee");

        g.MapDelete("/{id:int}", async (int id, ClaimsPrincipal user, Db db) =>
        {
            var req = (await db.QueryAsync("Req_Get", new { id })).FirstOrDefault()
                      ?? throw new ApiException(404, "Request not found.");
            CurrentUser.From(user).RequireBank(Convert.ToInt32(req["bank_id"]));
            await db.ExecAsync("Req_Delete", new { id, hospital_id = (int?)null });
            return Results.Ok(new { ok = true });
        }).For("Admin,Employee");
    }

    private static void MapHospital(WebApplication app)
    {
        var g = app.MapGroup("/api/hospital");

        g.MapGet("/profile", async (ClaimsPrincipal user, Db db) =>
            Results.Ok((await db.QueryAsync("Hosp_List", new { id = CurrentUser.From(user).LinkedId, search = (string?)null })).FirstOrDefault())
        ).For("Hospital");

        g.MapPut("/profile", async (JsonElement body, ClaimsPrincipal user, Db db) =>
        {
            var id = CurrentUser.From(user).LinkedId;
            await PeopleEndpoints.SaveHospital(db, new Input(body), id);
            return Results.Ok(new { ok = true });
        }).For("Hospital");

        g.MapGet("/requests", async (ClaimsPrincipal user, Db db) =>
            Results.Ok(await db.QueryAsync("Req_List", new { bank = (int?)null, hospital = CurrentUser.From(user).LinkedId, type = (string?)null }))
        ).For("Hospital");

        g.MapPost("/requests", async (JsonElement body, ClaimsPrincipal user, Db db) =>
        {
            var i = new Input(body);
            var id = await db.ScalarAsync<int>("Req_Insert", new
            {
                blood_type = i.OneOf("blood_type", Lists.BloodTypes), volume = i.Int("volume", 50, 20000),
                hospital_id = CurrentUser.From(user).LinkedId, bank_id = i.Int("bank_id", 1)
            });
            return Results.Ok(new { id });
        }).For("Hospital");

        g.MapPut("/requests/{id:int}", async (int id, JsonElement body, ClaimsPrincipal user, Db db) =>
        {
            var i = new Input(body);
            var changed = await db.ExecAsync("Req_Update", new
            {
                id, blood_type = i.OneOf("blood_type", Lists.BloodTypes), volume = i.Int("volume", 50, 20000),
                bank_id = i.Int("bank_id", 1), hospital_id = (int?)CurrentUser.From(user).LinkedId
            });
            if (changed == 0) throw new ApiException(404, "Request not found.");
            return Results.Ok(new { ok = true });
        }).For("Hospital");

        g.MapDelete("/requests/{id:int}", async (int id, ClaimsPrincipal user, Db db) =>
        {
            var changed = await db.ExecAsync("Req_Delete", new { id, hospital_id = (int?)CurrentUser.From(user).LinkedId });
            if (changed == 0) throw new ApiException(404, "Request not found.");
            return Results.Ok(new { ok = true });
        }).For("Hospital");
    }
}
