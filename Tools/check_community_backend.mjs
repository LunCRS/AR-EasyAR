// Local-only integration check. Install @electric-sql/pglite@0.3.14 under Logs/CommunityDbCheck first.
import { PGlite } from '../Logs/CommunityDbCheck/node_modules/@electric-sql/pglite/dist/index.js';
import { readFile } from 'node:fs/promises';
import { randomUUID } from 'node:crypto';

const db = new PGlite();
let assertions = 0;
const check = (value, message) => { assertions++; if (!value) throw new Error(message); };
const place = '05c048a8-3100-4f31-a841-1cd15c251001';
const alice = '11111111-1111-4111-8111-111111111111';
const bob = '22222222-2222-4222-8222-222222222222';
const charlie = '33333333-3333-4333-8333-333333333333';
async function asUser(user) { await db.query("select set_config('request.jwt.claim.sub',$1,false)", [user ?? '']); }
async function fail(fn, fragment) {
  let rejected = false;
  try { await fn(); } catch (e) { rejected = String(e.message).includes(fragment); }
  check(rejected, `Expected rejection: ${fragment}`);
}
async function mutate(action, buildingId, expectedRevision = 0, data = null, caption = '', operationId = randomUUID()) {
  const result = await db.query('select public.mutate_community_building($1,$2,$3,$4,$5,$6::jsonb,$7) as receipt',
    [place, operationId, action, buildingId ?? randomUUID(), expectedRevision, data === null ? null : JSON.stringify(data), caption]);
  return result.rows[0].receipt;
}
async function read() { return (await db.query('select public.read_community_place($1) as state', [place])).rows[0].state; }
function data(x, z, overrides = {}) {
  return { schema_version: 1, coordinate_version: 1, prefab_key: 'monument.bin-altar/plot-01',
    position: { x, y: 0, z }, color: { r: .4, g: .7, b: .8, a: 1 }, scale: .07,
    has_generation_seed: true, generation_seed: -18411, generator_version: 1, ...overrides };
}
try {
  await db.exec(`
    create role anon nologin; create role authenticated nologin;
    create schema auth;
    create table auth.users(id uuid primary key);
    create function auth.uid() returns uuid language sql stable as $$ select nullif(current_setting('request.jwt.claim.sub',true),'')::uuid $$;
    grant usage on schema public,auth to anon,authenticated;
    grant execute on function auth.uid() to anon,authenticated;
    create table public.profiles(id uuid primary key,display_name text);
    create table public.cities(id uuid primary key,owner_id uuid references auth.users(id));
    insert into auth.users values ('${alice}'),('${bob}'),('${charlie}');
    insert into public.profiles values ('${alice}','Alice'),('${bob}','Bob'),('${charlie}','Charlie');
  `);
  const migration = await readFile(new URL('../supabase/migrations/202611290002_community_building.sql', import.meta.url), 'utf8');
  await db.exec(migration);
  await db.exec(migration); // Reapplying must not reset an existing place or drop contribution data.
  check(true, 'Migration applies and is rerunnable in local PostgreSQL.');
  await asUser(null);
  await fail(read, 'Sign in required');
  await db.exec('set role anon');
  await fail(read, 'permission denied for function');
  await db.exec('reset role');
  await asUser(alice); await db.exec('set role authenticated');
  check((await read()).place.owner_id === null, 'Demo begins explicitly unclaimed.');
  await fail(() => db.query('select * from public.community_buildings'), 'permission denied');
  const claim = await mutate('claim');
  check(claim.revision === 2 && (await read()).place.owner_id === alice, 'Authenticated claim assigns the demo owner atomically.');
  await asUser(bob);
  await fail(() => mutate('claim'), 'PLACE_ALREADY_MANAGED');
  await fail(() => mutate('create',randomUUID(),0,data(0,0)), 'COMMUNITY_CLOSED');
  await asUser(alice);
  let state = await read();
  await mutate('mode',null,state.place.revision,{ collaboration_mode:'open' });
  const idA = randomUUID();
  const aReceipt = await mutate('create',idA,0,data(0,0),'Alice building');
  check(aReceipt.revision === 1, 'Owner creates a public building.');
  await asUser(bob);
  const idB = randomUUID(), opB = randomUUID();
  const first = await mutate('create',idB,0,data(.1,.2),'Bob building',opB);
  const repeated = await mutate('create',idB,0,data(.1,.2),'Bob building',opB);
  check(JSON.stringify(first) === JSON.stringify(repeated) && (await read()).buildings.length === 2, 'Repeated publish has exactly one effect.');
  const receipt = (await db.query('select public.read_community_operation($1) as receipt',[opB])).rows[0].receipt;
  check(receipt.operation_id === opB, 'Lost response can be recovered by operation ID.');
  await fail(() => mutate('create',idB,0,data(.1,.3),'Changed',opB), 'OPERATION_ID_REUSED');
  await fail(() => mutate('create',randomUUID(),0,data(0,0)), 'COMMUNITY_CELL_OCCUPIED');
  await fail(() => mutate('update',idA,1,data(.2,.2)), 'CANNOT_EDIT_OTHER_AUTHOR');
  await fail(() => mutate('delete',idA,1), 'CANNOT_DELETE_OTHER_AUTHOR');
  await fail(() => mutate('mode',null,3,{ collaboration_mode:'private' }), 'OWNER_ONLY');
  await fail(() => mutate('create',randomUUID(),0,data(.6,0)), 'POSITION_OR_SCALE_OUT_OF_RANGE');
  await fail(() => mutate('create',randomUUID(),0,data(.11,0)), 'POSITION_NOT_ON_GRID');
  await fail(() => mutate('create',randomUUID(),0,data(.2,0,{coordinate_version:2})), 'INVALID_BUILDING_DATA');
  await fail(() => mutate('create',randomUUID(),0,data(.2,0,{color:{r:2,g:0,b:0,a:1}})), 'INVALID_COLOR');
  const noScale = data(.2,0); delete noScale.scale;
  await fail(() => mutate('create',randomUUID(),0,noScale), 'POSITION_OR_SCALE_OUT_OF_RANGE');
  await fail(() => mutate('create',randomUUID(),0,data(.2,0),'a'.repeat(161)), 'INVALID_BUILDING_DATA');
  await mutate('update',idB,1,data(-.2,.3,{color:{r:.9,g:.1,b:.3,a:1}}),'Moved');
  state = await read();
  const b = state.buildings.find(row => row.id === idB);
  check(b.revision === 2 && b.cell_x === -2 && b.cell_z === 3 && b.author_id === bob && b.author_name === 'Bob', 'Moving/recoloring preserves author and increments revision.');
  await fail(() => mutate('update',idB,1,data(-.3,.3)), 'COMMUNITY_REVISION_CONFLICT');
  await asUser(charlie);
  check((await db.query('select public.read_community_operation($1) as receipt',[opB])).rows[0].receipt === null, 'Operation receipts are private to their submitting user.');
  await asUser(alice);
  await fail(() => mutate('update',idB,2,data(.3,.3)), 'CANNOT_EDIT_OTHER_AUTHOR');
  await mutate('delete',idB,2);
  check((await read()).buildings.length === 1, 'Owner can moderate another author by deletion.');
  await asUser(bob);
  const idC = randomUUID();
  await mutate('create',idC,0,data(.2,.2));
  await asUser(alice); state = await read();
  await mutate('mode',null,state.place.revision,{collaboration_mode:'private'});
  await asUser(bob);
  check((await read()).buildings.length === 2, 'Closed place remains browsable to signed-in visitors.');
  await fail(() => mutate('update',idC,1,data(.3,.2)), 'COMMUNITY_CLOSED');
  await mutate('delete',idC,1);
  check((await read()).buildings.length === 1, 'Author can remove own contribution after closure.');
  await db.exec('reset role');
  const rows = await db.query("select relname,relrowsecurity from pg_class where relname in ('community_places','community_buildings','community_operations')");
  check(rows.rows.length === 3 && rows.rows.every(r => r.relrowsecurity), 'All three new tables have RLS enabled.');
  console.log(`[CommunityBackendChecks] PASS: ${assertions} assertions using local PGlite PostgreSQL; no remote data modified.`);
} finally { await db.close(); }
