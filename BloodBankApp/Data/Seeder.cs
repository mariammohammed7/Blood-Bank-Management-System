namespace BloodBankApp.Data;

public static class Seeder
{
    public static async Task EnsureFirstAdminAsync(Db db, IConfiguration config, ILogger logger)
    {
        try
        {
            if (await db.ScalarAsync<int>("Auth_CountAccounts") > 0) return;

            var manager = await db.ScalarAsync<int?>("Auth_FirstManager");
            if (manager == null) { logger.LogWarning("No bank manager exists, so the first admin cannot be created."); return; }

            var username = config["FirstAdmin:Username"] ?? "admin";
            var password = config["FirstAdmin:Password"] ?? "Admin@12345";
            await db.ScalarAsync<int>("Acct_Insert", new
            {
                username, hash = PasswordHasher.Hash(password), role = "Admin",
                manager_id = manager, employee_id = (int?)null, doctor_id = (int?)null,
                hospital_id = (int?)null, donor_id = (int?)null
            });
            logger.LogWarning("First admin created -> username '{User}'. Log in and change the password now.", username);
        }
        catch (Exception ex)
        {
            logger.LogError("Could not prepare the accounts. Did you run Database/01_create_accounts_table.sql? ({Msg})", ex.Message);
        }
    }
}
