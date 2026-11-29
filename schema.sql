-- Level Up schema for Supabase (PostgreSQL). Paste into the Supabase SQL Editor and run once.
-- Safe to re-run: every statement is idempotent.

create extension if not exists "pgcrypto";

-- 1. User goal profile -------------------------------------------------------
create table if not exists public.user_goal_profiles (
    id                uuid primary key default gen_random_uuid(),
    user_id           uuid         not null references auth.users(id) on delete cascade,
    goal              text         not null check (goal in ('Weight Loss','Muscle Gain','Strength Building','General Endurance')),
    current_weight_kg numeric(5,1) not null check (current_weight_kg between 30 and 300),
    target_weight_kg  numeric(5,1)          check (target_weight_kg between 30 and 300),
    height_cm         numeric(5,1) not null check (height_cm between 120 and 230),
    age               integer      not null check (age between 14 and 90),
    sex               text         not null check (sex in ('Male','Female','Other')),
    intensity         text         not null check (intensity in ('Beginner','Intermediate','Advanced')),
    duration_weeks    integer      not null check (duration_weeks in (4,8,12,16)),
    created_at        timestamptz  not null default now()
);
-- Existing demo profiles keep a NULL owner and are deliberately inaccessible after RLS is enabled.
-- Do not assign those rows to a new account implicitly.
alter table public.user_goal_profiles
    add column if not exists user_id uuid references auth.users(id) on delete cascade;
create unique index if not exists idx_user_goal_profiles_user
    on public.user_goal_profiles(user_id) where user_id is not null;

-- 2. Workout plan -------------------------------------------------------------
create table if not exists public.workout_plans (
    id             uuid primary key default gen_random_uuid(),
    profile_id     uuid        not null references public.user_goal_profiles(id) on delete cascade,
    name           text        not null,
    split_name     text        not null,
    days_per_week  integer     not null check (days_per_week between 3 and 6),
    duration_weeks integer     not null check (duration_weeks in (4,8,12,16)),
    started_at     timestamptz not null default now(),
    created_at     timestamptz not null default now()
);
create index if not exists idx_workout_plans_profile on public.workout_plans(profile_id);

-- 3. Exercises that make up one training week ---------------------------------
create table if not exists public.workout_exercises (
    id              uuid primary key default gen_random_uuid(),
    plan_id         uuid    not null references public.workout_plans(id) on delete cascade,
    day_number      integer not null check (day_number between 1 and 7),
    day_label       text    not null,
    order_index     integer not null,
    name            text    not null,
    muscle_group    text    not null,
    sets            integer not null check (sets > 0),
    reps            text    not null,
    rest_seconds    integer not null check (rest_seconds >= 0),
    instructions    text    not null default '',
    is_conditioning boolean not null default false
);
create index if not exists idx_workout_exercises_plan on public.workout_exercises(plan_id);

-- 4. Progress logs: weigh-ins and per-week exercise completions ---------------
create table if not exists public.progress_logs (
    id          uuid primary key default gen_random_uuid(),
    profile_id  uuid        not null references public.user_goal_profiles(id) on delete cascade,
    plan_id     uuid                 references public.workout_plans(id) on delete set null,
    entry_type  text        not null check (entry_type in ('weight','exercise')),
    weight_kg   numeric(5,1),
    exercise_id uuid                 references public.workout_exercises(id) on delete cascade,
    week_number integer,
    note        text,
    logged_at   timestamptz not null default now(),
    check (entry_type <> 'weight'   or weight_kg is not null),
    check (entry_type <> 'exercise' or (exercise_id is not null and week_number is not null))
);
-- Repoint plan references instead of deleting weigh-in history when a plan is replaced.
alter table public.progress_logs
    drop constraint if exists progress_logs_plan_id_fkey;
alter table public.progress_logs
    add constraint progress_logs_plan_id_fkey
    foreign key (plan_id) references public.workout_plans(id) on delete set null;
create index if not exists idx_progress_logs_profile on public.progress_logs(profile_id, logged_at);
-- An exercise can only be checked off once per training week.
create unique index if not exists uq_progress_exercise_week
    on public.progress_logs(exercise_id, week_number) where entry_type = 'exercise';

