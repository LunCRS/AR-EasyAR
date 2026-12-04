-- WILDO combined deployment: client grants + city saves + shared community.
-- Backend owner: run this ENTIRE file in Supabase Dashboard > SQL Editor as postgres.
-- Prerequisite: original WILDO profiles/cities schema, ownership RLS policies,
-- and signup profile trigger already exist. Never run this as anon/authenticated.
-- Rerunnable: retains users, cities, saves, contributions and existing policies.
-- One transaction: any failure rolls back this entire deployment.
begin;

do $$
begin
    if to_regclass('public.profiles') is null or to_regclass('public.cities') is null then
        raise exception 'Deploy the original WILDO profiles/cities schema first';
    end if;
end;
$$;

-- Grants allow access to the API; existing RLS still filters rows by ownership.
alter table public.profiles enable row level security;
alter table public.cities enable row level security;
grant usage on schema public to authenticated;
grant select on table public.profiles to authenticated;
grant update (display_name) on table public.profiles to authenticated;
grant select on table public.cities to authenticated;
grant insert (owner_id, name, slug, description) on table public.cities to authenticated;
grant update (name, description, cover_url, collaboration_mode) on table public.cities to authenticated;
grant delete on table public.cities to authenticated;

drop policy if exists cities_owner_delete on public.cities;
create policy cities_owner_delete on public.cities for delete to authenticated
using (owner_id = auth.uid());

-- PART 2: private city snapshots
-- Backend owner applies this migration after the WILDO profiles/cities schema.

create table if not exists public.city_saves (
    city_id uuid primary key references public.cities(id) on delete cascade,
    revision bigint not null check (revision > 0),
    snapshot jsonb not null check (jsonb_typeof(snapshot) = 'object'),
    last_write_id uuid not null,
    updated_at timestamptz not null default now()
);

alter table public.city_saves enable row level security;
revoke all on public.city_saves from public, anon, authenticated;
grant select on public.city_saves to authenticated;
drop policy if exists city_saves_owner_read on public.city_saves;
create policy city_saves_owner_read on public.city_saves for select to authenticated
using (exists (select 1 from public.cities c where c.id = city_id and c.owner_id = auth.uid()));

-- All writes use compare-and-swap. The caller never chooses an owner or server revision.
create or replace function public.save_city_snapshot(
    p_city_id uuid, p_expected_revision bigint, p_snapshot jsonb, p_write_id uuid
) returns setof public.city_saves
language plpgsql security definer set search_path = ''
as $$
declare
    current_save public.city_saves%rowtype;
begin
    if auth.uid() is null then
        raise exception 'Sign in before saving a city' using errcode = '42501';
    end if;
    -- Lock the city so ownership cannot change during a save, including first-write races.
    perform 1 from public.cities c where c.id = p_city_id and c.owner_id = auth.uid() for update;
    if not found then
        raise exception 'Only the city owner can save this private snapshot' using errcode = '42501';
    end if;
    if p_expected_revision is null or p_expected_revision < 0 or p_write_id is null or
        p_snapshot is null or jsonb_typeof(p_snapshot) <> 'object' or
        octet_length(p_snapshot::text) > 5242880 then
        raise exception 'Invalid or oversized city snapshot' using errcode = '22023';
    end if;
    if coalesce((p_snapshot->>'Version')::integer, 0) not between 1 and 3 or
        jsonb_typeof(p_snapshot->'HasCity') is distinct from 'boolean' or
        jsonb_typeof(p_snapshot->'Buildings') is distinct from 'array' or
        jsonb_typeof(p_snapshot->'Residents') is distinct from 'array' or
        jsonb_typeof(p_snapshot->'InventorySlots') is distinct from 'array' or
        jsonb_typeof(p_snapshot->'Overflow') is distinct from 'array' then
        raise exception 'Unsupported or incomplete city snapshot' using errcode = '22023';
    end if;

    select * into current_save from public.city_saves s where s.city_id = p_city_id for update;
    if found then
        if current_save.last_write_id = p_write_id then
            if current_save.snapshot <> p_snapshot then
                raise exception 'A write ID cannot be reused for a different snapshot' using errcode = '22023';
            end if;
            return next current_save; return;
        end if;
        if current_save.revision <> p_expected_revision then
            raise exception 'CLOUD_SAVE_CONFLICT' using errcode = 'P0001';
        end if;
        update public.city_saves s set snapshot = p_snapshot, revision = s.revision + 1,
            last_write_id = p_write_id, updated_at = now()
        where s.city_id = p_city_id returning s.* into current_save;
    else
        if p_expected_revision <> 0 then
            raise exception 'CLOUD_SAVE_CONFLICT' using errcode = 'P0001';
        end if;
        insert into public.city_saves(city_id, revision, snapshot, last_write_id)
        values (p_city_id, 1, p_snapshot, p_write_id) returning * into current_save;
    end if;
    return next current_save;
