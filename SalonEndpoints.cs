using System.Buffers.Binary;
using System.Globalization;
using Microsoft.EntityFrameworkCore;

public static class SalonEndpoints{
 public static void Map(WebApplication app){
  app.MapGet("/api/catalog",async(SalonDb db)=>{
   var services=await db.ServiceItems.AsNoTracking().Where(s=>s.Active).OrderBy(s=>s.Id).ToListAsync();var team=await db.TeamMembers.AsNoTracking().Where(t=>t.Active).OrderBy(t=>t.Id).ToListAsync();var prices=await db.StylePrices.AsNoTracking().ToDictionaryAsync(x=>x.StyleId);
   var reviewStats=await(from review in db.Reviews join b in db.Bookings on review.BookingId equals b.Id where !review.Hidden select new{b.StylistId,review.Rating}).ToListAsync();
   return Results.Ok(new{services,stylists=team.Select(t=>new{t.Id,t.UserId,t.Name,t.Bio,services=Helpers.Skills(t.Skills),rating=reviewStats.Where(r=>r.StylistId==t.Id).Select(r=>(double?)r.Rating).Average(),reviewCount=reviewStats.Count(r=>r.StylistId==t.Id)}),hairstyles=Catalog.Styles.Where(s=>!prices.TryGetValue(s.Id,out var p)||p.Active).Select(s=>new{s.Id,s.Name,s.Audience,s.Length,s.Faces,s.Description,s.Image,s.Overlay,price=prices.TryGetValue(s.Id,out var p)?p.Price:s.Price})});
  });
  app.MapGet("/api/slots",async(string date,int serviceId,int stylistId,int? excludeBookingId,SalonDb db,HttpContext c)=>{
   if(!Helpers.TryDay(date,out var day)||!Helpers.AllowedDay(day))return Helpers.Error("Choose a date in the next 60 days.");var service=await db.ServiceItems.AsNoTracking().SingleOrDefaultAsync(s=>s.Id==serviceId&&s.Active);var team=await db.TeamMembers.AsNoTracking().SingleOrDefaultAsync(t=>t.Id==stylistId&&t.Active);
   if(service is null||team is null||!Helpers.Skills(team.Skills).Contains(serviceId))return Helpers.Error("Choose a stylist who provides this service.");
   if(excludeBookingId.HasValue){var own=await db.Bookings.FindAsync(excludeBookingId.Value);if(own is null||c.User.Identity?.IsAuthenticated!=true||(own.UserId!=Helpers.UserId(c)&&!await Helpers.CanManage(db,c,own)))return Results.NotFound();}
   var bookings=await db.Bookings.AsNoTracking().Where(b=>b.Date==date&&b.StylistId==stylistId&&b.Status!="Cancelled"&&b.Id!=excludeBookingId).ToListAsync();var now=Helpers.ManilaNow();
   return Results.Ok(Enumerable.Range(0,18).Select(i=>540+i*30).Where(start=>start+service.Minutes<=1080&&(day>DateOnly.FromDateTime(now)||start>now.Hour*60+now.Minute)&&!bookings.Any(b=>start<b.StartMinute+b.Duration&&b.StartMinute<start+service.Minutes)).Select(Helpers.Time));
  });
  app.MapPost("/api/bookings",async(BookingInput input,SalonDb db,HttpContext c)=>{
   if((input.Notes??"").Length>500)return Helpers.Error("Notes must be under 500 characters.");var photo=ReadPhoto(input.ReferenceImage);if(photo.Error is not null)return Helpers.Error(photo.Error);
   using var gate=await Helpers.MutationGate();await using var tx=await db.Database.BeginTransactionAsync();await Helpers.Lock(db);
   var plan=await Plan(input,db);if(plan.Error is not null)return Helpers.Error(plan.Error);var p=plan.Value!;
   if(await Overlap(db,input.Date!,input.StylistId,p.Start,p.Service.Minutes,0))return Helpers.Error("This time was just booked. Choose another slot.",409);
   var b=new Booking{UserId=Helpers.UserId(c),ServiceId=p.Service.Id,StylistId=p.Team.Id,ServiceName=p.Service.Name,StylistName=p.Team.Name,Date=input.Date!,StartMinute=p.Start,Duration=p.Service.Minutes,Price=p.Price,Notes=(input.Notes??"").Trim(),Style=p.Style?.Name??"",StyleId=p.Style?.Id??"",ReferenceImage=photo.Bytes};
   db.Bookings.Add(b);await db.SaveChangesAsync();await Helpers.NotifyAppointment(db,b,b.UserId,$"New appointment #{b.Id}: {b.ServiceName}, {b.Date} at {Helpers.Time(b.StartMinute)}.");await db.SaveChangesAsync();await tx.CommitAsync();return Results.Ok(new{id=b.Id});
  }).RequireAuthorization();
  app.MapGet("/api/bookings",async(SalonDb db,HttpContext c)=>{
   var id=Helpers.UserId(c);var query=db.Bookings.AsNoTracking().Include(b=>b.User).AsQueryable();
   if(c.User.IsInRole("Staff")){var teams=await db.TeamMembers.Where(t=>t.UserId==id&&t.Active).Select(t=>t.Id).ToListAsync();query=query.Where(b=>teams.Contains(b.StylistId));}else if(!c.User.IsInRole("Owner"))query=query.Where(b=>b.UserId==id);
   var bookings=await query.OrderByDescending(b=>b.Date).ThenBy(b=>b.StartMinute).Take(1000).ToListAsync();var reviews=await db.Reviews.Select(r=>r.BookingId).ToListAsync();var events=await db.AppointmentEvents.Where(e=>bookings.Select(b=>b.Id).Contains(e.BookingId)).OrderByDescending(e=>e.CreatedUtc).ToListAsync();
   return Results.Ok(bookings.Select(b=>new{b.Id,b.Date,time=Helpers.Time(b.StartMinute),b.StartMinute,b.Duration,b.Status,b.Price,b.Notes,b.Style,b.StyleId,b.ServiceId,b.StylistId,service=b.ServiceName,stylist=b.StylistName,customer=Helpers.Manager(c)?b.User.Name:null,email=Helpers.Manager(c)?b.User.Email:null,customerId=Helpers.Manager(c)?(int?)b.UserId:null,b.Revision,hasReference=b.ReferenceImage!=null,canReview=b.UserId==id&&b.Status=="Completed"&&!reviews.Contains(b.Id),events=events.Where(e=>e.BookingId==b.Id).Select(e=>new{e.Text,e.CreatedUtc})}));
  }).RequireAuthorization();
  app.MapGet("/api/bookings/{id:int}/reference",async(int id,SalonDb db,HttpContext c)=>{var b=await db.Bookings.FindAsync(id);if(b is null||b.ReferenceImage is null||(b.UserId!=Helpers.UserId(c)&&!await Helpers.CanManage(db,c,b)))return Results.NotFound();return Results.File(b.ReferenceImage,"image/png");}).RequireAuthorization();
  app.MapPost("/api/bookings/{id:int}/reschedule",async(int id,BookingInput input,SalonDb db,HttpContext c)=>{
   using var gate=await Helpers.MutationGate();await using var tx=await db.Database.BeginTransactionAsync();await Helpers.Lock(db);var b=await db.Bookings.FindAsync(id);
   if(b is null||(b.UserId!=Helpers.UserId(c)&&!await Helpers.CanManage(db,c,b)))return Results.NotFound();if(b.Status is not("Pending" or "Confirmed")||!Future(b))return Helpers.Error("Only future pending or confirmed appointments can be rescheduled.");if(input.Revision!=b.Revision)return Helpers.Error("This appointment changed. Refresh and try again.",409);
   var request=input with{ServiceId=b.ServiceId,StylistId=b.StylistId,StyleId=b.StyleId};var plan=await Plan(request,db);if(plan.Error is not null)return Helpers.Error(plan.Error);var p=plan.Value!;if(await Overlap(db,input.Date!,b.StylistId,p.Start,b.Duration,b.Id))return Helpers.Error("That time is unavailable.",409);
   if(p.Start+b.Duration>1080)return Helpers.Error("The original service duration would extend beyond closing time.");var previous=$"{b.Date} {Helpers.Time(b.StartMinute)}";b.Date=input.Date!;b.StartMinute=p.Start;b.Status="Pending";b.Revision++;await Helpers.NotifyAppointment(db,b,Helpers.UserId(c),$"Appointment #{b.Id} rescheduled from {previous} to {b.Date} {Helpers.Time(b.StartMinute)}. Approval is required again.");await db.SaveChangesAsync();await tx.CommitAsync();return Results.Ok(new{success=true});
  }).RequireAuthorization();
  app.MapPost("/api/bookings/{id:int}/status",async(int id,StatusInput input,SalonDb db,HttpContext c)=>{
   using var gate=await Helpers.MutationGate();await using var tx=await db.Database.BeginTransactionAsync();await Helpers.Lock(db);var b=await db.Bookings.FindAsync(id);if(b is null||(b.UserId!=Helpers.UserId(c)&&!await Helpers.CanManage(db,c,b)))return Results.NotFound();
   var manager=await Helpers.CanManage(db,c,b);if(!manager&&input.Status!="Cancelled")return Results.Forbid();if(input.Status is not("Confirmed" or "Cancelled" or "Completed"))return Helpers.Error("Invalid appointment status.");
   if(!((b.Status=="Pending"&&input.Status is "Confirmed" or "Cancelled")||(b.Status=="Confirmed"&&input.Status is "Completed" or "Cancelled")))return Helpers.Error("This appointment cannot make that status change.");
   if(!manager&&!Future(b))return Helpers.Error("Contact the salon to change a past appointment.");if(input.Status=="Completed"&&Future(b))return Helpers.Error("An appointment cannot be completed before its start time.");if(input.Revision.HasValue&&input.Revision!=b.Revision)return Helpers.Error("This appointment changed. Refresh it.",409);
   b.Status=input.Status;b.Revision++;await Helpers.NotifyAppointment(db,b,Helpers.UserId(c),$"Appointment #{b.Id} was {input.Status.ToLowerInvariant()}.");await db.SaveChangesAsync();await tx.CommitAsync();return Results.Ok(new{success=true});
  }).RequireAuthorization();
 }
 public static bool Future(Booking b)=>DateTime.ParseExact(b.Date,"yyyy-MM-dd",CultureInfo.InvariantCulture).AddMinutes(b.StartMinute)>Helpers.ManilaNow();
 private static Task<bool> Overlap(SalonDb db,string date,int stylist,int start,int duration,int except)=>db.Bookings.AnyAsync(b=>b.Date==date&&b.StylistId==stylist&&b.Status!="Cancelled"&&b.Id!=except&&b.StartMinute<start+duration&&start<b.StartMinute+b.Duration);
 private sealed record BookingPlan(ServiceItem Service,TeamMember Team,int Start,decimal Price,HairStyle? Style);
 private static async Task<(BookingPlan? Value,string? Error)> Plan(BookingInput input,SalonDb db){
  if(!Helpers.TryDay(input.Date,out var day)||!Helpers.AllowedDay(day)||!TimeOnly.TryParseExact(input.Time,"HH:mm",CultureInfo.InvariantCulture,DateTimeStyles.None,out var time))return(null,"Choose a date and time within the next 60 days.");
  var service=await db.ServiceItems.SingleOrDefaultAsync(s=>s.Id==input.ServiceId&&s.Active);var team=await db.TeamMembers.SingleOrDefaultAsync(t=>t.Id==input.StylistId&&t.Active);if(service is null||team is null||!Helpers.Skills(team.Skills).Contains(input.ServiceId))return(null,"Choose an available service and qualified stylist.");
  var start=time.Hour*60+time.Minute;var now=Helpers.ManilaNow();if(start<540||start%30!=0||start+service.Minutes>1080||(day==DateOnly.FromDateTime(now)&&start<=now.Hour*60+now.Minute))return(null,"This time is outside available salon hours.");
  var style=string.IsNullOrWhiteSpace(input.StyleId)?null:Catalog.Styles.SingleOrDefault(s=>s.Id==input.StyleId);if(!string.IsNullOrWhiteSpace(input.StyleId)&&style is null)return(null,"Choose a haircut from the catalog.");var price=service.Price;
  if(style is not null){var settings=await db.StylePrices.FindAsync(style.Id);if(settings is{Active:false})return(null,"This haircut is no longer available.");if(service.Id==1)price=settings?.Price??style.Price;}
  return(new(service,team,start,price,style),null);
 }
 private static(byte[]? Bytes,string? Error) ReadPhoto(string? value){
  if(string.IsNullOrWhiteSpace(value))return(null,null);if(!value.StartsWith("data:image/png;base64,")||value.Length>410000)return(null,"Reference photos must be PNG images under 300 KB.");
  try{var bytes=Convert.FromBase64String(value[22..]);if(bytes.Length>300000||bytes.Length<24||!bytes.AsSpan(0,8).SequenceEqual(new byte[]{137,80,78,71,13,10,26,10}))return(null,"Invalid PNG reference image.");var width=BinaryPrimitives.ReadInt32BigEndian(bytes.AsSpan(16,4));var height=BinaryPrimitives.ReadInt32BigEndian(bytes.AsSpan(20,4));if(width<1||height<1||width>1280||height>1280)return(null,"Reference image dimensions must be at most 1280 pixels.");return(bytes,null);}catch(FormatException){return(null,"Invalid reference image.");}
 }
}
public record BookingInput(int ServiceId,int StylistId,string? Date,string? Time,string? Notes,string? StyleId,string? ReferenceImage,int? Revision);
public record StatusInput(string Status,int? Revision);
