using Microsoft.EntityFrameworkCore;
public static class CommunityEndpoints{
 public static void Map(WebApplication app){
  app.MapGet("/api/reviews",async(SalonDb db,HttpContext c)=>{
   var rows=await(from r in db.Reviews join b in db.Bookings on r.BookingId equals b.Id join u in db.Users on r.UserId equals u.Id where !r.Hidden||c.User.IsInRole("Owner") orderby r.CreatedUtc descending select new{r.Id,r.BookingId,r.Rating,r.Text,r.CreatedUtc,r.Hidden,customer=u.Name,service=b.ServiceName,stylist=b.StylistName,stylistId=b.StylistId}).Take(500).ToListAsync();var visible=rows.Where(r=>!r.Hidden).ToList();return Results.Ok(new{reviews=rows,count=visible.Count,average=visible.Count==0?0:visible.Average(r=>r.Rating)});
  });
  app.MapPost("/api/reviews",async(ReviewInput input,SalonDb db,HttpContext c)=>{
   if(input.Rating<1||input.Rating>5||(input.Text??"").Length>1000)return Helpers.Error("Use a 1–5 star rating and a review under 1,000 characters.");var b=await db.Bookings.FindAsync(input.BookingId);if(b is null||b.UserId!=Helpers.UserId(c))return Results.NotFound();if(b.Status!="Completed")return Helpers.Error("Reviews are available after a completed appointment.");if(await db.Reviews.AnyAsync(r=>r.BookingId==b.Id))return Helpers.Error("This appointment has already been reviewed.");
   db.Reviews.Add(new(){BookingId=b.Id,UserId=b.UserId,Rating=input.Rating,Text=(input.Text??"").Trim()});foreach(var owner in await db.Users.Where(u=>u.IsOwner&&u.IsActive).Select(u=>u.Id).ToListAsync())Helpers.Notify(db,owner,$"New {input.Rating}-star review for {b.ServiceName}.","review",b.Id);try{await db.SaveChangesAsync();}catch(DbUpdateException){return Helpers.Error("This appointment has already been reviewed.");}return Results.Ok(new{success=true});
  }).RequireAuthorization();
  app.MapPost("/api/reviews/{id:int}/visibility",async(int id,ReviewVisibility input,SalonDb db)=>{var r=await db.Reviews.FindAsync(id);if(r is null)return Results.NotFound();r.Hidden=input.Hidden;await db.SaveChangesAsync();return Results.Ok(new{success=true});}).RequireAuthorization(p=>p.RequireRole("Owner"));
  app.MapGet("/api/notifications",async(SalonDb db,HttpContext c)=>{var id=Helpers.UserId(c);return Results.Ok(new{unread=await db.Notifications.CountAsync(n=>n.UserId==id&&!n.Read),items=await db.Notifications.AsNoTracking().Where(n=>n.UserId==id).OrderByDescending(n=>n.CreatedUtc).Take(100).ToListAsync()});}).RequireAuthorization();
  app.MapPost("/api/notifications/read",async(SalonDb db,HttpContext c)=>{var id=Helpers.UserId(c);await db.Notifications.Where(n=>n.UserId==id&&!n.Read).ExecuteUpdateAsync(s=>s.SetProperty(n=>n.Read,true));return Results.Ok(new{success=true});}).RequireAuthorization();
  app.MapGet("/api/contacts",async(SalonDb db,HttpContext c)=>{
   var id=Helpers.UserId(c);var users=await db.Users.AsNoTracking().Where(u=>u.IsActive&&u.Id!=id).ToListAsync();var relevant=await AllowedContacts(db,c);return Results.Ok(users.Where(u=>relevant.Contains(u.Id)).Select(u=>new{u.Id,u.Name,role=u.Role}));
  }).RequireAuthorization();
  app.MapGet("/api/messages/{other:int}",async(int other,SalonDb db,HttpContext c)=>{
   var id=Helpers.UserId(c);if(!(await AllowedContacts(db,c)).Contains(other))return Results.NotFound();await db.Messages.Where(m=>m.SenderId==other&&m.ReceiverId==id&&!m.Read).ExecuteUpdateAsync(s=>s.SetProperty(m=>m.Read,true));
   return Results.Ok(await db.Messages.AsNoTracking().Where(m=>(m.SenderId==id&&m.ReceiverId==other)||(m.SenderId==other&&m.ReceiverId==id)).OrderByDescending(m=>m.CreatedUtc).Take(200).OrderBy(m=>m.CreatedUtc).Select(m=>new{m.Id,m.SenderId,m.Text,m.CreatedUtc,m.Read}).ToListAsync());
  }).RequireAuthorization();
  app.MapPost("/api/messages",async(MessageInput input,SalonDb db,HttpContext c)=>{
   var id=Helpers.UserId(c);if(!(await AllowedContacts(db,c)).Contains(input.ReceiverId))return Results.NotFound();var text=(input.Text??"").Trim();if(text.Length<1||text.Length>2000)return Helpers.Error("Messages must contain 1–2,000 characters.");var user=await db.Users.FindAsync(id);db.Messages.Add(new(){SenderId=id,ReceiverId=input.ReceiverId,Text=text});Helpers.Notify(db,input.ReceiverId,$"New message from {user!.Name}.","message");await db.SaveChangesAsync();return Results.Ok(new{success=true});
  }).RequireAuthorization();
 }
 private static async Task<HashSet<int>> AllowedContacts(SalonDb db,HttpContext c){
  var id=Helpers.UserId(c);if(c.User.IsInRole("Owner"))return(await db.Users.Where(u=>u.IsActive&&u.Id!=id).Select(u=>u.Id).ToListAsync()).ToHashSet();var owners=await db.Users.Where(u=>u.IsOwner&&u.IsActive).Select(u=>u.Id).ToListAsync();
  if(c.User.IsInRole("Staff")){owners.AddRange(await db.Users.Where(u=>u.IsActive&&!u.IsOwner&&!u.IsStaff).Select(u=>u.Id).ToListAsync());}
  else{var stylistIds=await db.Bookings.Where(b=>b.UserId==id).Select(b=>b.StylistId).Distinct().ToListAsync();owners.AddRange(await db.TeamMembers.Where(t=>t.Active&&t.UserId!=null&&stylistIds.Contains(t.Id)).Select(t=>t.UserId!.Value).ToListAsync());}
  return owners.Where(n=>n!=id).ToHashSet();
 }
}
public record ReviewInput(int BookingId,int Rating,string? Text);
public record ReviewVisibility(bool Hidden);
public record MessageInput(int ReceiverId,string? Text);
