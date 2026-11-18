using System.Globalization;
using System.Security.Claims;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);
var connection = Environment.GetEnvironmentVariable("DATABASE_CONNECTION");
var postgres = !string.IsNullOrWhiteSpace(connection);
if (!builder.Environment.IsDevelopment() && !postgres)
    throw new InvalidOperationException("Production requires DATABASE_CONNECTION pointing to PostgreSQL.");
builder.Services.AddDbContext<SalonDb>(o => { if (postgres) o.UseNpgsql(connection); else o.UseSqlite("Data Source=salon-demo.db"); });
builder.Services.AddRazorPages();
// Free hosting has no persistent disk: restart signs users out, but keeps database records.
var keyPath = builder.Environment.IsDevelopment() ? Path.Combine(builder.Environment.ContentRootPath, ".local-keys") : "/tmp/gellez-keys";
builder.Services.AddDataProtection().PersistKeysToFileSystem(new DirectoryInfo(keyPath));
builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme).AddCookie(o => {
    o.Cookie.Name = "Gellez.Session"; o.Cookie.HttpOnly = true; o.Cookie.SameSite = SameSiteMode.Lax;
    o.Cookie.SecurePolicy = builder.Environment.IsDevelopment() ? CookieSecurePolicy.SameAsRequest : CookieSecurePolicy.Always;
    o.ExpireTimeSpan = TimeSpan.FromHours(8); o.SlidingExpiration = true;
    o.Events.OnRedirectToLogin = c => { c.Response.StatusCode = 401; return Task.CompletedTask; };
    o.Events.OnRedirectToAccessDenied = c => { c.Response.StatusCode = 403; return Task.CompletedTask; };
});
builder.Services.AddAuthorization();
builder.Services.AddAntiforgery(o => { o.HeaderName = "X-CSRF-TOKEN"; o.Cookie.SameSite = SameSiteMode.Strict; });
builder.Services.AddRateLimiter(o => {
    o.RejectionStatusCode = 429;
    o.AddPolicy("auth", context => RateLimitPartition.GetFixedWindowLimiter(context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = 15, Window = TimeSpan.FromMinutes(5), QueueLimit = 0 }));
});
var app = builder.Build();
app.Use(async (ctx, next) => {
    ctx.Response.Headers["X-Content-Type-Options"] = "nosniff";
    ctx.Response.Headers["Referrer-Policy"] = "same-origin";
    ctx.Response.Headers["Content-Security-Policy"] = "default-src 'self'; img-src 'self' data:; style-src 'self'; script-src 'self'; frame-ancestors 'none'; base-uri 'self'; form-action 'self'";
    if (ctx.Request.Path.StartsWithSegments("/api")) ctx.Response.Headers.CacheControl = "no-store";
    try {
        await next();
    } catch (AntiforgeryValidationException) { ctx.Response.StatusCode = 400; await ctx.Response.WriteAsJsonAsync(new { error = "Refresh the page and try again." }); }
    catch (Exception ex) {
        app.Logger.LogError(ex, "Request failed");
        if (!ctx.Response.HasStarted) { ctx.Response.StatusCode = 500; await ctx.Response.WriteAsJsonAsync(new { error = "Something went wrong. Please try again." }); }
    }
});
app.UseStaticFiles(); app.UseRouting(); app.UseRateLimiter(); app.UseAuthentication(); app.UseAuthorization();
app.Use(async (ctx, next) => {
    if (ctx.Request.Path.StartsWithSegments("/api") && HttpMethods.IsPost(ctx.Request.Method))
        await ctx.RequestServices.GetRequiredService<IAntiforgery>().ValidateRequestAsync(ctx);
    await next();
});
app.MapRazorPages();
app.MapGet("/health", () => Results.Ok(new { status = "ok" }));
app.MapGet("/api/session", (HttpContext ctx, IAntiforgery csrf) => Results.Ok(new {
    csrf = csrf.GetAndStoreTokens(ctx).RequestToken,
    user = ctx.User.Identity?.IsAuthenticated == true ? new { id = ctx.User.FindFirstValue(ClaimTypes.NameIdentifier), name = ctx.User.Identity.Name, admin = ctx.User.IsInRole("Owner") } : null
}));
app.MapPost("/api/register", async (Register input, SalonDb db, HttpContext ctx) => {
    var email = (input.Email ?? "").Trim().ToLowerInvariant(); var name = (input.Name ?? "").Trim();
    if (name.Length < 2 || name.Length > 80 || !Helpers.ValidEmail(email) || !Helpers.ValidPassword(input.Password)) return Helpers.Error("Enter a name, valid email, and a password of 10–100 characters containing a letter and number.");
    if (await db.Users.AnyAsync(u => u.Email == email)) return Helpers.Error("This email is already registered. Please sign in.");
    var user = new SalonUser { Name = name, Email = email };
    user.PasswordHash = new PasswordHasher<SalonUser>().HashPassword(user, input.Password!);
    db.Users.Add(user);
    try { await db.SaveChangesAsync(); } catch (DbUpdateException) { return Helpers.Error("Unable to register this email. Try signing in."); }
    await Helpers.SignIn(ctx, user); return Results.Ok(new { success = true });
}).RequireRateLimiting("auth");
app.MapPost("/api/login", async (Login input, SalonDb db, HttpContext ctx) => {
    var email = (input.Email ?? "").Trim().ToLowerInvariant();
    var user = await db.Users.SingleOrDefaultAsync(u => u.Email == email);
    var hasher = new PasswordHasher<SalonUser>();
    var checkUser = user ?? new SalonUser();
    var hash = user?.PasswordHash ?? Helpers.DummyHash;
    if (input.Password is null || input.Password.Length > 100 || hasher.VerifyHashedPassword(checkUser, hash, input.Password) == PasswordVerificationResult.Failed || user is null)
        return Results.Json(new { error = "Email or password is incorrect." }, statusCode: 401);
    await Helpers.SignIn(ctx, user); return Results.Ok(new { success = true });
}).RequireRateLimiting("auth");
app.MapPost("/api/logout", async (HttpContext ctx) => { await ctx.SignOutAsync(); return Results.Ok(new { success = true }); }).RequireAuthorization();
app.MapGet("/api/catalog", () => Results.Ok(new { services = Catalog.Services, stylists = Catalog.Stylists, hairstyles = Catalog.Styles }));
app.MapGet("/api/slots", async (string date, int serviceId, int stylistId, SalonDb db) => {
    if (!DateOnly.TryParseExact(date, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var day) || !Helpers.AllowedDay(day)) return Helpers.Error("Choose a date within the next 60 days.");
    var service = Catalog.Services.SingleOrDefault(s => s.Id == serviceId);
    if (service is null || !Catalog.Stylists.Any(s => s.Id == stylistId)) return Helpers.Error("Choose a service and stylist.");
    var bookings = await db.Bookings.Where(b => b.Date == date && b.StylistId == stylistId && b.Status != "Cancelled").ToListAsync();
    var now = Helpers.ManilaNow();
    var slots = Enumerable.Range(0, 17).Select(i => 9 * 60 + i * 30)
        .Where(start => start + service.Minutes <= 18 * 60 && (day > DateOnly.FromDateTime(now) || start > now.Hour * 60 + now.Minute)
            && !bookings.Any(b => start < b.StartMinute + b.Duration && b.StartMinute < start + service.Minutes))
        .Select(start => $"{start / 60:00}:{start % 60:00}");
    return Results.Ok(slots);
});
app.MapPost("/api/bookings", async (BookingRequest input, SalonDb db, HttpContext ctx) => {
    var service = Catalog.Services.SingleOrDefault(s => s.Id == input.ServiceId);
    if (service is null || !Catalog.Stylists.Any(s => s.Id == input.StylistId)) return Helpers.Error("Choose a service and stylist.");
    if (!DateOnly.TryParseExact(input.Date, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var day) || !Helpers.AllowedDay(day)
        || !TimeOnly.TryParseExact(input.Time, "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var time)) return Helpers.Error("Choose a valid date and time within 60 days.");
    var start = time.Hour * 60 + time.Minute; var now = Helpers.ManilaNow();
    if (start < 540 || start % 30 != 0 || start + service.Minutes > 1080 || (day == DateOnly.FromDateTime(now) && start <= now.Hour * 60 + now.Minute)) return Helpers.Error("This appointment time is unavailable.");
    if ((input.Notes ?? "").Length > 500 || (input.Style ?? "").Length > 100) return Helpers.Error("Please shorten your notes.");
    if (!string.IsNullOrEmpty(input.Style) && !Catalog.Styles.Any(s => s.Name == input.Style)) return Helpers.Error("Choose a hairstyle from the catalog.");
    using var gate = await Helpers.BookingGate();
    await using var transaction = await db.Database.BeginTransactionAsync();
    // A PostgreSQL transaction lock serializes all booking changes, including concurrent instances.
    if (db.Database.IsNpgsql()) await db.Database.ExecuteSqlRawAsync("SELECT pg_advisory_xact_lock(742019)");
    var overlap = await db.Bookings.AnyAsync(b => b.Date == input.Date && b.StylistId == input.StylistId && b.Status != "Cancelled" && b.StartMinute < start + service.Minutes && start < b.StartMinute + b.Duration);
    if (overlap) return Results.Conflict(new { error = "Someone booked this time. Choose another slot." });
    var booking = new Booking { UserId = Helpers.UserId(ctx), ServiceId = service.Id, StylistId = input.StylistId, Date = input.Date!, StartMinute = start, Duration = service.Minutes, Price = service.Price, Notes = (input.Notes ?? "").Trim(), Style = input.Style ?? "" };
    db.Bookings.Add(booking); await db.SaveChangesAsync(); await transaction.CommitAsync();
    return Results.Ok(new { id = booking.Id });
}).RequireAuthorization();
app.MapGet("/api/bookings", async (SalonDb db, HttpContext ctx) => {
    var userId = Helpers.UserId(ctx); var owner = ctx.User.IsInRole("Owner");
    var rows = await db.Bookings.Include(b => b.User).Where(b => owner || b.UserId == userId).OrderByDescending(b => b.Date).ThenBy(b => b.StartMinute).ToListAsync();
    return Results.Ok(rows.Select(b => new { b.Id, b.Date, time = $"{b.StartMinute / 60:00}:{b.StartMinute % 60:00}", b.Status, b.Price, b.Notes, b.Style,
        service = Catalog.Services.Single(s => s.Id == b.ServiceId).Name, stylist = Catalog.Stylists.Single(s => s.Id == b.StylistId).Name,
        customer = owner ? b.User.Name : null, email = owner ? b.User.Email : null }));
}).RequireAuthorization();
app.MapPost("/api/bookings/{id:int}/status", async (int id, StatusRequest input, SalonDb db, HttpContext ctx) => {
    var booking = await db.Bookings.FindAsync(id);
    if (booking is null || (!ctx.User.IsInRole("Owner") && booking.UserId != Helpers.UserId(ctx))) return Results.NotFound();
    if (input.Status is not ("Confirmed" or "Cancelled" or "Completed")) return Helpers.Error("Invalid status.");
    if (!ctx.User.IsInRole("Owner") && input.Status != "Cancelled") return Results.Forbid();
    var allowed = (booking.Status == "Pending" && input.Status is "Confirmed" or "Cancelled") || (booking.Status == "Confirmed" && input.Status is "Completed" or "Cancelled");
    if (!allowed) return Helpers.Error("This appointment cannot be changed.");
    var appointment = DateTime.ParseExact(booking.Date, "yyyy-MM-dd", CultureInfo.InvariantCulture).AddMinutes(booking.StartMinute);
    if (!ctx.User.IsInRole("Owner") && appointment <= Helpers.ManilaNow()) return Helpers.Error("Contact the salon to change a past appointment.");
    if (input.Status == "Completed" && appointment > Helpers.ManilaNow()) return Helpers.Error("An appointment cannot be completed before its start time.");
    var oldStatus = booking.Status;
    var changed = await db.Bookings.Where(b => b.Id == id && b.Status == oldStatus).ExecuteUpdateAsync(s => s.SetProperty(b => b.Status, input.Status));
    return changed == 1 ? Results.Ok(new { success = true }) : Results.Conflict(new { error = "This booking changed. Refresh and try again." });
}).RequireAuthorization();

using (var scope = app.Services.CreateScope()) {
    var db = scope.ServiceProvider.GetRequiredService<SalonDb>(); await db.Database.EnsureCreatedAsync();
    var email = Environment.GetEnvironmentVariable("ADMIN_EMAIL")?.Trim().ToLowerInvariant();
    var password = Environment.GetEnvironmentVariable("ADMIN_PASSWORD");
    if (!string.IsNullOrWhiteSpace(email) && !string.IsNullOrWhiteSpace(password)) {
        if (!Helpers.ValidEmail(email) || !Helpers.ValidPassword(password)) throw new InvalidOperationException("ADMIN_EMAIL must be valid and ADMIN_PASSWORD must contain 10–100 characters, a letter and a number.");
        if (!await db.Users.AnyAsync(u => u.IsOwner)) {
            if (await db.Users.AnyAsync(u => u.Email == email)) throw new InvalidOperationException("Use a different bootstrap email; a customer already uses ADMIN_EMAIL.");
            var owner = new SalonUser { Email = email, Name = "Salon owner", IsOwner = true };
            owner.PasswordHash = new PasswordHasher<SalonUser>().HashPassword(owner, password); db.Users.Add(owner); await db.SaveChangesAsync();
        }
    }
}
app.Run();

public class SalonDb(DbContextOptions<SalonDb> options) : DbContext(options) {
    public DbSet<SalonUser> Users => Set<SalonUser>(); public DbSet<Booking> Bookings => Set<Booking>();
    protected override void OnModelCreating(ModelBuilder model) {
        model.Entity<SalonUser>().HasIndex(u => u.Email).IsUnique();
        model.Entity<SalonUser>().Property(u => u.Email).HasMaxLength(254);
        model.Entity<Booking>().HasIndex(b => new { b.Date, b.StylistId });
        model.Entity<Booking>().Property(b => b.Price).HasPrecision(10, 2);
        model.Entity<Booking>().HasOne(b => b.User).WithMany().HasForeignKey(b => b.UserId).OnDelete(DeleteBehavior.Restrict);
    }
}
public class SalonUser { public int Id { get; set; } public string Name { get; set; } = ""; public string Email { get; set; } = ""; public string PasswordHash { get; set; } = ""; public bool IsOwner { get; set; } }
public class Booking {
    public int Id { get; set; } public int UserId { get; set; } public SalonUser User { get; set; } = null!;
    public int ServiceId { get; set; } public int StylistId { get; set; } public string Date { get; set; } = "";
    public int StartMinute { get; set; } public int Duration { get; set; } public decimal Price { get; set; }
    public string Status { get; set; } = "Pending"; public string Notes { get; set; } = ""; public string Style { get; set; } = "";
}
public record Register(string? Name, string? Email, string? Password);
public record Login(string? Email, string? Password);
public record BookingRequest(int ServiceId, int StylistId, string? Date, string? Time, string? Notes, string? Style);
public record StatusRequest(string Status);
public static class Helpers {
    private static readonly SemaphoreSlim BookingSemaphore = new(1, 1);
    public static async Task<IDisposable> BookingGate() { await BookingSemaphore.WaitAsync(); return new Gate(); }
    private sealed class Gate : IDisposable { public void Dispose() => BookingSemaphore.Release(); }
    public static readonly string DummyHash = new PasswordHasher<SalonUser>().HashPassword(new(), "UnusedDummyPassword491!");
    public static bool ValidPassword(string? s) => s is { Length: >= 10 and <= 100 } && s.Any(char.IsLetter) && s.Any(char.IsDigit);
    public static bool ValidEmail(string s) => s.Length <= 254 && System.Net.Mail.MailAddress.TryCreate(s, out var mail) && mail.Address == s && s.Contains('.');
    public static IResult Error(string message) => Results.BadRequest(new { error = message });
    public static DateTime ManilaNow() => DateTime.UtcNow.AddHours(8);
    public static bool AllowedDay(DateOnly day) => day >= DateOnly.FromDateTime(ManilaNow()) && day <= DateOnly.FromDateTime(ManilaNow()).AddDays(60);
    public static int UserId(HttpContext ctx) => int.Parse(ctx.User.FindFirstValue(ClaimTypes.NameIdentifier)!);
    public static Task SignIn(HttpContext ctx, SalonUser user) => ctx.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme, new ClaimsPrincipal(new ClaimsIdentity(new[] {
        new Claim(ClaimTypes.NameIdentifier, user.Id.ToString()), new Claim(ClaimTypes.Name, user.Name), new Claim(ClaimTypes.Role, user.IsOwner ? "Owner" : "Customer")
    }, CookieAuthenticationDefaults.AuthenticationScheme)));
}
public record Service(int Id, string Name, string Description, int Minutes, decimal Price, string Category);
public record Stylist(int Id, string Name, string Specialty);
public record HairStyle(string Name, string Length, string[] Faces, string Description, string Art);
public static class Catalog {
    public static readonly Service[] Services = [
        new(1,"Signature haircut","A fresh shape, finished your way.",60,250,"Cut & style"),
        new(2,"Wash & blow-dry","A little polish for your everyday.",30,200,"Cut & style"),
        new(3,"Hair color","A new shade, a new kind of confidence.",120,1200,"Color"),
        new(4,"Deep conditioning","Give your hair a little extra care.",60,500,"Treatment")];
    public static readonly Stylist[] Stylists = [new(1,"Stylist A","Cuts & everyday styling"),new(2,"Stylist B","Color & hair care")];
    public static readonly HairStyle[] Styles = [
        new("Soft layered bob","Short",["Oval","Heart","Square"],"Soft layers frame the face with an easy, airy finish.","bob"),
        new("Textured pixie","Short",["Oval","Round","Heart"],"A cropped shape with extra texture and height.","pixie"),
        new("Shoulder-length waves","Medium",["Oval","Square","Oblong"],"Loose movement with a soft finish around the jaw.","waves"),
        new("Long face-framing layers","Long",["Oval","Round","Square"],"Long layers add movement and frame the face.","long"),
        new("Curtain fringe","Medium",["Oval","Heart","Oblong"],"A parted fringe with a relaxed, face-framing shape.","fringe"),
        new("Long soft waves","Long",["Oval","Heart","Oblong"],"Gentle waves bring fullness through the lengths.","longwaves")];
}
