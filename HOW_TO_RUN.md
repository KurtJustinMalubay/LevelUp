# How to run Level Up

## 1. Install the tools

- [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0). Check with `dotnet --version`.
- [Node.js](https://nodejs.org) 18 or newer (only used to compile Tailwind CSS).
- A [Supabase](https://supabase.com) account is optional; the app runs in demo mode without one.

## 2. Build the CSS and run

From the project folder:

```bash
npm install
npm run css:build
dotnet run
```

Open the URL printed by `dotnet run` (by default, http://localhost:5080). With no Supabase credentials, choose **Continue with local demo** on the sign-in page. Plans, workouts and weigh-ins work in memory, but the data resets when the app stops.

The app targets .NET 10.

## 3. Optional: connect Supabase

1. Create a Supabase project.
2. In **SQL Editor** > **New query**, run the full contents of `schema.sql`. It enables email/password accounts, ownership columns and per-user Row-Level Security.
3. In **Project Settings** > **API**, copy the **Project URL** and the **publishable** (or legacy **anon**) key. Never use the secret or service-role key. The schema includes hydration tracking alongside plans and progress.
4. In **Authentication** > **URL Configuration**, set the local **Site URL** to the URL printed by `dotnet run` (for example `http://localhost:5080`) and add that origin to **Redirect URLs**. Sign-up requests return confirmation links to the app's `/login` page on the current origin; after confirming, sign in with the new credentials.

To keep the key out of source control, use user secrets:

```bash
dotnet user-secrets set "Supabase:Url" "https://YOUR-PROJECT.supabase.co"
dotnet user-secrets set "Supabase:Key" "your-publishable-or-anon-key"
```

Restart the app to use Supabase. Open **Create an account** to register, then complete the assessment before the dashboard. For an existing schema, re-running `schema.sql` removes the old open demo policies. Legacy profiles with no owner are intentionally left unassigned; export or back them up before migrating if you need to preserve them. While editing styles, run `npm run css:watch` in a second terminal.

The app stores refreshed Supabase sessions in protected browser storage. AI settings are stored per account in `user_ai_settings`; API keys are encrypted server-side with ASP.NET Core Data Protection before they reach the database. Run the updated `schema.sql` to create the table and RLS policy.

The Data Protection key ring is private server material: do not store it in Supabase or source control. For deployments, mount a private persistent directory and configure `DataProtection:KeyRingPath` to that directory. Restrict its file permissions to the app identity and share the same protected key ring across app instances. If those keys are lost, saved API keys cannot be decrypted.

## 4. Optional: enable streamed AI features

The app supports OpenAI-compatible chat-completions endpoints, Gemini, and Anthropic. The default endpoint is OpenAI with model `gpt-4o-mini`; configure other providers through **Settings** in the app. For the default OpenAI-compatible provider, user-secrets can be used:

```bash
dotnet user-secrets set "AI:OpenAICompatible:ApiKey" "your-api-key"
dotnet user-secrets set "AI:OpenAICompatible:BaseUrl" "https://api.openai.com/v1"
dotnet user-secrets set "AI:OpenAICompatible:Model" "gpt-4o-mini"
```

Restart the app after configuring user-secrets. The key stays server-side. When requested, an assessment sends your goal, age, height, weight, training level, generated weekly plan and optional notes to the selected provider. No demo AI response is used when the key is missing.
Remote providers must use HTTPS; HTTP is accepted only for a loopback development endpoint.

You can configure the provider, URL, model, and key from **Settings** in the app, and discover available models for supported providers. Settings are restored for the signed-in account after refresh; the API key remains write-only in the UI and is stored as server-encrypted ciphertext. Use this only over HTTPS. Meal ideas and assessments require a real provider key; deterministic plans and nutrition estimates remain available offline.

The **Coach** page streams normal questions only when a provider is configured. `/help` and `/plan [goal]` are handled locally; `/plan` prepares a deterministic plan draft, which is not saved until you choose to save it. Requests retain a bounded recent conversation and compact plan context to reduce token use.

## 5. Deploy to Render

1. Push the repository to GitHub and create a **Web Service** on Render connected to it. Render detects the root `Dockerfile`; leave the Dockerfile path as `./Dockerfile`.
2. Set the health check path to `/healthz`. The container listens on port `10000`.
3. In the service's **Environment** settings, add:
   - `ASPNETCORE_ENVIRONMENT` = `Production`
   - `Supabase__Url` = your Supabase project URL
   - `Supabase__Key` = your Supabase publishable (or legacy anon) key
4. Run `schema.sql` in the Supabase SQL Editor if you have not already, then set the deployed app's URL as the Supabase Auth **Site URL** and add it to **Redirect URLs**.

The app's records live in Supabase, but ASP.NET Core Data Protection keys do not. To preserve encrypted AI settings across deploys and restarts, attach a persistent disk to the Render service at `/var/data` and set `DataProtection__KeyRingPath` to `/var/data/keys`. Render persistent disks require a paid service plan. Without persistent storage, the app can still run, but replacing the key ring makes previously saved encrypted AI keys unreadable; users will need to save those keys again. Keep the disk private and do not back it up to source control.

Optionally set `AI__OpenAICompatible__ApiKey` in Render's environment for a server-wide default AI provider key. Users can also configure provider keys in the app; those are encrypted with the persistent Data Protection key ring.

## Troubleshooting

| Message | Fix |
| --- | --- |
| Demo mode banner | Expected when Supabase credentials are absent; data resets when the app stops. |
| Confirmation email received | Confirm the address, then return to the app and sign in with the new credentials. |
| Supabase tables/policies missing | Re-run `schema.sql` in the Supabase SQL Editor. |
| "Supabase rejected the API key" | Re-copy the publishable or anon key. |
| Page looks unstyled | Run `npm run css:build`. |