end;
$$;

revoke all on function public.save_city_snapshot(uuid, bigint, jsonb, uuid) from public, anon;
grant execute on function public.save_city_snapshot(uuid, bigint, jsonb, uuid) to authenticated;

notify pgrst, 'reload schema';


-- PART 3: shared place building contributions
-- Apply after WILDO profiles/cities and 202611290001_city_saves.sql.
-- Public building records are separate from private city snapshots and the older city_contributions contract.

create table if not exists public.community_places (
    id uuid primary key,
    code text not null unique,
    name text not null,
    owner_id uuid references auth.users(id) on delete set null,
    coordinate_version integer not null check (coordinate_version > 0),
    grid_spacing double precision not null check (grid_spacing between 0.02 and 1),
    area_radius double precision not null check (area_radius between 0.1 and 3),
    building_scale double precision not null default 0.07 check (building_scale between 0.01 and 0.2),
    collaboration_mode text not null default 'private' check (collaboration_mode in ('private', 'open')),
    claimable boolean not null default false,
    revision bigint not null default 1
);
create table if not exists public.community_buildings (
    id uuid primary key,
    place_id uuid not null references public.community_places(id) on delete cascade,
    author_id uuid not null references auth.users(id) on delete cascade,
    coordinate_version integer not null,
    cell_x integer not null,
    cell_z integer not null,
    building_data jsonb not null,
    caption text not null default '',
    revision bigint not null default 1,
    created_at timestamptz not null default now(),
    updated_at timestamptz not null default now(),
    unique (place_id, coordinate_version, cell_x, cell_z)
);
create table if not exists public.community_operations (
    operation_id uuid primary key,
    user_id uuid not null references auth.users(id) on delete cascade,
    place_id uuid not null references public.community_places(id) on delete cascade,
    request jsonb not null,
    receipt jsonb not null,
    created_at timestamptz not null default now()
);
alter table public.community_places enable row level security;
alter table public.community_buildings enable row level security;
alter table public.community_operations enable row level security;
-- No direct client table writes or reads: expose the exact authorized RPC views below.
revoke all on public.community_places, public.community_buildings, public.community_operations from public, anon, authenticated;

insert into public.community_places(id,code,name,coordinate_version,grid_spacing,area_radius,building_scale,claimable)
values ('05c048a8-3100-4f31-a841-1cd15c251001','DEMO-01','Demo community table',1,0.10,0.50,0.07,true)
on conflict (id) do nothing;

create or replace function public.read_community_place(p_place_id uuid)
returns jsonb language plpgsql security definer set search_path = ''
as $$
declare result jsonb;
begin
    if auth.uid() is null then raise exception 'Sign in required' using errcode = '42501'; end if;
    -- One SQL statement supplies a consistent view; no list truncation at PostgREST's default row limit.
    select jsonb_build_object('place',to_jsonb(p), 'buildings',coalesce((
        select jsonb_agg(to_jsonb(b) || jsonb_build_object('author_name',coalesce(pr.display_name,'Player')) order by b.created_at,b.id)
        from public.community_buildings b left join public.profiles pr on pr.id = b.author_id
        where b.place_id = p.id and b.coordinate_version = p.coordinate_version
    ),'[]'::jsonb)) into result from public.community_places p where p.id = p_place_id;
    if result is null then raise exception 'COMMUNITY_PLACE_NOT_FOUND'; end if;
    return result;
end;
$$;

create or replace function public.read_community_operation(p_operation_id uuid)
returns jsonb language plpgsql security definer set search_path = ''
as $$
begin
    if auth.uid() is null then raise exception 'Sign in required' using errcode = '42501'; end if;
    return (select receipt from public.community_operations where operation_id = p_operation_id and user_id = auth.uid());
end;
$$;

create or replace function public.mutate_community_building(
    p_place_id uuid, p_operation_id uuid, p_action text, p_building_id uuid,
    p_expected_revision bigint, p_data jsonb, p_caption text
) returns jsonb language plpgsql security definer set search_path = ''
as $$
declare
    location public.community_places%rowtype;
    building public.community_buildings%rowtype;
    previous public.community_operations%rowtype;
    request_body jsonb;
    result jsonb;
    gx integer; gz integer; max_cell integer;
    position_x double precision; position_z double precision;
    component double precision;
    channel text;
    affected_revision bigint;
