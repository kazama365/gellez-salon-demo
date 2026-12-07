Shanelle Rhane Galzote
Sherelyn Baytan 
Dave Verana
Justine Malanum
# Gellez Salon — school demonstration

ASP.NET Core .NET 10 salon website with customer, owner, and staff workspaces. SQLite is used locally; the deployed service uses Neon PostgreSQL and Render Docker hosting.

## Features

- Twenty haircut reference photos and names from the supplied men's and women's documents; initial haircut prices are ₱100 each.
- Searchable services and hairstyles, stylist profiles, availability, bookings, rescheduling, approval, cancellation, and visit history.
- Email verification at registration and sign-in, password reset, profile changes, and role-specific access.
- In-app notifications, private messages, and reviews from completed appointments.
- Owner management of staff accounts, services, haircut prices, customer records, reviews, and daily/weekly/monthly reports with CSV export.
- Staff schedule, assigned appointment management, customer search, and availability calendar.
- Browser-based MediaPipe face landmarks and hair segmentation, estimated face shape, hair color preview, and illustrated haircut overlays. Camera or portrait photo input; processing stays in the browser. A preview is stored only when the customer explicitly attaches it to a booking.

Prices other than the source haircut prices, sample staff names, and business hours need owner review. Booking this school demo does not reserve an appointment with a real salon.

## Local start

Install the .NET 10 SDK and run `./Start-Local.ps1` in PowerShell. Enter an owner email and a unique password (10–100 characters, with a letter and a number). Open http://localhost:5080. Owner bootstrap creates the first owner only; it does not reset existing passwords.

## Deployment

Keep `Dockerfile` and `Gellez.csproj` at the repository root. Use Render's Free Docker web service and `/health` as its health check. Keep the database in Neon, rather than Render's temporary filesystem.

Private Render environment variables:

| Setting | Purpose |
| --- | --- |
| `DATABASE_CONNECTION` | Npgsql PostgreSQL connection string |
| `ADMIN_EMAIL` | First owner email |
| `ADMIN_PASSWORD` | First owner password; unnecessary after owner creation |
| `EMAIL_PROVIDER` | `brevo` |
| `EMAIL_API_KEY` | Private Brevo API key |
| `EMAIL_FROM` | Verified Brevo sender email |

Connection string template:

```text
Host=YOUR_HOST;Database=YOUR_DATABASE;Username=YOUR_USER;Password=YOUR_PASSWORD;SSL Mode=VerifyFull;Channel Binding=Require;GSS Encryption Mode=Disable
```

Never commit credentials, databases, `.local-keys`, `dev-mail`, `bin`, or `obj`. Email uses Brevo's HTTPS API. If no email provider is configured, the interface clearly reports that verification is inactive and uses password sign-in. The development-only `DEV_EMAIL_DIR` writes fake email to a local test directory; never enable it on the live service.

The startup upgrade adds tables and columns to the original Users/Bookings schema while preserving users, bookings, and booked prices. Back up important database records before upgrades. PostgreSQL advisory locks protect startup and booking writes; use one service instance for this small demonstration.

## Verification

See `VERIFICATION.md`. To run the 71-check local integration suite, create a fresh disposable database with `python tests/create_legacy_fixture.py ABSOLUTE_TEST_DB_PATH`. Start the app in Development on port 5082 with `LOCAL_DATABASE=Data Source=ABSOLUTE_TEST_DB_PATH` and `DEV_EMAIL_DIR=ABSOLUTE_FAKE_MAIL_DIRECTORY`. Then run `node tests/features.mjs` with `TEST_MAIL_DIR` set to that directory. The tests refuse a non-local target and must never use real salon data. The fixture contains public test-only passwords.

## Limits

Free provider quotas and idle startup delays apply; no paid resource is required by this source. The hairstyle overlay is an illustration, not a photorealistic reconstruction. Face-shape estimates are heuristic suggestions. The webcam permission/hardware path still needs user testing. Opening hours are 9 AM–6 PM daily; there is no holiday/leave editor, payment processing, SMS, or automatic push delivery. Notifications are in-app; verification/recovery codes use email. Review backups, consent, and operational policies before real business use.

MediaPipe assets and sources are recorded in `wwwroot/vision/NOTICE.txt`. Source haircut photos are user-provided reference assets.

The Docker image enables ASPNETCORE_FORWARDEDHEADERS_ENABLED for Render's HTTPS-terminating reverse proxy. Use this image behind a trusted cloud proxy; other hosting setups should explicitly configure their trusted proxies. Reference: https://learn.microsoft.com/en-us/aspnet/core/host-and-deploy/proxy-load-balancer?view=aspnetcore-10.0

