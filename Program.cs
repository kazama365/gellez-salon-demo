using System.Security.Claims;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;

var builder=WebApplication.CreateBuilder(args);
var connection=Environment.GetEnvironmentVariable("DATABASE_CONNECTION");
if(!builder.Environment.IsDevelopment()&&string.IsNullOrWhiteSpace(connection))throw new InvalidOperationException("Set DATABASE_CONNECTION to PostgreSQL.");
builder.Services.AddDbContext<SalonDb>(o=>{if(string.IsNullOrWhiteSpace(connection))o.UseSqlite(Environment.GetEnvironmentVariable("LOCAL_DATABASE")??"Data Source=salon-demo.db");else o.UseNpgsql(connection);});
builder.Services.AddRazorPages(options=>{
 foreach(var route in new[]{"/services","/haircuts","/try-on","/booking","/dashboard/{section?}"})
  options.Conventions.AddPageRoute("/Index",route);
});builder.Services.AddHttpClient();builder.Services.AddSingleton<EmailSender>();
builder.Services.AddDataProtection().PersistKeysToFileSystem(new DirectoryInfo(builder.Environment.IsDevelopment()?Path.Combine(builder.Environment.ContentRootPath,".local-keys"):"/tmp/gellez-keys"));
builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme).AddCookie(o=>{
 o.Cookie.Name="Gellez.Session";o.Cookie.HttpOnly=true;o.Cookie.SameSite=SameSiteMode.Lax;o.Cookie.SecurePolicy=builder.Environment.IsDevelopment()?CookieSecurePolicy.SameAsRequest:CookieSecurePolicy.Always;
 o.ExpireTimeSpan=TimeSpan.FromHours(8);o.SlidingExpiration=true;
 o.Events.OnRedirectToLogin=c=>{c.Response.StatusCode=401;return Task.CompletedTask;};o.Events.OnRedirectToAccessDenied=c=>{c.Response.StatusCode=403;return Task.CompletedTask;};
 o.Events.OnValidatePrincipal=async c=>{var db=c.HttpContext.RequestServices.GetRequiredService<SalonDb>();var id=c.Principal?.FindFirstValue(ClaimTypes.NameIdentifier);var user=int.TryParse(id,out var n)?await db.Users.AsNoTracking().SingleOrDefaultAsync(u=>u.Id==n):null;if(user is null||!user.IsActive||user.SecurityStamp!=c.Principal?.FindFirstValue("stamp")){c.RejectPrincipal();await c.HttpContext.SignOutAsync();}};
});
builder.Services.AddAuthorization();builder.Services.AddAntiforgery(o=>{o.HeaderName="X-CSRF-TOKEN";o.Cookie.SameSite=SameSiteMode.Strict;o.Cookie.SecurePolicy=builder.Environment.IsDevelopment()?CookieSecurePolicy.SameAsRequest:CookieSecurePolicy.Always;});
builder.Services.AddRateLimiter(o=>{o.RejectionStatusCode=429;o.AddPolicy("auth",ctx=>RateLimitPartition.GetFixedWindowLimiter(ctx.Connection.RemoteIpAddress?.ToString()??"unknown",_=>new FixedWindowRateLimiterOptions{PermitLimit=30,Window=TimeSpan.FromMinutes(5),QueueLimit=0}));});
var app=builder.Build();Catalog.Load(Path.Combine(app.Environment.WebRootPath,"catalog","catalog.json"));
app.Use(async(ctx,next)=>{
 ctx.Response.Headers["X-Content-Type-Options"]="nosniff";ctx.Response.Headers["Referrer-Policy"]="same-origin";
 ctx.Response.Headers["Content-Security-Policy"]="default-src 'self'; img-src 'self' data: blob:; media-src 'self' blob:; style-src 'self'; script-src 'self' 'wasm-unsafe-eval' https://cdn.jsdelivr.net; connect-src 'self' https://cdn.jsdelivr.net; worker-src 'self' blob:; frame-ancestors 'none'; base-uri 'self'; form-action 'self'";
 ctx.Response.Headers["Permissions-Policy"]="camera=(self), microphone=()";if(ctx.Request.Path.StartsWithSegments("/api"))ctx.Response.Headers.CacheControl="no-cache, no-store";
 try{await next();}catch(AntiforgeryValidationException){ctx.Response.StatusCode=400;await ctx.Response.WriteAsJsonAsync(new{error="Refresh this page and try again."});}catch(Exception ex){app.Logger.LogError(ex,"Request failed");if(!ctx.Response.HasStarted){ctx.Response.StatusCode=500;await ctx.Response.WriteAsJsonAsync(new{error="The request could not be completed. Please try again."});}}
});
var contentTypes=new Microsoft.AspNetCore.StaticFiles.FileExtensionContentTypeProvider();contentTypes.Mappings[".task"]="application/octet-stream";contentTypes.Mappings[".tflite"]="application/octet-stream";contentTypes.Mappings[".mjs"]="text/javascript";
app.UseStaticFiles(new StaticFileOptions{ContentTypeProvider=contentTypes});app.UseRouting();app.UseRateLimiter();app.UseAuthentication();app.UseAuthorization();
app.Use(async(ctx,next)=>{if(ctx.Request.Path.StartsWithSegments("/api")&&HttpMethods.IsPost(ctx.Request.Method))await ctx.RequestServices.GetRequiredService<IAntiforgery>().ValidateRequestAsync(ctx);await next();});
app.MapRazorPages();app.MapGet("/health",()=>Results.Ok(new{status="ok",version=2}));AuthEndpoints.Map(app);SalonEndpoints.Map(app);CommunityEndpoints.Map(app);ManagementEndpoints.Map(app);
using(var scope=app.Services.CreateScope())await DatabaseUpgrade.Run(scope.ServiceProvider.GetRequiredService<SalonDb>());
app.Run();
