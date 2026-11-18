# Gellez Salon Basic School Demo

A working, small salon-booking website built with free, open-source tools.
The application has customer accounts, availability checking, appointment
requests and cancellation, an owner dashboard, and hairstyle suggestions
based on a manually selected face shape and hair length.

This is a school demonstration. The prices, staff names, hours, and artwork
are samples. Booking here does not reserve a real appointment with the salon.
No payment details or facial photos are collected.

## What is included

- C# / ASP.NET Core Razor Pages / .NET 10.
- Responsive interface and original CSS illustrations without external assets.
- Hashed passwords, authentication cookies, role checks, CSRF protection,
  authentication rate limiting, and record-level customer access.
- Sample service catalog, two sample stylists, 30-minute start intervals,
  duration-based overlap prevention, and a 60-day booking window.
- Pending, Confirmed, Completed, and Cancelled appointment states.
- Customer appointment list and cancellation before the appointment starts.
- Owner view of all appointments, status changes, and status counts.
- SQLite for local development; PostgreSQL through Neon for deployment.
- Dockerfile, Render configuration, and an API smoke-test script.

## Start on your Windows computer

1. Install the free **.NET 10 SDK**, if it is not already installed:
   https://dotnet.microsoft.com/download/dotnet/10.0
2. Extract this project to a folder you can write to.
3. Open PowerShell in the project folder and run:

```powershell
.\Start-Local.ps1
```

4. Enter an owner email and a new password when prompted. Passwords need
   10–100 characters including a letter and a number. These values create
   the owner on the first run only. Record your password privately.
5. Open http://localhost:5080 and sign in with that owner account.
6. Use a different email to register a customer and test booking.

The first run downloads free NuGet packages and creates `salon-demo.db`.
The database stays on your computer between runs. Press Ctrl+C to stop.
No developer password or test account is distributed with this project.
If PowerShell blocks scripts, use the manual instructions below rather
than changing your computer's execution policy.

### Manual start

Open PowerShell in this folder. Set the development environment and owner
email, prompt for the password, and start the app:

```powershell
$env:ASPNETCORE_ENVIRONMENT = 'Development'
$env:ASPNETCORE_URLS = 'http://localhost:5080'
$env:ADMIN_EMAIL = Read-Host 'Owner email'
$secret = Read-Host 'Owner password' -AsSecureString
$env:ADMIN_PASSWORD = [System.Net.NetworkCredential]::new('', $secret).Password
dotnet run
Remove-Item Env:ADMIN_PASSWORD
```

The owner bootstrap does not promote an existing customer account and
does not reset an existing owner's password. Password recovery is not
included. For a disposable local demo, starting a new empty database also
starts a new setup; that discards existing demo records. Back up any records
you need first. Do not use this as a recovery procedure for a live business.

## Deploy with free Render and Neon plans

You need your own GitHub, Render, and Neon accounts. Select **Free** plans.
No paid deployment is required by the code. Free-provider allowances can
change; check their current plan pages before creating resources.

### 1. Create a database in Neon

1. Open https://console.neon.tech and create a free PostgreSQL project.
2. Select a region near your planned Render region.
3. In the Connect dialog, get the host, database name, username, and password.
   If available, use the pooled hostname containing `-pooler`.
4. Construct an **Npgsql connection string** in the following format:

```text
Host=YOUR_HOST;Database=YOUR_DATABASE;Username=YOUR_USER;Password=YOUR_PASSWORD;SSL Mode=VerifyFull;Channel Binding=Require
```

Use Neon's actual values. A `postgresql://...` URL is not the expected
format for this setting. If a value contains a semicolon, quote that value
according to Npgsql connection-string rules. Keep this string private.
Do not paste it in chat, commit it, or include it in screenshots.

### 2. Put the source on GitHub

1. Create a repository in your GitHub account.
2. Upload the contents of this folder, including `Gellez.csproj`,
   `Program.cs`, `Pages`, `wwwroot`, and `Dockerfile`.
3. Keep `Dockerfile` and `Gellez.csproj` at the repository root.
4. Do not upload local databases, `.local-keys`, `bin`, `obj`, passwords,
   connection strings, or your thesis paper. `.gitignore` excludes local
   files when using Git; check manually when uploading through the browser.

