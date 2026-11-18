# Verification

Checked on November 18, 2026.

## Passed locally

- Release build on .NET SDK 10.0.401: zero errors and zero warnings.
- NuGet restore and dependency vulnerability audit completed without warnings
  after updating the database and native SQLite dependencies.
- JavaScript syntax validation with Node.js.
- HTTP homepage rendering and healthy server response.
- API smoke test using actual local SQLite storage, authentication cookies,
  and CSRF tokens.
- Customer registration and sign-in/out; owner sign-in.
- Requests missing CSRF tokens are rejected.
- Anonymous users cannot read appointment records.
- Customers cannot access another customer's booking or confirm bookings.
- Two simultaneous requests for the same stylist/time produce one accepted
  booking and one conflict, rather than two reservations.
- A 120-minute service blocks overlapping start times for shorter services.
- Owner confirmation and customer cancellation update stored appointment status.
- Cancelling frees the previously reserved time.
- Past dates, off-grid start times, services extending beyond closing,
  invalid hairstyle names, and premature completion are rejected.
- Browser inspection of narrow and wide layouts, owner dashboard, sign-in,
  and the hairstyle selection-to-booking flow.

## Not verified yet

- Docker image build: Docker is not installed in this environment.
- Live Render deployment and Neon PostgreSQL connectivity: user accounts
  have not been connected.
- PostgreSQL advisory locking is implemented but has not been exercised
  against a real PostgreSQL server in this session.
- External user acceptance, penetration, load, and business-operation testing.

This is a basic school demo, not evidence that the original thesis's full
feature set or evaluation objectives have been completed.