begin
    if auth.uid() is null then raise exception 'Sign in required' using errcode = '42501'; end if;
    if p_place_id is null or p_operation_id is null or p_action is null or
       p_action not in ('claim','mode','create','update','delete') or p_expected_revision is null or p_expected_revision < 0
    then raise exception 'INVALID_COMMUNITY_REQUEST' using errcode = '22023'; end if;
    request_body := jsonb_build_object('place_id',p_place_id,'action',p_action,'building_id',p_building_id,
        'expected_revision',p_expected_revision,'data',p_data,'caption',p_caption);
    -- Serialize retries of an operation, including an accidental operation-ID reuse across places.
    perform pg_catalog.pg_advisory_xact_lock(pg_catalog.hashtextextended(p_operation_id::text,0));
    select * into previous from public.community_operations where operation_id = p_operation_id;
    if found then
        if previous.user_id <> auth.uid() or previous.request <> request_body then
            raise exception 'OPERATION_ID_REUSED' using errcode = '22023';
        end if;
        return previous.receipt;
    end if;
    select * into location from public.community_places where id = p_place_id for update;
    if not found then raise exception 'COMMUNITY_PLACE_NOT_FOUND'; end if;
    if p_action = 'claim' then
        if location.owner_id is null and location.claimable then
            update public.community_places set owner_id = auth.uid(), claimable = false, revision = revision + 1
            where id = p_place_id returning revision into affected_revision;
        elsif location.owner_id = auth.uid() then affected_revision := location.revision;
        else raise exception 'PLACE_ALREADY_MANAGED' using errcode = '42501'; end if;
    elsif p_action = 'mode' then
        if location.owner_id is distinct from auth.uid() then raise exception 'OWNER_ONLY' using errcode = '42501'; end if;
        if p_expected_revision <> location.revision then raise exception 'COMMUNITY_REVISION_CONFLICT'; end if;
        if coalesce(p_data->>'collaboration_mode','') not in ('private','open') then raise exception 'INVALID_MODE' using errcode = '22023'; end if;
        update public.community_places set collaboration_mode = p_data->>'collaboration_mode', revision = revision + 1
        where id = p_place_id returning revision into affected_revision;
    else
        if p_building_id is null then raise exception 'INVALID_BUILDING_ID' using errcode = '22023'; end if;
        if p_action <> 'create' then
            select * into building from public.community_buildings where id = p_building_id and place_id = p_place_id for update;
            if not found then raise exception 'COMMUNITY_BUILDING_MISSING'; end if;
            if building.revision <> p_expected_revision then raise exception 'COMMUNITY_REVISION_CONFLICT'; end if;
        elsif p_expected_revision <> 0 then raise exception 'COMMUNITY_REVISION_CONFLICT'; end if;

        if p_action = 'delete' then
            -- Authors may remove their own work even after the owner closes new contributions.
            if building.author_id <> auth.uid() and location.owner_id is distinct from auth.uid()
            then raise exception 'CANNOT_DELETE_OTHER_AUTHOR' using errcode = '42501'; end if;
            delete from public.community_buildings where id = p_building_id;
            affected_revision := building.revision + 1;
        else
            if location.owner_id is null or (location.owner_id <> auth.uid() and location.collaboration_mode <> 'open')
            then raise exception 'COMMUNITY_CLOSED' using errcode = '42501'; end if;
            if p_action = 'update' and building.author_id <> auth.uid()
            then raise exception 'CANNOT_EDIT_OTHER_AUTHOR' using errcode = '42501'; end if;
            if p_data is null or jsonb_typeof(p_data) <> 'object' or octet_length(p_data::text) > 8192 or
                length(coalesce(p_caption,'')) > 160 or
                coalesce((p_data->>'schema_version')::integer,0) <> 1 or
                coalesce((p_data->>'coordinate_version')::integer,0) <> location.coordinate_version or
                coalesce(p_data->>'prefab_key','') !~ '^[a-zA-Z0-9._/-]{1,160}$' or
                jsonb_typeof(p_data->'position') is distinct from 'object' or
                jsonb_typeof(p_data->'color') is distinct from 'object' or
                jsonb_typeof(p_data->'has_generation_seed') is distinct from 'boolean' or
                coalesce((p_data->>'generator_version')::integer,-1) not between 0 and 1 or
                jsonb_typeof(p_data->'generation_seed') is distinct from 'number'
            then raise exception 'INVALID_BUILDING_DATA' using errcode = '22023'; end if;
            -- Cast also validates the signed 32-bit seed range.
            perform (p_data->>'generation_seed')::integer;
            foreach channel in array array['r','g','b','a'] loop
                if jsonb_typeof(p_data->'color'->channel) is distinct from 'number' then raise exception 'INVALID_COLOR' using errcode = '22023'; end if;
                component := (p_data->'color'->>channel)::double precision;
                if not (component between 0 and 1) then raise exception 'INVALID_COLOR' using errcode = '22023'; end if;
            end loop;
            foreach channel in array array['x','y','z'] loop
                if jsonb_typeof(p_data->'position'->channel) is distinct from 'number' then raise exception 'INVALID_POSITION' using errcode = '22023'; end if;
            end loop;
            position_x := (p_data->'position'->>'x')::double precision;
            position_z := (p_data->'position'->>'z')::double precision;
            if not (position_x between -location.area_radius and location.area_radius) or
               not (position_z between -location.area_radius and location.area_radius) or
               abs((p_data->'position'->>'y')::double precision) > 0.00001 or
               jsonb_typeof(p_data->'scale') is distinct from 'number' or
               abs((p_data->>'scale')::double precision - location.building_scale) > 0.00001
            then raise exception 'POSITION_OR_SCALE_OUT_OF_RANGE' using errcode = '22023'; end if;
            gx := round(position_x/location.grid_spacing)::integer;
            gz := round(position_z/location.grid_spacing)::integer;
            max_cell := floor(location.area_radius/location.grid_spacing + 0.00001)::integer;
            if abs(gx) > max_cell or abs(gz) > max_cell or
               abs(position_x - gx * location.grid_spacing) > 0.00001 or abs(position_z - gz * location.grid_spacing) > 0.00001
            then raise exception 'POSITION_NOT_ON_GRID' using errcode = '22023'; end if;
            if exists (select 1 from public.community_buildings b where b.place_id = p_place_id and
                b.coordinate_version = location.coordinate_version and b.cell_x = gx and b.cell_z = gz and b.id <> p_building_id)
            then raise exception 'COMMUNITY_CELL_OCCUPIED'; end if;
            if p_action = 'create' then
                if (select count(*) from public.community_buildings where place_id = p_place_id) >= 500
                then raise exception 'COMMUNITY_CAPACITY_REACHED'; end if;
                insert into public.community_buildings(id,place_id,author_id,coordinate_version,cell_x,cell_z,building_data,caption)
                values(p_building_id,p_place_id,auth.uid(),location.coordinate_version,gx,gz,p_data,coalesce(p_caption,''))
                returning revision into affected_revision;
            else
                update public.community_buildings set building_data = p_data, caption = coalesce(p_caption,''),
                    cell_x = gx, cell_z = gz, revision = revision + 1, updated_at = now()
                where id = p_building_id returning revision into affected_revision;
            end if;
        end if;
    end if;
    result := jsonb_build_object('operation_id',p_operation_id,'action',p_action,'building_id',p_building_id,'revision',affected_revision);
    insert into public.community_operations(operation_id,user_id,place_id,request,receipt)
    values(p_operation_id,auth.uid(),p_place_id,request_body,result);
    return result;
