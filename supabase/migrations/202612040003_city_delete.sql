-- Allow an authenticated player to delete only cities they own.  Related
-- city_saves rows are deleted by the existing ON DELETE CASCADE constraint.
grant delete on table public.cities to authenticated;

drop policy if exists cities_owner_delete on public.cities;
create policy cities_owner_delete on public.cities for delete to authenticated
using (owner_id = auth.uid());
