# Verification

Checked November 19, 2026.

## Passed locally

- .NET 10 Release build: zero errors and zero warnings.
- JavaScript syntax checks.
- 71 integration checks against an actual SQLite database upgraded from the original schema: legacy accounts/bookings/prices retained, email challenges and replay rejection, roles and record access, concurrent booking conflicts, rescheduling, staff approval/retirement, messages, notifications, completed-visit reviews, service/style price management, reports/CSV, profile changes, and password recovery.
- Desktop and 390px mobile browser checks: twenty reference photos, search/filter, email-code sign-in, owner workspace panels, profile changes, reports, and no horizontal overflow.
- Real MediaPipe model loading, face landmark analysis, hair segmentation, and haircut/color preview using a portrait input.

## Passed on Render and Neon

- Render built the .NET 10 Docker image and reported the final source 2769670c3a4d29c1d18f808e6d53cd9890464cc5 Live.
- Additive PostgreSQL startup upgrade succeeded. Corrected seeded identity sequences before creating the owner stylist.
- HTTPS forwarding configured for Render; /api/session returns HTTP 200, a CSRF token, and a Secure cookie.
- Versioned script links prevent the existing browser from running cached version-1 JavaScript against version-2 markup.
- Health endpoint reports version 2; catalog contains twenty haircuts and the linked owner stylist.
- Twenty photo hashes, both model binaries, and all 29 static assets match the tested local source (text line endings normalized).
- Existing owner sign-in and all twelve owner workspace panels opened successfully, including PostgreSQL-backed reports.
- Existing cancelled deployment-test appointment remains present after the upgrade.
- Brevo sender verified; restricted transactional-email API key stored privately in Render. Email-enabled redeploy succeeded. The live application accepted a real sign-in email request and displayed its six-digit code form; Brevo reported Delivered and the user confirmed receiving the email and signing in.

## Remaining acceptance checks

The user confirmed real verification-code sign-in. Hardware webcam permission/capture, broader external user acceptance, load testing, and security review are not established by these checks. Local automated email tests use a development-only mail directory; they do not replace the real delivery check.

The virtual haircut is an illustrated overlay. The source reference photographs are catalog assets, not trained haircut reconstruction models.