end;
$$;

revoke all on function public.read_community_place(uuid) from public,anon;
revoke all on function public.read_community_operation(uuid) from public,anon;
revoke all on function public.mutate_community_building(uuid,uuid,text,uuid,bigint,jsonb,text) from public,anon;
grant execute on function public.read_community_place(uuid) to authenticated;
grant execute on function public.read_community_operation(uuid) to authenticated;
grant execute on function public.mutate_community_building(uuid,uuid,text,uuid,bigint,jsonb,text) to authenticated;
notify pgrst, 'reload schema';

-- Refresh the REST schema and commit all parts together.
notify pgrst, 'reload schema';
commit;

-- Expected: every returned row reports ready = true.
select 'authenticated can read profiles' as deployment_check,
    has_table_privilege('authenticated', 'public.profiles', 'SELECT') as ready
union all select 'authenticated can update display_name',
    has_column_privilege('authenticated', 'public.profiles', 'display_name', 'UPDATE')
union all select 'authenticated can read cities',
    has_table_privilege('authenticated', 'public.cities', 'SELECT')
union all select 'city_saves exists', to_regclass('public.city_saves') is not null
union all select 'save_city_snapshot exists',
    to_regprocedure('public.save_city_snapshot(uuid,bigint,jsonb,uuid)') is not null
union all select 'community_places exists', to_regclass('public.community_places') is not null
union all select 'community_buildings exists', to_regclass('public.community_buildings') is not null
union all select 'community_operations exists', to_regclass('public.community_operations') is not null
union all select 'read_community_place callable',
    has_function_privilege('authenticated', 'public.read_community_place(uuid)', 'EXECUTE')
union all select 'mutate_community_building callable',
    has_function_privilege('authenticated', 'public.mutate_community_building(uuid,uuid,text,uuid,bigint,jsonb,text)', 'EXECUTE')
union all select 'profiles RLS enabled',
    (select relrowsecurity from pg_class where oid = 'public.profiles'::regclass)
union all select 'cities RLS enabled',
    (select relrowsecurity from pg_class where oid = 'public.cities'::regclass);
