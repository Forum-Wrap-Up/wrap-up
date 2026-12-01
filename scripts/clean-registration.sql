-- Svuota i dati applicativi per testare una nuova registrazione.
-- Mantiene wrap_up_years e __EFMigrationsHistory.
BEGIN;

TRUNCATE TABLE
    public.daily_post_statistics,
    public.annual_wrap_ups,
    public.import_operations,
    public.registration_attempts,
    public.user_accounts,
    raw.forum_posts,
    raw.forum_sections,
    raw.forum_topics,
    raw.forum_profiles,
    raw.forum_instances
RESTART IDENTITY;

COMMIT;