### 3. Create a Render web service

1. Open https://dashboard.render.com and choose **New > Web Service**.
2. Connect your source repository.
3. Select **Docker** as the runtime and **Free** as the instance type.
4. Use `/health` for the health-check path. The container listens on 8080.
5. Add these private environment variables in Render:

| Name | Value |
| --- | --- |
| `DATABASE_CONNECTION` | Your Npgsql Neon connection string |
| `ADMIN_EMAIL` | The email you will use for the owner account |
| `ADMIN_PASSWORD` | A unique password meeting the rules above |

6. Deploy. The app creates its initial tables in the empty database.
7. Open the provided `https://...onrender.com` URL and sign in as the owner.
8. After verifying owner sign-in, remove `ADMIN_PASSWORD` from Render's
   environment settings and redeploy. The password hash remains in the
   database, and future startups do not need the bootstrap password.
9. Register a separate demo customer and verify booking and owner confirmation.

Alternatively, `render.yaml` supports Render Blueprint deployment, with
the same three environment variables entered in Render. Keep to one web
service instance for this small demo.

### Free hosting limitations

- Render Free web services sleep after 15 minutes of inactivity. Opening
  the website after idle time can take longer.
- Render Free PostgreSQL expires after 30 days; use the external Neon
  database described here instead.
- Render's local filesystem is temporary. PostgreSQL stores all accounts
  and bookings; no customer uploads or SQLite production fallback are used.
- Authentication keys may disappear on service restarts or redeployment,
  so users may need to sign in again. Database records are unaffected.
- Neon has storage, compute, and network quotas. Free hosting is suitable
  for a small school demonstration, with no promise of always-on operation.
- The included Render subdomain avoids buying a custom domain.
- Free hosting does not provide an independent backup. Export important
  demo data using your database provider before making changes.

Current provider references:

- https://render.com/docs/free
- https://render.com/docs/docker
- https://neon.com/pricing
- https://neon.com/docs/connect/connect-from-any-app

## Customize the demo

Sample services, prices, stylist names, and hairstyles are in the `Catalog`
class near the end of `Program.cs`. Text and page structure are in
`Pages/Index.cshtml`; colors and layout are in `wwwroot/app.css`.
Opening hours are currently fixed at 9 AM–6 PM every day, with no leave
or holiday calendar. Update both the server booking rules and page copy
when changing them. Each sample stylist is available for every sample service.
Changes require rebuilding/redeploying. There is no service-editing admin UI.

## Tests

The dependency-free Node.js smoke test requires Node 22 or newer and a
fresh, disposable local database. Start the server with a test-only owner
account, then set matching `TEST_ADMIN_EMAIL` and `TEST_ADMIN_PASSWORD`
environment variables and run:

```text
node tests/smoke.mjs
```

The script creates disposable accounts and bookings. Do not run it against
real salon data. It verifies CSRF, registration, login/logout, access control,
simultaneous overlapping requests, service-duration overlaps, slot lookup,
owner confirmation, cancellation, and rejection of invalid bookings.

See `VERIFICATION.md` for the checks completed during development and their limits.

## Scope and maintenance

The project intentionally excludes facial-image analysis, virtual try-on,
online payments, SMS/email, staff logins, reviews, rescheduling, and advanced
reports. Customers check appointment status in their account; notifications
are not sent. Recommendations are transparent catalog filters, not trained AI.

The first-run schema uses EF Core `EnsureCreated` for this small demo. It
is not a versioned migration system. Future schema changes require a planned
data migration or a fresh disposable database; do not delete a deployed
database containing needed records. Use a dedicated empty Neon database.

The PostgreSQL booking transaction uses an advisory lock to prevent concurrent
overlaps. Local SQLite mode serializes booking creation within this process
and is intended for a single local app instance. The process-level login
rate limiter resets on restart. Provider-level monitoring, recovery,
password reset, and business-level support are outside this demo.

Before accepting real customer information, review salon policies, privacy,
backups, recovery, deployment settings, and security with a qualified developer.
