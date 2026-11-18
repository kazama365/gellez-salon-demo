const $ = id => document.getElementById(id);
let session = {}, catalog, registering = false, slotRequest = 0;
const money = n => new Intl.NumberFormat('en-PH', {style:'currency',currency:'PHP',maximumFractionDigits:0}).format(n);
const escapeHtml = s => String(s ?? '').replace(/[&<>"']/g, c => ({'&':'&amp;','<':'&lt;','>':'&gt;','"':'&quot;',"'":'&#39;'}[c]));
async function api(path, data) {
  const response = await fetch('/api/' + path, {credentials:'same-origin', method:data === undefined ? 'GET':'POST', headers:data === undefined ? {} : {'Content-Type':'application/json','X-CSRF-TOKEN':session.csrf}, body:data === undefined ? undefined : JSON.stringify(data)});
  const result = await response.json().catch(() => ({}));
  if (!response.ok) throw new Error(result.error || (response.status === 429 ? 'Too many attempts. Please wait five minutes.' : 'Unable to complete this request. Please try again.'));
  return result;
}
function toast(message) { $('toast').textContent=message; $('toast').hidden=false; clearTimeout(toast.timer); toast.timer=setTimeout(()=>$('toast').hidden=true,5000); }
function openAuth() { if (!$('authDialog').open) $('authDialog').showModal(); }
async function refreshSession() {
  session = await api('session');
  $('accountButton').textContent = session.user ? 'Sign out' : 'Sign in';
  $('appointments').hidden = !session.user;
  $('appointmentsTitle').textContent = session.user?.admin ? 'Salon appointments' : 'My appointments';
  $('bookButton').textContent = session.user ? 'Request appointment ↗' : 'Sign in to book ↗';
  if (session.user) await loadBookings();
}
function styles() {
  const face=$('faceFilter').value, length=$('lengthFilter').value;
  const found=catalog.hairstyles.filter(s=>(!face || s.faces.includes(face)) && (!length || s.length===length));
  $('styleCards').innerHTML=found.length ? found.map((s,i)=>`<article class="style-card"><div class="style-art art-${s.art} tone-${i%3}" aria-hidden="true"><div class="portrait-hair"></div><div class="portrait-face"></div><div class="portrait-body"></div><span>${escapeHtml(s.length)}</span></div><div class="style-content"><h3>${escapeHtml(s.name)}</h3><p>${escapeHtml(s.description)}</p>${face?`<p class="match">Suggested for your ${escapeHtml(face.toLowerCase())} face-shape selection</p>`:''}<button class="text-button" data-style="${escapeHtml(s.name)}">Choose this look ↗</button></div></article>`).join('') : '<div class="empty">No exact matches. Try another length or explore all face shapes.</div>';
}
async function slots() {
  const request=++slotRequest;
  const service=catalog.services.find(s=>s.id===Number($('service').value));
  $('total').textContent=money(service.price);
  $('time').innerHTML='<option value="">Loading available times…</option>'; $('time').disabled=true;
  if (!$('date').value) { $('time').innerHTML='<option value="">Choose a date first</option>'; return; }
  try {
    const values=await api(`slots?date=${encodeURIComponent($('date').value)}&serviceId=${service.id}&stylistId=${$('stylist').value}`);
    if (request!==slotRequest) return;
    $('time').innerHTML='<option value="">'+(values.length?'Choose a time':'No times available')+'</option>'+values.map(t=>`<option value="${t}">${displayTime(t)}</option>`).join('');
    $('time').disabled=!values.length;
  } catch (error) { if(request===slotRequest) { $('time').innerHTML='<option value="">Unable to load times</option>'; $('bookingMessage').textContent=error.message; } }
}
function displayTime(t) { const [h,m]=t.split(':').map(Number); return `${h%12||12}:${String(m).padStart(2,'0')} ${h<12?'AM':'PM'}`; }
async function loadBookings() {
  try {
    const bookings=await api('bookings'); const owner=session.user?.admin;
    $('bookingStats').innerHTML=owner ? ['Pending','Confirmed','Completed'].map(s=>`<div><b>${bookings.filter(b=>b.status===s).length}</b><span>${s}</span></div>`).join('') : '';
    $('bookingList').innerHTML=bookings.length ? bookings.map(b=>`<article class="appointment"><div class="appointment-date"><b>${escapeHtml(b.date)}</b><span>${displayTime(b.time)}</span></div><div class="appointment-info"><h3>${escapeHtml(b.service)}</h3><p>${escapeHtml(b.stylist)} · ${money(b.price)}</p>${owner?`<p><b>${escapeHtml(b.customer)}</b> · ${escapeHtml(b.email)}</p>`:''}${b.style?`<p>Look: ${escapeHtml(b.style)}</p>`:''}${b.notes?`<p class="notes">${escapeHtml(b.notes)}</p>`:''}</div><div class="appointment-actions"><span class="badge status-${b.status.toLowerCase()}">${b.status}</span><div>${owner&&b.status==='Pending'?action(b.id,'Confirmed','Confirm'):''}${owner&&b.status==='Confirmed'?action(b.id,'Completed','Complete'):''}${['Pending','Confirmed'].includes(b.status)?action(b.id,'Cancelled','Cancel'):''}</div></div></article>`).join('') : '<div class="empty"><h3>A fresh start.</h3><p>Your appointments will appear here after you book.</p><a href="#booking" class="text-link">Plan your first visit →</a></div>';
  } catch(error) { $('bookingList').textContent=error.message; }
}
function action(id,status,label) { return `<button class="small-button" data-id="${id}" data-status="${status}">${label}</button>`; }
$('accountButton').addEventListener('click',async()=>{ if(!session.user) return openAuth(); try {await api('logout',{}); await refreshSession(); toast('You are signed out.');} catch(e){toast(e.message);} });
$('closeAuth').addEventListener('click',()=>$('authDialog').close());
$('toggleAuth').addEventListener('click',()=>{
  registering=!registering; $('nameLabel').hidden=!registering; $('name').required=registering; $('passwordHint').hidden=!registering;
  $('authTitle').textContent=registering?'Your next chapter starts here.':'A little space for you.';
  $('authDescription').textContent=registering?'Create an account to plan your next visit.':'Sign in to request and manage your appointments.';
  $('authSubmit').textContent=registering?'Create account':'Sign in'; $('toggleAuth').textContent=registering?'Already have an account? Sign in':'New here? Create an account';
  $('password').autocomplete=registering?'new-password':'current-password'; $('authMessage').textContent='';
});
$('authForm').addEventListener('submit',async e=>{
  e.preventDefault(); $('authSubmit').disabled=true; $('authMessage').textContent='';
  try {await api(registering?'register':'login',{name:$('name').value,email:$('email').value,password:$('password').value}); $('password').value=''; await refreshSession(); $('authDialog').close(); toast(`Welcome, ${session.user.name}.`);}
  catch(error){$('authMessage').textContent=error.message;} finally {$('authSubmit').disabled=false;}
});
$('bookingForm').addEventListener('submit',async e=>{
  e.preventDefault(); if(!session.user) return openAuth(); $('bookButton').disabled=true; $('bookingMessage').textContent='';
  try {const result=await api('bookings',{serviceId:Number($('service').value),stylistId:Number($('stylist').value),date:$('date').value,time:$('time').value,notes:$('notes').value,style:$('selectedStyle').value}); $('bookingMessage').textContent=`Request #${result.id} saved. It is pending owner confirmation.`; $('notes').value=''; await loadBookings(); await slots(); toast('Appointment requested. See its status below.');}
  catch(error){$('bookingMessage').textContent=error.message;} finally {$('bookButton').disabled=false;}
});
$('bookingList').addEventListener('click',async e=>{
  const button=e.target.closest('button[data-status]'); if(!button) return;
  if(button.dataset.status==='Cancelled' && !confirm('Cancel this appointment?')) return;
  button.disabled=true;
  try {await api(`bookings/${button.dataset.id}/status`,{status:button.dataset.status}); await loadBookings(); await slots(); toast('Appointment updated.');}
  catch(error){toast(error.message); button.disabled=false;}
});
$('styleCards').addEventListener('click',e=>{const b=e.target.closest('[data-style]');if(b){$('selectedStyle').value=b.dataset.style; location.hash='booking'; toast(`${b.dataset.style} added to your booking.`);}});
$('serviceCards').addEventListener('click',e=>{const b=e.target.closest('[data-service]');if(b){$('service').value=b.dataset.service;slots();location.hash='booking';}});
['service','stylist','date'].forEach(id=>$(id).addEventListener('change',slots));
['faceFilter','lengthFilter'].forEach(id=>$(id).addEventListener('change',styles));
$('refreshBookings').addEventListener('click',loadBookings);
async function init() {
  try {
    catalog=await api('catalog');
    $('serviceCards').innerHTML=catalog.services.map((s,i)=>`<article class="service-card"><div class="service-number">0${i+1}<span>↗</span></div><span class="category">${escapeHtml(s.category)}</span><h3>${escapeHtml(s.name)}</h3><p>${escapeHtml(s.description)}</p><div class="service-bottom"><span>${money(s.price)} <small>· ${s.minutes} min</small></span><button class="text-button" data-service="${s.id}">Select</button></div></article>`).join('');
    $('service').innerHTML=catalog.services.map(s=>`<option value="${s.id}">${escapeHtml(s.name)}</option>`).join('');
    $('stylist').innerHTML=catalog.stylists.map(s=>`<option value="${s.id}">${escapeHtml(s.name)}</option>`).join('');
    catalog.hairstyles.forEach(s=>{ const o=document.createElement('option');o.value=s.name;o.textContent=s.name;$('selectedStyle').append(o); });
    const today=new Date(Date.now()+8*3600*1000).toISOString().slice(0,10); const last=new Date(Date.now()+(60*24+8)*3600*1000).toISOString().slice(0,10);
    $('date').min=today; $('date').max=last;
    styles(); await refreshSession(); await slots();
  } catch(error){toast('Unable to load the website. '+error.message);}
}
init();
