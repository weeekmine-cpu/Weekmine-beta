-- Estrutura do banco do site WeekMine (copiada do projeto antigo em 21/12/2026)

create table public.profiles (
  id uuid primary key references auth.users(id) on delete cascade,
  username text check (username is null or char_length(username) between 3 and 24),
  email text,
  created_at timestamptz not null default now(),
  updated_at timestamptz not null default now(),
  avatar_url text,
  minecraft_edition text check (minecraft_edition is null or minecraft_edition in ('java','bedrock','both')),
  preparation_target text check (preparation_target is null or preparation_target in ('java','bedrock','both')),
  recommended_profile text check (recommended_profile is null or recommended_profile in ('light','medium','ultra')),
  selected_profile text check (selected_profile is null or selected_profile in ('light','medium','ultra')),
  flow_stage text not null default 'account',
  analysis_done boolean not null default false,
  device_summary jsonb not null default '{}'::jsonb
);

create table public.site_stats (
  id smallint primary key default 1 check (id = 1),
  verified_accounts bigint not null default 0,
  updated_at timestamptz not null default now()
);
insert into public.site_stats (id) values (1);

alter table public.profiles enable row level security;
alter table public.site_stats enable row level security;

create policy users_can_read_own_profile on public.profiles for select to authenticated using ((select auth.uid()) = id);
create policy users_can_update_own_profile on public.profiles for update to authenticated using ((select auth.uid()) = id) with check ((select auth.uid()) = id);
create policy public_can_read_site_stats on public.site_stats for select to anon, authenticated using (true);

create or replace function public.handle_new_user() returns trigger language plpgsql security definer set search_path = '' as $$
begin
  insert into public.profiles (id, username, email)
  values (new.id, nullif(new.raw_user_meta_data ->> 'username', ''), new.email);
  return new;
end; $$;

create or replace function public.set_profile_updated_at() returns trigger language plpgsql set search_path = '' as $$
begin new.updated_at = now(); return new; end; $$;

create or replace function public.refresh_verified_account_count() returns trigger language plpgsql security definer set search_path = '' as $$
begin
  update public.site_stats
  set verified_accounts = (select count(*) from auth.users where email_confirmed_at is not null), updated_at = now()
  where id = 1;
  return null;
end; $$;

create trigger on_auth_user_created after insert on auth.users for each row execute function public.handle_new_user();
create trigger profiles_set_updated_at before update on public.profiles for each row execute function public.set_profile_updated_at();
create trigger weekmine_refresh_verified_count after insert or delete or update of email_confirmed_at on auth.users for each statement execute function public.refresh_verified_account_count();

insert into storage.buckets (id, name, public) values ('weekmine-avatars','weekmine-avatars',true), ('weekmine-email-assets','weekmine-email-assets',true);

create policy weekmine_avatar_public_read on storage.objects for select to public using (bucket_id = 'weekmine-avatars');
create policy weekmine_avatar_insert_own_folder on storage.objects for insert to authenticated with check (bucket_id = 'weekmine-avatars' and (storage.foldername(name))[1] = (select auth.uid()::text));
create policy weekmine_avatar_update_own_folder on storage.objects for update to authenticated using (bucket_id = 'weekmine-avatars' and (storage.foldername(name))[1] = (select auth.uid()::text)) with check (bucket_id = 'weekmine-avatars' and (storage.foldername(name))[1] = (select auth.uid()::text));
create policy weekmine_avatar_delete_own_folder on storage.objects for delete to authenticated using (bucket_id = 'weekmine-avatars' and (storage.foldername(name))[1] = (select auth.uid()::text));

grant usage on schema public to anon, authenticated;
grant select on public.site_stats to anon, authenticated;
grant select, update on public.profiles to authenticated;
