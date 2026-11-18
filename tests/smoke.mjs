// Run against a fresh LOCAL database. Requires TEST_ADMIN_EMAIL and TEST_ADMIN_PASSWORD.
import assert from 'node:assert/strict';
const base = process.env.TEST_BASE_URL || 'http://localhost:5080';
class Client {
  cookies = new Map(); csrf = '';
  async request(path, data, token = true) {
    const r = await fetch(base + '/api/' + path, {method:data === undefined?'GET':'POST',headers:{Cookie:[...this.cookies].map(([k,v])=>k+'='+v).join('; '),...(data === undefined?{}:{'Content-Type':'application/json',...(token?{'X-CSRF-TOKEN':this.csrf}:{})})},body:data === undefined?undefined:JSON.stringify(data)});
    for(const cookie of r.headers.getSetCookie()) {const pair=cookie.split(';')[0]; const index=pair.indexOf('='); this.cookies.set(pair.slice(0,index),pair.slice(index+1));}
    return {status:r.status, body:await r.json().catch(()=>null)};
  }
  async session(){const r=await this.request('session');assert.equal(r.status,200);this.csrf=r.body.csrf;return r.body;}
}
const customer=new Client(), second=new Client(), owner=new Client(), visitor=new Client();
assert.equal((await fetch(base+'/')).status,200);
await customer.session();await second.session();await visitor.session();await owner.session();
assert.equal((await visitor.request('bookings')).status,401);
const suffix=Date.now();
assert.equal((await customer.request('register',{name:'Test Customer',email:`a${suffix}@example.test`,password:'TestingOnly123!'},false)).status,400);
assert.equal((await customer.request('register',{name:'Test Customer',email:`a${suffix}@example.test`,password:'TestingOnly123!'})).status,200);
await customer.session();
assert.equal((await second.request('register',{name:'Second Customer',email:`b${suffix}@example.test`,password:'TestingOnly123!'})).status,200);
await second.session();
assert.equal((await owner.request('login',{email:process.env.TEST_ADMIN_EMAIL,password:process.env.TEST_ADMIN_PASSWORD})).status,200);
assert.equal((await owner.session()).user.admin,true);
const date=new Date(Date.now()+2*86400000).toISOString().slice(0,10);
const booking={serviceId:3,stylistId:1,date,time:'09:00',notes:'Test only',style:'Soft layered bob'};
const attempts=await Promise.all([customer.request('bookings',booking),second.request('bookings',booking)]);
if (attempts.every(x=>x.status!==200)) console.log(attempts);
assert.deepEqual(attempts.map(x=>x.status).sort(),[200,409]);
const winner=attempts[0].status===200?customer:second;
const loser=winner===customer?second:customer;
const id=attempts.find(x=>x.status===200).body.id;
assert.equal((await loser.request(`bookings/${id}/status`,{status:'Cancelled'})).status,404);
assert.equal((await winner.request(`bookings/${id}/status`,{status:'Confirmed'})).status,403);
assert.equal((await loser.request('bookings',{...booking,time:'10:00',serviceId:1})).status,409);
const slots=(await visitor.request(`slots?date=${date}&serviceId=1&stylistId=1`)).body;
assert(!slots.includes('09:00'));assert(!slots.includes('10:30'));assert(slots.includes('11:00'));
assert.equal((await owner.request(`bookings/${id}/status`,{status:'Confirmed'})).status,200);
assert.equal((await owner.request(`bookings/${id}/status`,{status:'Completed'})).status,400);
assert.equal((await winner.request('bookings')).body.find(b=>b.id===id).status,'Confirmed');
assert.equal((await loser.request('bookings')).body.length,0);
assert.equal((await winner.request(`bookings/${id}/status`,{status:'Cancelled'})).status,200);
assert.equal((await winner.request(`bookings/${id}/status`,{status:'Confirmed'})).status,403);
assert.equal((await loser.request('bookings',{...booking,time:'10:00',serviceId:1})).status,200);
assert.equal((await loser.request('bookings',{...booking,time:'17:00'})).status,400);
assert.equal((await loser.request('bookings',{...booking,date:'2020-01-01'})).status,400);
assert.equal((await loser.request('bookings',{...booking,time:'12:15'})).status,400);
assert.equal((await loser.request('bookings',{...booking,time:'12:00',style:'invented'})).status,400);
assert.equal((await winner.request('logout',{})).status,200);
assert.equal((await winner.session()).user,null);
console.log('PASS: page, CSRF, registration, sign-in/out, permissions, concurrent booking, duration overlap, slot availability, status changes, cancellation, and invalid inputs.');
