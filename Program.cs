using LevelUp.Components;
using LevelUp.Services;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.AspNetCore.Components.Server.ProtectedBrowserStorage;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.FileProviders;
using Supabase;
using Supabase.Extensions.DependencyInjection;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddRazorComponents().AddInteractiveServerComponents();
builder.Services.AddAuthorizationCore();
builder.Services.AddCascadingAuthenticationState();
var dataProtection = builder.Services.AddDataProtection().SetApplicationName("LevelUp");
var keyRingPath = builder.Configuration["DataProtection:KeyRingPath"];
if (!string.IsNullOrWhiteSpace(keyRingPath))
    dataProtection.PersistKeysToFileSystem(new DirectoryInfo(keyRingPath));
builder.Services.AddScoped<LevelUpAuthenticationStateProvider>();
builder.Services.AddScoped<AuthenticationStateProvider>(services =>
    services.GetRequiredService<LevelUpAuthenticationStateProvider>());
builder.Services.AddScoped<ProtectedLocalStorage>();
builder.Services.AddScoped<ProtectedSessionStorage>();

// Without credentials, the app uses the in-memory demo store instead.
var supabaseUrl = builder.Configuration["Supabase:Url"];
var supabaseKey = builder.Configuration["Supabase:Key"];
if (SupabaseService.IsValidConfig(supabaseUrl, supabaseKey))
{
    builder.Services.AddSupabase(
        supabaseUrl: supabaseUrl!,
        supabaseKey: supabaseKey!,
        configureOptions: options => { options.AutoConnectRealtime = false; });
}

builder.Services.AddScoped<SupabaseService>();
builder.Services.AddScoped<SupabaseSessionPersistence>();
builder.Services.AddScoped<AuthService>();
builder.Services.AddSingleton<LocalDemoStore>();
builder.Services.AddScoped<WorkoutGeneratorService>();
builder.Services.AddScoped<AiWorkoutGeneratorService>();
builder.Services.AddScoped<NutritionService>();
builder.Services.AddScoped<AppStateService>();
builder.Services.AddScoped<PageMemoryService>();
builder.Services.AddScoped<ToastService>();
builder.Services.Configure<OpenAiCompatibleOptions>(
    builder.Configuration.GetSection("AI:OpenAICompatible"));
builder.Services.AddScoped<AiSettingsService>();
builder.Services.AddHttpClient("AiProvider", client => client.Timeout = TimeSpan.FromSeconds(15));
builder.Services.AddScoped<AiModelDiscoveryService>();
builder.Services.AddHttpClient<StreamingAiService>(client => client.Timeout = TimeSpan.FromMinutes(2));

var app = builder.Build();

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error", createScopeForErrors: true);
    app.UseHsts();
}

app.UseAntiforgery();

app.MapGet("/healthz", () => Results.Ok("Healthy"));
app.UseStaticFiles(new StaticFileOptions
{
    FileProvider = new PhysicalFileProvider(
        Path.Combine(AppContext.BaseDirectory, "wwwroot", "_framework")),
    RequestPath = "/_framework"
});
app.MapStaticAssets();
app.MapRazorComponents<App>().AddInteractiveServerRenderMode();

app.Run();
