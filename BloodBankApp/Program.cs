using BloodBankApp.Endpoints;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.Data.SqlClient;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddSingleton<SqlStore>();   
builder.Services.AddSingleton<Db>();         
builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
    .AddCookie(o =>
    {
        o.Cookie.Name = "bloodbank.auth";
        o.Cookie.HttpOnly = true;                    
        o.Cookie.SameSite = SameSiteMode.Strict;     
        o.ExpireTimeSpan = TimeSpan.FromHours(8);
        o.SlidingExpiration = true;
        o.Events.OnRedirectToLogin = c => { c.Response.StatusCode = 401; return Task.CompletedTask; };
        o.Events.OnRedirectToAccessDenied = c => { c.Response.StatusCode = 403; return Task.CompletedTask; };
    });
builder.Services.AddAuthorization();
builder.Services.AddRazorPages();           

var app = builder.Build();

app.Use(async (ctx, next) =>
{
    try { await next(); }
    catch (Exception ex) when (!ctx.Response.HasStarted)
    {
        var (status, message) = ex switch
        {
            ApiException api => (api.Status, api.Message),
            SqlException sql => DescribeSqlError(sql),
            _ => (500, "Something went wrong on the server.")
        };
        if (status >= 500) app.Logger.LogError(ex, "Unhandled error on {Path}", ctx.Request.Path);
        ctx.Response.StatusCode = status;
        await ctx.Response.WriteAsJsonAsync(new { error = message });
    }
});

app.UseStaticFiles();
app.UseAuthentication();
app.UseAuthorization();

app.MapRazorPages();

AuthEndpoints.Map(app);
LookupEndpoints.Map(app);
BloodEndpoints.Map(app);
PeopleEndpoints.Map(app);
OperationsEndpoints.Map(app);
ReportEndpoints.Map(app);

await Seeder.EnsureFirstAdminAsync(app.Services.GetRequiredService<Db>(), app.Configuration, app.Logger);

app.Run();

static (int, string) DescribeSqlError(SqlException e) => e.Number switch
{
    2627 or 2601 => (409, "That value already exists (a unique field such as an email or username is duplicated)."),
    547 when e.Message.Contains("DELETE statement") => (409, "This record is still used by other records, so it cannot be deleted."),
    547 => (409, "The data breaks a database rule (for example a missing related record or a value that is not allowed)."),
    515 => (400, "A required value is missing."),
    -1 or 2 or 53 or 4060 or 18456 => (503, "Cannot connect to the database. Check the connection string in appsettings.json."),
    _ => (500, "Database error.")
};
