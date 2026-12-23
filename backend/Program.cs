using KuyumcuKur.Api.Data;
using KuyumcuKur.Api.Hubs;
using KuyumcuKur.Api.Services;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);

// Yerel gizli yapılandırma (appsettings.Local.json) + dotnet user-secrets + ortam değişkenleri
builder.Configuration
    .AddJsonFile("appsettings.Local.json", optional: true, reloadOnChange: true)
    .AddUserSecrets<Program>(optional: true)
    .AddEnvironmentVariables();

// 1. Options
builder.Services.Configure<RateEngineOptions>(
    builder.Configuration.GetSection(RateEngineOptions.SectionName));
builder.Services.Configure<BilsoftOptions>(
    builder.Configuration.GetSection(BilsoftOptions.SectionName));
builder.Services.Configure<BilsoftV5Options>(
    builder.Configuration.GetSection(BilsoftV5Options.SectionName));

// 2. PostgreSQL + EF Core
var connectionString = builder.Configuration.GetConnectionString("DefaultConnection");
if (string.IsNullOrWhiteSpace(connectionString))
{
    throw new InvalidOperationException(
        "ConnectionStrings:DefaultConnection yapılandırılmamış. Lütfen 'dotnet user-secrets set' veya 'appsettings.Local.json' üzerinden tanımlayın.");
}

builder.Services.AddDbContext<AppDbContext>(options =>
    options.UseNpgsql(connectionString));

// 3. Caching, DataProtection (repo dışında kalıcı anahtar deposu), SignalR, Controllers & Swagger
builder.Services.AddMemoryCache();

var dataProtectionKeysDir = Path.Combine(
    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
    "KuyumcuKur",
    "DataProtectionKeys");
Directory.CreateDirectory(dataProtectionKeysDir);

builder.Services.AddDataProtection()
    .SetApplicationName("KuyumcuKur.Api")
    .PersistKeysToFileSystem(new DirectoryInfo(dataProtectionKeysDir));

builder.Services.AddSignalR();
builder.Services.AddControllers();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();

// 4. HttpClient for External Real Data Sources (Harem Altın, Altınkaynak, Truncgil)
builder.Services.AddHttpClient("ExternalRateProviders", client =>
{
    client.DefaultRequestHeaders.TryAddWithoutValidation(
        "User-Agent",
        "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.0.0 Safari/537.36");
    client.DefaultRequestHeaders.TryAddWithoutValidation("Accept-Language", "tr-TR,tr;q=0.9,en-US;q=0.8,en;q=0.7");
    client.Timeout = TimeSpan.FromSeconds(5);
});

builder.Services.AddHttpClient("BilsoftApi", client =>
{
    client.DefaultRequestHeaders.TryAddWithoutValidation("Accept", "application/json");
    client.Timeout = TimeSpan.FromSeconds(15);
});

builder.Services.AddHttpClient("BilsoftV5Api", client =>
{
    client.DefaultRequestHeaders.TryAddWithoutValidation("Accept", "application/json");
    client.Timeout = TimeSpan.FromSeconds(20);
});

builder.Services.AddHttpClient("TcmbClient", client =>
{
    client.DefaultRequestHeaders.TryAddWithoutValidation("Accept", "application/xml, text/xml");
    client.Timeout = TimeSpan.FromSeconds(8);
});

// 5. Domain Services & Background 3-Second Engine
builder.Services.AddSingleton<RateEngineState>();
builder.Services.AddSingleton<RateCalculationService>();
builder.Services.AddSingleton<RateCacheService>();
builder.Services.AddSingleton<BilsoftApiService>();
builder.Services.AddSingleton<BilsoftV5ApiService>();
builder.Services.AddSingleton<BilsoftV5PosService>();
builder.Services.AddSingleton<TcmbRateService>();

builder.Services.AddSingleton<LiveSimulationProvider>();
builder.Services.AddSingleton<IRateProvider, HaremAltinProvider>();
builder.Services.AddSingleton<IRateProvider, AltinKaynakProvider>();
builder.Services.AddSingleton<IRateProvider, TruncgilProvider>();
builder.Services.AddSingleton<IRateProvider>(sp => sp.GetRequiredService<LiveSimulationProvider>());

builder.Services.AddHostedService<MarketRateBackgroundService>();

// 6. CORS (React Vite frontend + SignalR credentials)
var allowedOrigins = builder.Configuration.GetSection("Cors:AllowedOrigins").Get<string[]>()
    ?? new[] { "http://localhost:5173", "http://127.0.0.1:5173" };

builder.Services.AddCors(options =>
{
    options.AddPolicy("FrontendPolicy", policy =>
    {
        policy.WithOrigins(allowedOrigins)
            .AllowAnyHeader()
            .AllowAnyMethod()
            .AllowCredentials();
    });
});

var app = builder.Build();

// Auto-create database tables & seed initial data anchored to live real market prices
using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
    var providers = scope.ServiceProvider.GetServices<IRateProvider>();
    var engineState = scope.ServiceProvider.GetRequiredService<RateEngineState>();
    var calculator = scope.ServiceProvider.GetRequiredService<RateCalculationService>();
    var logger = scope.ServiceProvider.GetRequiredService<ILoggerFactory>().CreateLogger("DbSeeder");

    await DbSeeder.SeedAsync(db, providers, engineState, calculator, logger);

    var cacheService = scope.ServiceProvider.GetRequiredService<RateCacheService>();
    await cacheService.EnsureLoadedAsync();
}

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

app.UseCors("FrontendPolicy");

app.MapControllers();
app.MapHub<RatesHub>("/hubs/rates");

app.Run();
