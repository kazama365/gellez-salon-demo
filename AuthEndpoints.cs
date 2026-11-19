using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

public sealed class EmailSender(IHttpClientFactory clients,IWebHostEnvironment environment){
 public bool DevelopmentSink=>environment.IsDevelopment()&&!string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("DEV_EMAIL_DIR"));
 public bool Enabled=>DevelopmentSink||(!string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("EMAIL_API_KEY"))&&Helpers.ValidEmail(Environment.GetEnvironmentVariable("EMAIL_FROM")??"")&&Environment.GetEnvironmentVariable("EMAIL_PROVIDER") is "brevo" or "resend");
 public async Task<bool> Send(string to,string subject,string text){
  if(DevelopmentSink){var folder=Environment.GetEnvironmentVariable("DEV_EMAIL_DIR")!;Directory.CreateDirectory(folder);await File.WriteAllTextAsync(Path.Combine(folder,Guid.NewGuid()+".json"),System.Text.Json.JsonSerializer.Serialize(new{to,subject,text}));return true;}
  if(!Enabled)return false;var provider=Environment.GetEnvironmentVariable("EMAIL_PROVIDER");var from=Environment.GetEnvironmentVariable("EMAIL_FROM")!;
  using var request=new HttpRequestMessage(HttpMethod.Post,provider=="brevo"?"https://api.brevo.com/v3/smtp/email":"https://api.resend.com/emails");
  if(provider=="brevo"){request.Headers.Add("api-key",Environment.GetEnvironmentVariable("EMAIL_API_KEY"));request.Content=JsonContent.Create(new{sender=new{name="Gellez Beauty Salon",email=from},to=new[]{new{email=to}},subject,textContent=text});}
  else{request.Headers.Authorization=new("Bearer",Environment.GetEnvironmentVariable("EMAIL_API_KEY"));request.Content=JsonContent.Create(new{from=$"Gellez Beauty Salon <{from}>",to=new[]{to},subject,text});}
  try{using var client=clients.CreateClient();client.Timeout=TimeSpan.FromSeconds(20);using var response=await client.SendAsync(request);return response.IsSuccessStatusCode;}catch(HttpRequestException){return false;}catch(TaskCanceledException){return false;}
 }
}
public static class AuthEndpoints{
 private static readonly byte[] Pepper=RandomNumberGenerator.GetBytes(32);
 private static string Hash(string id,string code)=>Convert.ToHexString(HMACSHA256.HashData(Pepper,Encoding.UTF8.GetBytes(id+":"+code)));
 public static void Map(WebApplication app){
  app.MapGet("/api/session",async(HttpContext c,IAntiforgery csrf,SalonDb db,EmailSender email)=>{
   var u=c.User.Identity?.IsAuthenticated==true?await db.Users.AsNoTracking().SingleAsync(x=>x.Id==Helpers.UserId(c)):null;
   var team=u is null?null:await db.TeamMembers.AsNoTracking().SingleOrDefaultAsync(t=>t.UserId==u.Id&&t.Active);
   return Results.Ok(new{csrf=csrf.GetAndStoreTokens(c).RequestToken,user=u is null?null:new{id=u.Id,name=u.Name,email=u.Email,role=u.Role,admin=u.IsOwner,staff=u.IsStaff,stylistId=team?.Id,emailVerified=u.EmailVerified},emailVerificationEnabled=email.Enabled});
  });
  app.MapPost("/api/register",async(RegisterInput input,SalonDb db,HttpContext c,EmailSender email)=>{
   var address=(input.Email??"").Trim().ToLowerInvariant();var name=(input.Name??"").Trim();if(name.Length<2||name.Length>80||!Helpers.ValidEmail(address)||!Helpers.ValidPassword(input.Password))return Helpers.Error("Enter a name, valid email, and a 10–100 character password with a letter and number.");
   if(await db.Users.AnyAsync(u=>u.Email==address))return Helpers.Error("This email is registered. Sign in or reset your password.");var user=new SalonUser{Name=name,Email=address};user.PasswordHash=new PasswordHasher<SalonUser>().HashPassword(user,input.Password!);db.Users.Add(user);
   try{await db.SaveChangesAsync();}catch(DbUpdateException){return Helpers.Error("This email is already registered.");}
   foreach(var owner in await db.Users.Where(u=>u.IsOwner&&u.IsActive).Select(u=>u.Id).ToListAsync())Helpers.Notify(db,owner,$"New customer account: {user.Name}.","account");await db.SaveChangesAsync();return await Authenticate(user,"registration",db,c,email);
  }).RequireRateLimiting("auth");
  app.MapPost("/api/login",async(LoginInput input,SalonDb db,HttpContext c,EmailSender email)=>{
   var user=await db.Users.SingleOrDefaultAsync(u=>u.Email==(input.Email??"").Trim().ToLowerInvariant()&&u.IsActive);
   if(user is null){_ =new PasswordHasher<SalonUser>().VerifyHashedPassword(new(),Helpers.DummyHash,(input.Password??"")[..Math.Min(input.Password?.Length??0,100)]);return Helpers.Error("Email or password is incorrect.",401);}
   if(!Helpers.PasswordMatches(user,input.Password))return Helpers.Error("Email or password is incorrect.",401);return await Authenticate(user,"login",db,c,email);
  }).RequireRateLimiting("auth");
  app.MapPost("/api/auth/verify",async(VerifyInput input,SalonDb db,HttpContext c)=>{
   using var gate=await Helpers.MutationGate();await using var tx=await db.Database.BeginTransactionAsync();await Helpers.Lock(db);
   var challenge=await db.AuthChallenges.FindAsync(input.ChallengeId??"");if(challenge is null||challenge.Used||challenge.ExpiresUtc<Helpers.Now()||challenge.Attempts>=5)return Helpers.Error("This code expired or has already been used. Request a new code.");
   challenge.Attempts++;var actual=Hash(challenge.Id,input.Code??"");if(!CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(actual),Encoding.UTF8.GetBytes(challenge.CodeHash))){await db.SaveChangesAsync();await tx.CommitAsync();return Helpers.Error("Incorrect verification code.");}
   var user=await db.Users.FindAsync(challenge.UserId);if(user is null||!user.IsActive)return Helpers.Error("Account unavailable.",403);
   if(challenge.Purpose=="reset"){if(!Helpers.ValidPassword(input.NewPassword))return Helpers.Error("Use 10–100 characters with a letter and number.");user.PasswordHash=new PasswordHasher<SalonUser>().HashPassword(user,input.NewPassword!);user.SecurityStamp=Guid.NewGuid().ToString("N");}
   challenge.Used=true;user.EmailVerified=true;await db.SaveChangesAsync();await tx.CommitAsync();await Helpers.SignIn(c,user);return Results.Ok(new{authenticated=true});
  }).RequireRateLimiting("auth");
  app.MapPost("/api/auth/resend",async(ResendInput input,SalonDb db,HttpContext c,EmailSender email)=>{
   var old=await db.AuthChallenges.FindAsync(input.ChallengeId??"");if(old is null||old.Used)return Helpers.Error("Request a new sign-in code.");var user=await db.Users.FindAsync(old.UserId);if(user is null||!user.IsActive)return Helpers.Error("Account unavailable.");
   var result=await Challenge(user,old.Purpose,db,email);if(result.StatusCode==200){old.Used=true;await db.SaveChangesAsync();}return Results.Json(result.Body,statusCode:result.StatusCode);
  }).RequireRateLimiting("auth");
  app.MapPost("/api/auth/reset",async(ResetInput input,SalonDb db,EmailSender email)=>{
   if(!email.Enabled)return Helpers.Error("Password recovery needs the salon's email service. Contact the owner.",503);var user=await db.Users.SingleOrDefaultAsync(u=>u.Email==(input.Email??"").Trim().ToLowerInvariant()&&u.IsActive);
   if(user is null)return Results.Ok(new{requiresVerification=true,challengeId=Guid.NewGuid().ToString("N"),message="If this account exists, a verification code has been sent."});var result=await Challenge(user,"reset",db,email);return Results.Json(result.Body,statusCode:result.StatusCode);
  }).RequireRateLimiting("auth");
  app.MapPost("/api/logout",async(HttpContext c)=>{await c.SignOutAsync();return Results.Ok(new{success=true});}).RequireAuthorization();
  app.MapGet("/api/profile",async(SalonDb db,HttpContext c)=>{var u=await db.Users.AsNoTracking().SingleAsync(u=>u.Id==Helpers.UserId(c));var team=await db.TeamMembers.AsNoTracking().SingleOrDefaultAsync(t=>t.UserId==u.Id&&t.Active);return Results.Ok(new{u.Name,u.Email,role=u.Role,u.EmailVerified,services=team is null?Array.Empty<int>():Helpers.Skills(team.Skills).ToArray(),bio=team?.Bio??""});}).RequireAuthorization();
  app.MapPost("/api/profile",async(ProfileInput input,SalonDb db,HttpContext c)=>{
   var u=await db.Users.FindAsync(Helpers.UserId(c));if(u is null)return Results.NotFound();var name=(input.Name??"").Trim();if(name.Length<2||name.Length>80)return Helpers.Error("Your display name must contain 2–80 characters.");
   if(!string.IsNullOrEmpty(input.NewPassword)){if(!Helpers.PasswordMatches(u,input.CurrentPassword))return Helpers.Error("Current password is incorrect.");if(!Helpers.ValidPassword(input.NewPassword))return Helpers.Error("Use 10–100 characters with a letter and number.");u.PasswordHash=new PasswordHasher<SalonUser>().HashPassword(u,input.NewPassword);}
   var team=await db.TeamMembers.SingleOrDefaultAsync(t=>t.UserId==u.Id&&t.Active);if(team is not null){team.Name=name;if(input.Services is not null){var ids=await db.ServiceItems.Where(s=>s.Active&&input.Services.Contains(s.Id)).Select(s=>s.Id).ToListAsync();if(ids.Count==0)return Helpers.Error("Select at least one service.");team.Skills=string.Join(',',ids);}if((input.Bio??"").Length>500)return Helpers.Error("Biography must be under 500 characters.");team.Bio=(input.Bio??"").Trim();}
   u.Name=name;u.SecurityStamp=Guid.NewGuid().ToString("N");await db.SaveChangesAsync();await Helpers.SignIn(c,u);return Results.Ok(new{success=true});
  }).RequireAuthorization();
 }
 private static async Task<IResult> Authenticate(SalonUser user,string purpose,SalonDb db,HttpContext c,EmailSender email){if(!email.Enabled){await Helpers.SignIn(c,user);return Results.Ok(new{authenticated=true,verificationEnabled=false});}var result=await Challenge(user,purpose,db,email);return Results.Json(result.Body,statusCode:result.StatusCode);}
 private static async Task<(int StatusCode,object Body)> Challenge(SalonUser user,string purpose,SalonDb db,EmailSender email){
  if(await db.AuthChallenges.AnyAsync(x=>x.UserId==user.Id&&x.CreatedUtc>Helpers.Now()-60000&&!x.Used))return(429,new{error="Please wait one minute before requesting another code."});
  var code=RandomNumberGenerator.GetInt32(100000,1000000).ToString();var challenge=new AuthChallenge{UserId=user.Id,Purpose=purpose,ExpiresUtc=Helpers.Now()+600000};challenge.CodeHash=Hash(challenge.Id,code);db.AuthChallenges.Add(challenge);await db.SaveChangesAsync();
  if(!await email.Send(user.Email,"Your Gellez verification code",$"Your Gellez Beauty Salon verification code is {code}. It expires in 10 minutes. Do not share it with anyone.")){challenge.Used=true;await db.SaveChangesAsync();return(503,new{error="Verification email could not be sent. Check the sender setup or try again later."});}
  return(200,new{requiresVerification=true,challengeId=challenge.Id,expiresIn=600,message="Enter the verification code sent to your email."});
 }
}
public record RegisterInput(string? Name,string? Email,string? Password);
public record LoginInput(string? Email,string? Password);
public record VerifyInput(string? ChallengeId,string? Code,string? NewPassword);
public record ResendInput(string? ChallengeId);
public record ResetInput(string? Email);
public record ProfileInput(string? Name,string? CurrentPassword,string? NewPassword,int[]? Services,string? Bio);
