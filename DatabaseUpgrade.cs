using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
// All SQL identifiers below come from the fixed schema lists in this file, never request data.
#pragma warning disable EF1002
public static class DatabaseUpgrade{
 public static async Task Run(SalonDb db){
  await db.Database.OpenConnectionAsync();if(db.Database.IsNpgsql())await db.Database.ExecuteSqlRawAsync("SELECT pg_advisory_lock(742020)");
  try{
   await db.Database.EnsureCreatedAsync();
   var additions=new(string Table,string Column,string Definition)[]{("Users","IsStaff","boolean NOT NULL DEFAULT FALSE"),("Users","IsActive","boolean NOT NULL DEFAULT TRUE"),("Users","EmailVerified","boolean NOT NULL DEFAULT FALSE"),("Users","SecurityStamp","text NOT NULL DEFAULT ''"),("Users","CreatedUtc","bigint NOT NULL DEFAULT 0"),("Bookings","StyleId","text NOT NULL DEFAULT ''"),("Bookings","ServiceName","text NOT NULL DEFAULT ''"),("Bookings","StylistName","text NOT NULL DEFAULT ''"),("Bookings","Revision","integer NOT NULL DEFAULT 0"),("Bookings","ReferenceImage",db.Database.IsNpgsql()?"bytea NULL":"blob NULL"),("Bookings","CreatedUtc","bigint NOT NULL DEFAULT 0")};
   foreach(var add in additions){await using var command=db.Database.GetDbConnection().CreateCommand();command.CommandText=db.Database.IsNpgsql()?"SELECT column_name FROM information_schema.columns WHERE table_schema='public' AND table_name=@table":"PRAGMA table_info(\""+add.Table+"\")";if(db.Database.IsNpgsql()){var p=command.CreateParameter();p.ParameterName="table";p.Value=add.Table;command.Parameters.Add(p);}var found=false;await using(var reader=await command.ExecuteReaderAsync()){while(await reader.ReadAsync())if(reader.GetString(db.Database.IsNpgsql()?0:1)==add.Column)found=true;}if(!found)await db.Database.ExecuteSqlRawAsync($"ALTER TABLE \"{add.Table}\" ADD COLUMN \"{add.Column}\" {add.Definition}");}
   var script=db.Database.GenerateCreateScript().Replace("CREATE TABLE ","CREATE TABLE IF NOT EXISTS ").Replace("CREATE UNIQUE INDEX ","CREATE UNIQUE INDEX IF NOT EXISTS ").Replace("CREATE INDEX ","CREATE INDEX IF NOT EXISTS ");await db.Database.ExecuteSqlRawAsync(script);
   foreach(var user in await db.Users.Where(u=>u.SecurityStamp=="").ToListAsync())user.SecurityStamp=Guid.NewGuid().ToString("N");
   if(!await db.ServiceItems.AnyAsync())db.ServiceItems.AddRange(Catalog.SeedServices());
   if(!await db.TeamMembers.AnyAsync())db.TeamMembers.AddRange(new TeamMember{Id=1,Name="Stylist A",Bio="Sample profile. The owner can update it."},new TeamMember{Id=2,Name="Stylist B",Bio="Sample profile. The owner can update it."});
   var email=Environment.GetEnvironmentVariable("ADMIN_EMAIL")?.Trim().ToLowerInvariant();var password=Environment.GetEnvironmentVariable("ADMIN_PASSWORD");
   if(!await db.Users.AnyAsync(u=>u.IsOwner)&&!string.IsNullOrEmpty(email)&&!string.IsNullOrEmpty(password)){if(!Helpers.ValidEmail(email)||!Helpers.ValidPassword(password))throw new InvalidOperationException("A valid owner email and strong initial password are required.");if(await db.Users.AnyAsync(u=>u.Email==email))throw new InvalidOperationException("Owner bootstrap email already belongs to another account.");var owner=new SalonUser{Name="Salon owner",Email=email,IsOwner=true,EmailVerified=true};owner.PasswordHash=new PasswordHasher<SalonUser>().HashPassword(owner,password);db.Users.Add(owner);}
   await db.SaveChangesAsync();if(db.Database.IsNpgsql())foreach(var table in new[]{"ServiceItems","TeamMembers"})await db.Database.ExecuteSqlRawAsync($"SELECT setval(pg_get_serial_sequence('\"{table}\"','Id'),COALESCE((SELECT MAX(\"Id\") FROM \"{table}\"),1),true)");foreach(var owner in await db.Users.Where(u=>u.IsOwner&&u.IsActive).ToListAsync())if(!await db.TeamMembers.AnyAsync(t=>t.UserId==owner.Id))db.TeamMembers.Add(new(){Name=owner.Name,UserId=owner.Id,Bio="Salon owner and stylist."});await db.SaveChangesAsync();
   var services=await db.ServiceItems.ToDictionaryAsync(s=>s.Id);var stylists=await db.TeamMembers.ToDictionaryAsync(t=>t.Id);foreach(var b in await db.Bookings.Where(b=>b.ServiceName==""||b.StylistName=="").ToListAsync()){if(b.ServiceName=="")b.ServiceName=services.GetValueOrDefault(b.ServiceId)?.Name??"Previous service";if(b.StylistName=="")b.StylistName=stylists.GetValueOrDefault(b.StylistId)?.Name??"Previous stylist";}await db.SaveChangesAsync();
   if(db.Database.IsNpgsql())foreach(var table in new[]{"ServiceItems","TeamMembers"})await db.Database.ExecuteSqlRawAsync($"SELECT setval(pg_get_serial_sequence('\"{table}\"','Id'),COALESCE((SELECT MAX(\"Id\") FROM \"{table}\"),1),true)");
  }finally{if(db.Database.IsNpgsql())await db.Database.ExecuteSqlRawAsync("SELECT pg_advisory_unlock(742020)");await db.Database.CloseConnectionAsync();}
 }
}