-- 5. Daily hydration events ---------------------------------------------------
create table if not exists public.hydration_logs (
    id         uuid primary key default gen_random_uuid(),
    profile_id uuid        not null references public.user_goal_profiles(id) on delete cascade,
    amount_ml  integer     not null check (amount_ml in (250,500)),
    logged_at  timestamptz not null default now()
);
create index if not exists idx_hydration_logs_profile on public.hydration_logs(profile_id, logged_at);

-- 6. Per-account AI settings. API keys are application-server encrypted before insert.
create table if not exists public.user_ai_settings (
    user_id           uuid primary key references auth.users(id) on delete cascade,
    provider          text        not null check (provider in ('OpenAI-compatible','Google Gemini','Anthropic')),
    base_url          text        not null,
    model             text        not null default '',
    api_key_ciphertext text       not null default '',
    auto_detect_model boolean     not null default true,
    updated_at        timestamptz not null default now()
);

-- 7. Row Level Security -------------------------------------------------------
alter table public.user_goal_profiles enable row level security;
alter table public.workout_plans      enable row level security;
alter table public.workout_exercises  enable row level security;
alter table public.progress_logs      enable row level security;
alter table public.hydration_logs     enable row level security;
alter table public.user_ai_settings   enable row level security;

drop policy if exists "demo_all_access" on public.user_goal_profiles;
drop policy if exists "demo_all_access" on public.workout_plans;
drop policy if exists "demo_all_access" on public.workout_exercises;
drop policy if exists "demo_all_access" on public.progress_logs;
drop policy if exists "demo_all_access" on public.hydration_logs;
drop policy if exists "demo_all_access" on public.user_ai_settings;

drop policy if exists "users_manage_own_profile" on public.user_goal_profiles;
create policy "users_manage_own_profile" on public.user_goal_profiles
    for all to authenticated
    using (user_id = auth.uid())
    with check (user_id = auth.uid());

drop policy if exists "users_manage_own_workout_plans" on public.workout_plans;
create policy "users_manage_own_workout_plans" on public.workout_plans
    for all to authenticated
    using (exists (
        select 1 from public.user_goal_profiles p
        where p.id = profile_id and p.user_id = auth.uid()
    ))
    with check (exists (
        select 1 from public.user_goal_profiles p
        where p.id = profile_id and p.user_id = auth.uid()
    ));

drop policy if exists "users_manage_own_workout_exercises" on public.workout_exercises;
create policy "users_manage_own_workout_exercises" on public.workout_exercises
    for all to authenticated
    using (exists (
        select 1
        from public.workout_plans wp
        join public.user_goal_profiles p on p.id = wp.profile_id
        where wp.id = plan_id and p.user_id = auth.uid()
    ))
    with check (exists (
        select 1
        from public.workout_plans wp
        join public.user_goal_profiles p on p.id = wp.profile_id
        where wp.id = plan_id and p.user_id = auth.uid()
    ));

drop policy if exists "users_manage_own_progress_logs" on public.progress_logs;
create policy "users_manage_own_progress_logs" on public.progress_logs
    for all to authenticated
    using (exists (
        select 1 from public.user_goal_profiles p
        where p.id = profile_id and p.user_id = auth.uid()
    ))
    with check (exists (
        select 1 from public.user_goal_profiles p
        where p.id = profile_id and p.user_id = auth.uid()
    ));

drop policy if exists "users_manage_own_hydration_logs" on public.hydration_logs;
create policy "users_manage_own_hydration_logs" on public.hydration_logs
    for all to authenticated
    using (exists (
        select 1 from public.user_goal_profiles p
        where p.id = profile_id and p.user_id = auth.uid()
    ))
    with check (exists (
        select 1 from public.user_goal_profiles p
        where p.id = profile_id and p.user_id = auth.uid()
    ));

drop policy if exists "users_manage_own_ai_settings" on public.user_ai_settings;
create policy "users_manage_own_ai_settings" on public.user_ai_settings
    for all to authenticated
    using (user_id = auth.uid())
    with check (user_id = auth.uid());

grant usage on schema public to anon, authenticated;
revoke all on public.user_goal_profiles, public.workout_plans, public.workout_exercises,
    public.progress_logs, public.hydration_logs, public.user_ai_settings from anon;
grant select, insert, update, delete on public.user_goal_profiles, public.workout_plans,
    public.workout_exercises, public.progress_logs, public.hydration_logs, public.user_ai_settings to authenticated;
