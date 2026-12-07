# Level Up

A .NET 10 Blazor Web App that builds a gym plan around your goal, tracks your workouts and weight, and sets daily calorie, macro and water targets. Data is stored in Supabase (PostgreSQL) when configured; without credentials, the app runs in demo mode with in-memory data.

For local setup, Supabase configuration, and Render deployment, see [HOW_TO_RUN.md](HOW_TO_RUN.md).

## Features

- **Accounts and onboarding**: Supabase email/password sign-up and sign-in, protected session restore, sign-out, and account-scoped data. New accounts start with the guided fitness assessment. Without Supabase, a clearly labeled local demo is available.
- **Plan generator**: choose a goal (weight loss, muscle gain, strength, endurance), weight, intensity and timeline (4, 8, 12 or 16 weeks). Get a split matched to your level: 3-day full body, 4-day upper/lower, or 5–6 day push/pull/legs plus upper/lower. Sets, reps and rest follow the goal. Preview, try different exercises, then save.
- **AI coaching**: a streaming coach chat, fitness assessments, follow-up questions and meal ideas through OpenAI-compatible, Gemini or Anthropic providers. `/help` and `/plan [goal]` are local slash commands; plan drafts use the deterministic rule engine and consume no AI tokens.
- **Lean AI requests**: chat history is bounded and compacted before sending, local commands never call a provider, and streamed UI updates are throttled. Provider output is capped to 700 tokens; no mock AI responses are generated.
- **AI settings**: configure the provider, endpoint, model mode and API key in the app. Settings are saved per account in Supabase; the app server encrypts the API key with ASP.NET Core Data Protection before storing it.
- **Workouts**: weekly split viewer with week and day selectors, exercise instructions, check-off per exercise or per day, completion progress and a rest timer.
- **Progress**: weigh-in history, target-referenced trend chart, goal milestones, workout consistency, streak, adherence and week-by-week history.
- **Nutrition**: Mifflin-St Jeor calorie and macro estimates, macro visualization, profile-linked daily hydration tracking and a six-part meal structure.
- **Dashboard**: current week, today's session, streak, adherence, weight change and calorie target.
- Per-account page drafts and selections survive refreshes; workout, plan, weigh-in, nutrition and coach work is restored on the same device.
- Light and dark mode, responsive sidebar navigation on desktop and a bottom bar on phones.
- UX research applied interaction patterns from [Hevy](https://www.hevyapp.com/features/) (fast workout logging and progress), [Strongr Fastr](https://www.strongrfastr.com/app/onboard/1) (goal-first onboarding), and privacy-aware consent patterns. The interface is an original design, not a copy of those products.

## Tech stack

| Area | Choice |
| --- | --- |
| App | .NET 10, Blazor Web App, `InteractiveServer` render mode |
| Data | Supabase PostgreSQL via `Supabase` and `Supabase.Extensions.DependencyInjection` (v8), with an in-memory demo fallback |
| AI | Server-side streaming for OpenAI-compatible, Gemini and Anthropic APIs |
| Styling | Tailwind CSS v4 (CLI), Barlow and Barlow Condensed |

## Architecture

- `Models/` are Supabase `BaseModel` classes (plus the calculated `NutritionRecommendation`).
- `Services/SupabaseService.cs` is the only code that touches the Supabase SDK. Components never import it.
- `Services/StreamingAiService.cs` streams replies from the configured AI provider; credentials stay server-side.
- `Services/AuthService.cs` coordinates Supabase email/password auth, protected browser session persistence and the explicitly temporary demo identity.
- `Services/AiSettingsService.cs` encrypts the API key on the server and persists it with account-scoped provider preferences; `Services/PageMemoryService.cs` stores account-scoped page drafts.
- `Services/LocalDemoStore.cs` backs testing when Supabase settings are absent. Demo data is scoped to the current demo identity, held in memory and resets on restart.
- `Services/WorkoutGeneratorService.cs` is deterministic: the same inputs give the same plan. Exercises are chosen from movement-pattern pools; "Try different exercises" rotates the picks.
- `Services/NutritionService.cs` holds all calorie, macro, hydration and meal logic.
- `Services/AppStateService.cs` is a scoped container that loads the profile, plan and logs once, and exposes derived stats (current week, streak, adherence). Pages inherit `AppPageBase` to stay in sync with it.
- `StatusBanner` handles loading, "Supabase not configured", error and empty states for every page.

## How tracking works

A plan stores one training week as a template. Checking off an exercise writes a `progress_logs` row for that exercise and week number, so each week starts fresh. Hydration entries are stored in `hydration_logs` by profile and timestamp. In demo mode, both are kept in memory and reset on restart.

## Account data and security

- Supabase profiles are owned by `auth.uid()` and related plans, workouts, progress and hydration are protected by Row-Level Security. The app uses the publishable/anon key only; never use a service-role key.
- AI settings are stored in `user_ai_settings`, protected by per-user RLS. The API key column contains only ASP.NET Core Data Protection ciphertext, with the key ring kept on the server and outside the database. A database user can read their own ciphertext but cannot decrypt it without the private server key ring. Protect and persist that key ring in deployments; losing it makes saved API keys undecryptable.
- When updating an existing database, `schema.sql` leaves previously unowned demo rows unassigned and inaccessible to normal users. Back up or export any legacy data you need before applying the migration; it is never silently attributed to a new account.
- Email confirmation behavior follows the Supabase project's Auth settings. If confirmation is enabled, verify the email and then sign in. The local demo is not a persistent account and resets when the app process stops.
- Saving a new plan replaces the old plan and its check-offs. Weigh-ins are kept.
- Nutrition figures are estimates, not medical advice.
