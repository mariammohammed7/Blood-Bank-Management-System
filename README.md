# Blood Bank Network - web application

ASP.NET Core Web App (Razor Pages, C#) + HTML/CSS/JavaScript frontend on your existing SQL Server database `BLOOD_bANK_NETWORK`.
Nothing in your existing schema was changed. One new table (`USER_ACCOUNTS`) holds the logins.

## 1. Run it

1. In SSMS run your original script (`SQL_PHASE_4`) so the database and sample data exist.
2. Run `Database/01_create_accounts_table.sql` once (creates `USER_ACCOUNTS`).
3. Open `appsettings.json` and check the connection string. The default is a local SQL Server with Windows login:
   `Server=localhost;Database=BLOOD_bANK_NETWORK;Trusted_Connection=True;TrustServerCertificate=True;`
   For SQL Express use `Server=localhost\SQLEXPRESS;...`. For a SQL login use `User Id=sa;Password=...;` instead of `Trusted_Connection`.
4. **Visual Studio:** File > Open > Project/Solution > pick `BloodBankApp.csproj`, then press F5 (it opens http://localhost:5080).
   **Command line:** in this folder run `dotnet run` (needs the .NET 8 SDK or newer; .NET 10 also works) and open the address it prints.
5. First start only: an admin is created from `appsettings.json` (`FirstAdmin`, default `admin` / `Admin@12345`).
   Sign in and change the password under **My account**. The admin creates every other staff login under **Accounts**.

SQL Server 2017 or newer is needed (the queries use `STRING_AGG`).

## 2. Where the SQL is

`Sql/queries.sql` holds all 155 queries. Each starts with `-- name: Some_Name` and a purpose comment.
At start-up the backend loads this file and runs queries by name, so the SQL you read (and submit) is exactly what the website runs.
They use SELECT, INSERT, UPDATE, DELETE, JOINs, GROUP BY, aggregates, subqueries, CTEs and window functions.
To try one in SSMS, copy it and add a `DECLARE` for its `@parameters`.

## 3. What each user can do

| Role | Main functions |
|---|---|
| **Admin** (bank manager) | Everything: network dashboard, blood bags, appointments, requests, patients, staff (employees, doctors, managers), blood banks and branches, hospitals, suppliers, supplies, machines, campaigns, accounts (create admins/staff logins, disable, delete), 16 reports, monthly financial records |
| **Employee** | Own bank only: dashboard, register/edit bags and flag expired ones, complete/move/cancel appointments (completing creates the blood bag), fulfil hospital requests, patients, supplies and restocking, machine status, campaigns |
| **Doctor** | Own bank only: lab-test queue (Passed/Failed), bag inventory, appointments (view), patients, campaigns |
| **Donor** | Sign up, book a donation (eligibility checks), move/cancel appointments, donation history, open campaigns |
| **Hospital** | Sign up, create/edit/cancel blood requests, see where each blood type is in stock, edit hospital profile |

All roles can sign out and change their password. Passwords are stored as salted PBKDF2 hashes; no password is in the code or the database in plain text.
Reports page: statistical, detailed and managerial reports, each exportable to CSV or printable.

## 4. Folder map

- `Sql/queries.sql` - every query, explained  - `Database/` - the new accounts table (+ one optional script)
- `Program.cs` - start-up, login cookie, error handling  - `Endpoints/` - the API, one file per area
- `Data/` - runs queries by name (`Db.cs`), validates input (`Input.cs`)  - `Security/` - password hashing, current user
- `Pages/` - Razor Pages: `Shared/_Layout.cshtml` (head, styles, scripts) and `Index.cshtml` (sign-in screen + application shell)
- `wwwroot/` - `css/app.css` and `js/` (`api.js`, `ui.js`, `pages.js`, `app.js`); the JavaScript fills the screens from the `/api` endpoints

## 5. Things in your database that shape the app (please read)

1. **Donors have no table.** Donor details live in `DONORAPPOINTMENTS`. A new donor gets the next free donor number when signing up and enters their details when booking.
2. **`DONORAPPOINTMENTS.Email` is UNIQUE**, so one email can only ever have one appointment row. A donor who already donated cannot book again.
   `Database/02_OPTIONAL_allow_repeat_donor_appointments.sql` drops that single constraint. It changes an existing table, so run it only if your TA agrees.
3. **Requests have no status column.** "Fulfil" marks the matching bags as Used and then removes the request. To keep a history you would need a status column.
4. **`FINANCIALS` stores no amounts.** The figures are calculated: monthly salaries + campaign budgets starting that month + machines bought that month; blood bag value is shown beside them.
5. `MACHINE.life_cycle` is read as years (sample data uses 7 and 10). Salaries are read as monthly.
6. Deleting a supplier also deletes its medical supplies (your schema's `ON DELETE CASCADE`); the screen warns about it.
7. "Low stock" for supplies uses a quantity below 1000 by default; the report lets you change it.

## 6. Notes

- Employees and doctors are limited to their own blood bank by the server, not just hidden in the screens.
- Business rules in the API: expiry after receive date, a bag is only Available after Passed, donors 18-65 and at least 50 kg,
  appointments within 90 days between 08:00 and 17:00 with at most 3 donors per slot, one scheduled appointment per donor.

## 7. Demo
  [ Demo
]([url](https://drive.google.com/file/d/1L-Up8o3QXgCgLtIqWIu2Ic6qnwKz3_TA/view?usp=sharing))

