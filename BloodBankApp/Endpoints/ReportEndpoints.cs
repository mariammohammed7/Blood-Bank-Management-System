namespace BloodBankApp.Endpoints;

public static class ReportEndpoints
{
    private static readonly Dictionary<string, string> Reports = new()
    {
        
        ["donations-by-month"] = "Rep_DonationsByMonth", ["stock-by-bank-type"] = "Rep_StockByBankAndType",
        ["bag-status"] = "Rep_BagStatus", ["appointments-by-status"] = "Rep_AppointmentsByStatus",
        ["top-donors"] = "Rep_TopDonors", ["requests-by-hospital"] = "Rep_RequestsByHospital",
        ["demand-vs-supply"] = "Rep_DemandVsSupply",
        ["expiring-bags"] = "Rep_ExpiringBags", ["low-stock-supplies"] = "Rep_LowStockSupplies",
        ["expiring-supplies"] = "Rep_ExpiringSupplies", ["machines-by-status"] = "Rep_MachinesByStatus",
        ["campaigns-by-bank"] = "Rep_CampaignsByBank", ["staff-cost"] = "Rep_StaffCostByBank",
        ["unmet-requests"] = "Rep_UnmetRequests",
        ["network-overview"] = "Rep_NetworkOverview", ["financial-summary"] = "Rep_FinancialSummary"
    };

    public static void Map(WebApplication app)
    {
        app.MapGet("/api/reports/{name}", async (string name, HttpRequest r, Db db) =>
        {
            if (!Reports.TryGetValue(name, out var query)) throw new ApiException(404, "Unknown report.");
            var rows = await db.QueryAsync(query, new
            {
                bank = Qs.Int(r, "bank"),
                month = Qs.Int(r, "month") ?? DateTime.Today.Month,
                year = Qs.Int(r, "year") ?? DateTime.Today.Year,
                days = Qs.Int(r, "days") ?? 30,
                threshold = Qs.Int(r, "threshold") ?? 1000
            });
            return Results.Ok(rows);
        }).For("Admin");

        var fin = app.MapGroup("/api/financials");

        fin.MapGet("", async (HttpRequest r, Db db) =>
            Results.Ok(await db.QueryAsync("Fin_List", new { bank = Qs.Int(r, "bank"), year = Qs.Int(r, "year") }))
        ).For("Admin");

        fin.MapPost("", async (JsonElement body, Db db) =>
        {
            var i = new Input(body);
            var bank = i.Int("bank_id", 1);
            var month = i.Int("report_month", 1, 12);
            var year = i.Int("report_year", 2000, 2100);
            await using var s = await db.OpenAsync();
            s.Begin();
            var id = await s.ScalarAsync<int>("Fin_Insert", new { month, year, bank });
            await s.ExecAsync("Has_Insert", new { fid = id, bank });
            await s.CommitAsync();
            return Results.Ok(new { id });
        }).For("Admin");

        fin.MapDelete("/{id:int}", async (int id, Db db) =>
        {
            await using var s = await db.OpenAsync();
            s.Begin();
            await s.ExecAsync("Has_Delete", new { id });
            await s.ExecAsync("Fin_Delete", new { id });
            await s.CommitAsync();
            return Results.Ok(new { ok = true });
        }).For("Admin");
    }
}
