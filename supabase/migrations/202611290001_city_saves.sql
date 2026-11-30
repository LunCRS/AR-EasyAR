-- Backend owner applies this migration after the WILDO profiles/cities schema.
begin;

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
commit;
