# Verification

Checked November 19, 2026.

## Passed locally

- .NET 10 Release build: zero errors and zero warnings.
- JavaScript syntax checks.
- 71 integration checks against an actual SQLite database upgraded from the original schema: legacy accounts/bookings/prices retained, email challenges and replay rejection, roles and record access, concurrent booking conflicts, rescheduling, staff approval/retirement, messages, notifications, completed-visit reviews, service/style price management, reports/CSV, profile changes, and password recovery.
- Desktop and 390px mobile browser checks: twenty reference photos, search/filter, email-code sign-in, owner workspace panels, profile changes, reports, and no horizontal overflow.
- Real MediaPipe model loading, face landmark analysis, hair segmentation, and haircut/color preview using a portrait input.

## Pending live verification

The updated source has not yet been confirmed on Render/Neon. Brevo delivery, PostgreSQL upgrade, and live updated pages must be checked after deployment. The original version was already deployed successfully.

## Limits

Local email checks use development-only files, not actual email delivery. Hardware webcam permissions, external user acceptance, load testing, and security review are not established by these checks. Docker is not installed locally; Render will build the image.
