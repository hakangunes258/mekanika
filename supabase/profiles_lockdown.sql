-- ============================================================================
-- Mekanika — a user may not choose their own plan
-- ============================================================================
--
-- Run this once in the Supabase SQL editor, AFTER schema.sql. It changes rights
-- only: no row is read, changed or deleted. Safe to run again.
--
-- Why: the profiles_update_own policy decides WHICH ROW a user may change, not
-- which columns, and Supabase grants every column to every signed-in user. So a
-- user could set their own `plan` to 'premium' with one request. No code reads
-- `plan` yet; this has to be closed before any does.
--
-- Revoking UPDATE (plan) alone would do nothing, because the table-wide grant
-- would still cover it. The table grant goes, and the harmless columns come back.
--
-- It runs as one transaction and checks itself: if a right is not as expected it
-- stops with an error and changes nothing.
-- ============================================================================

begin;

revoke all on public.profiles from anon, authenticated;
grant select on public.profiles to authenticated;
grant update (display_name, company, preferred_language) on public.profiles to authenticated;

-- Profiles are created by the handle_new_user() trigger, never by the client.
drop policy if exists profiles_insert_own on public.profiles;

-- Supabase also grants new functions to `anon` by name, which the "revoke from
-- public" in schema.sql does not undo.
revoke execute on function public.delete_current_user() from anon;

do $$
begin
    if has_column_privilege('authenticated', 'public.profiles', 'plan', 'UPDATE')
       or has_any_column_privilege('authenticated', 'public.profiles', 'INSERT')
       or has_any_column_privilege('anon', 'public.profiles', 'SELECT, INSERT, UPDATE')
       or has_function_privilege('anon', 'public.delete_current_user()', 'EXECUTE') then
        raise exception 'A right that should be gone is still there. Nothing was changed.';
    end if;

    if not has_column_privilege('authenticated', 'public.profiles', 'display_name', 'UPDATE')
       or not has_function_privilege('authenticated', 'public.delete_current_user()', 'EXECUTE') then
        raise exception 'A right that users need is missing. Nothing was changed.';
    end if;
end;
$$;

commit;

select 'OK: users can no longer change their plan' as result;
