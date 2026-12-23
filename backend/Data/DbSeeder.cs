using KuyumcuKur.Api.Dtos;
using KuyumcuKur.Api.Models;
using KuyumcuKur.Api.Services;
using Microsoft.EntityFrameworkCore;

namespace KuyumcuKur.Api.Data;

public static class DbSeeder
{
    public sealed record SeedItemSpec(
        string Code,
        string Name,
        string Category,
        int DecimalPlaces,
        bool IsVitrin,
        int SortOrder,
        decimal BaseRawBuy,
        decimal BaseRawSell,
        string MarginType,
        decimal BuyMargin,
        decimal SellMargin,
        decimal RoundStep);

    // Güncel piyasa bandında (Has Altın ~6.084+ TL) son çare yedek taban fiyatlar
    public static readonly IReadOnlyList<SeedItemSpec> InitialSpecs = new List<SeedItemSpec>
    {
        // 1. Has ve Küresel Değerler (HAS_KURESEL)
        new("HAS",        "Has Altın (0.995)",        "HAS_KURESEL",  2, true,  1,   6084.00m,   6123.00m, "FIXED",    5.00m,  10.00m, 0.50m),
        new("GRAM_ALTIN", "Gram Altın",               "HAS_KURESEL",  2, true,  2,   6067.00m,   6178.00m, "FIXED",    6.00m,  14.00m, 0.50m),
        new("ONS_ALTIN",  "Ons Altın ($)",            "HAS_KURESEL",  2, true,  3,   3654.00m,   3656.00m, "FIXED",    0.00m,   0.00m, 0.10m),
        new("GRAM_GUMUS", "Gram Gümüş",               "HAS_KURESEL",  2, false, 4,     68.19m,     78.41m, "FIXED",    0.25m,   0.45m, 0.05m),
        new("ONS_GUMUS",  "Ons Gümüş ($)",            "HAS_KURESEL",  2, false, 5,     41.68m,     48.08m, "FIXED",    0.00m,   0.00m, 0.01m),
        new("PLATIN",     "Platin ($)",               "HAS_KURESEL",  2, false, 6,   1328.00m,   1336.00m, "FIXED",    0.00m,   0.00m, 0.50m),

        // 2. Sarrafiye (Ziynet) Grubu (SARRAFIYE)
        new("CEYREK_YENI", "Çeyrek Altın (Yeni)",     "SARRAFIYE",    0, true,  10,   9890.00m,  10173.00m, "FIXED",   15.00m,  25.00m, 5.00m),
        new("CEYREK_ESKI", "Çeyrek Altın (Eski)",     "SARRAFIYE",    0, false, 11,   9890.00m,  10168.00m, "FIXED",   15.00m,  25.00m, 5.00m),
        new("YARIM_YENI",  "Yarım Altın (Yeni)",      "SARRAFIYE",    0, true,  12,  19749.00m,  20331.00m, "FIXED",   25.00m,  45.00m, 5.00m),
        new("YARIM_ESKI",  "Yarım Altın (Eski)",      "SARRAFIYE",    0, false, 13,  19749.00m,  20313.00m, "FIXED",   25.00m,  45.00m, 5.00m),
        new("TAM_YENI",    "Tam Ziynet (Yeni)",       "SARRAFIYE",    0, true,  14,  39456.00m,  40418.00m, "FIXED",   40.00m,  80.00m, 10.00m),
        new("TAM_ESKI",    "Tam Ziynet (Eski)",       "SARRAFIYE",    0, false, 15,  39456.00m,  40414.00m, "FIXED",   40.00m,  80.00m, 10.00m),
        new("CUMHURIYET",  "Cumhuriyet (Ata)",        "SARRAFIYE",    0, true,  16,  40374.00m,  41217.00m, "FIXED",   50.00m,  90.00m, 10.00m),
        new("GREMSE",      "Gremse",                  "SARRAFIYE",    0, false, 17,  97233.00m, 100651.00m, "FIXED",  100.00m, 200.00m, 10.00m),
        new("RESAT",       "Reşat Altın",             "SARRAFIYE",    0, false, 18,  39935.00m,  42780.00m, "FIXED",   50.00m,  90.00m, 10.00m),

        // 3. Bilezik ve Ayar Grubu (BIL_AYAR)
        new("AYAR_22",     "22 Ayar Bilezik (Gram)",  "BIL_AYAR",     2, true,  20,   5549.00m,   5955.00m, "FIXED",   10.00m,  20.00m, 0.50m),
        new("AYAR_18",     "18 Ayar Altın",           "BIL_AYAR",     2, false, 21,   4197.00m,   4592.00m, "PERCENT",  0.30m,   0.60m, 0.50m),
        new("AYAR_14",     "14 Ayar Altın",           "BIL_AYAR",     2, false, 22,   3439.00m,   3582.00m, "PERCENT",  0.35m,   0.70m, 0.50m),
        new("AYAR_8",      "8 Ayar Altın",            "BIL_AYAR",     2, false, 23,   1824.00m,   2063.00m, "PERCENT",  0.40m,   0.80m, 0.50m),

        // 4. Döviz ve Parite Grubu (DOVIZ_PARITE)
        new("USD_TRY",     "USD/TRY",                 "DOVIZ_PARITE", 4, true,  30,     50.7200m,   50.8800m, "FIXED",    0.04m,   0.06m, 0.01m),
        new("EUR_TRY",     "EUR/TRY",                 "DOVIZ_PARITE", 4, true,  31,     55.2470m,   55.5780m, "FIXED",    0.05m,   0.07m, 0.01m),
        new("GBP_TRY",     "GBP/TRY",                 "DOVIZ_PARITE", 4, false, 32,     66.0420m,   66.8110m, "FIXED",    0.06m,   0.09m, 0.01m),
        new("CHF_TRY",     "CHF/TRY",                 "DOVIZ_PARITE", 4, false, 33,     60.0290m,   60.8090m, "FIXED",    0.05m,   0.08m, 0.01m),
        new("SAR_TRY",     "SAR/TRY",                 "DOVIZ_PARITE", 4, false, 34,     13.4170m,   13.6560m, "FIXED",    0.02m,   0.03m, 0.01m),
        new("EUR_USD",     "EUR/USD Paritesi",        "DOVIZ_PARITE", 4, false, 35,      1.0858m,    1.0958m, "FIXED",    0.0000m, 0.0000m, 0.0001m),
    };

    public static async Task SeedAsync(
        AppDbContext db,
        IEnumerable<IRateProvider> providers,
        RateEngineState engineState,
        RateCalculationService calculator,
        ILogger logger,
        CancellationToken cancellationToken = default)
    {
        await db.Database.EnsureCreatedAsync(cancellationToken);
        await EnsureBilsoftTablesAsync(db, cancellationToken);
        await EnsurePosSettingsTableAsync(db, cancellationToken);

        var providerList = providers.ToList();

        // 1. Veri kaynaklarını oluştur / güncel uç adresleriyle senkronize et
        await EnsureDataSourcesAsync(db, logger, cancellationToken);

        // 2. Market Items & Margin Rules oluştur
        if (!await db.MarketItems.AnyAsync(cancellationToken))
        {
            var items = InitialSpecs.Select(spec => new MarketItem
            {
                Code = spec.Code,
                Name = spec.Name,
                Category = spec.Category,
                DecimalPlaces = spec.DecimalPlaces,
                IsVitrin = spec.IsVitrin,
                IsActive = true,
                SortOrder = spec.SortOrder
            }).ToList();

            db.MarketItems.AddRange(items);
            await db.SaveChangesAsync(cancellationToken);

            var specMap = InitialSpecs.ToDictionary(s => s.Code);
            var marginRules = items.Select(item =>
            {
                var spec = specMap[item.Code];
                return new MarginRule
                {
                    ItemId = item.Id,
                    MarginType = spec.MarginType,
                    BuyMargin = spec.BuyMargin,
                    SellMargin = spec.SellMargin,
                    RoundStep = spec.RoundStep
                };
            }).ToList();

            db.MarginRules.AddRange(marginRules);
            await db.SaveChangesAsync(cancellationToken);
            logger.LogInformation("Seeded {Count} market items and margin rules.", items.Count);
        }

        // 3. current_rates boşsa ÖNCE gerçek canlı veri sağlayıcısından ilk kurları çek ve open/high/low sıfırla
        if (!await db.CurrentRates.AnyAsync(cancellationToken))
        {
            var sources = await db.DataSources.OrderBy(s => s.Priority).ToListAsync(cancellationToken);
            var (bootstrapSource, liveQuotes) = await FetchInitialRealQuotesAsync(sources, providerList, logger, cancellationToken);

            var simProvider = providerList.OfType<LiveSimulationProvider>().FirstOrDefault();
            if (liveQuotes is { Count: > 0 } && simProvider is not null)
            {
                simProvider.SyncBaselineFromRealQuotes(liveQuotes);
            }

            if (bootstrapSource is not null)
            {
                var isSim = providerList.FirstOrDefault(p => p.Matches(bootstrapSource))?.IsSimulation ?? false;
                engineState.SetActiveSource(bootstrapSource.Id, bootstrapSource.Name, isSim);
            }

            var fallbackSource = bootstrapSource ?? sources.OrderByDescending(s => s.Priority).First();
            var items = await db.MarketItems
                .Include(m => m.MarginRule)
                .OrderBy(m => m.SortOrder)
                .ToListAsync(cancellationToken);

            var specMap = InitialSpecs.ToDictionary(s => s.Code);
            var now = DateTime.UtcNow;
            var currentRates = new List<CurrentRate>(items.Count);

            foreach (var item in items)
            {
                var spec = specMap[item.Code];
                decimal rawBuy = spec.BaseRawBuy;
                decimal rawSell = spec.BaseRawSell;

                if (liveQuotes is not null &&
                    liveQuotes.TryGetValue(item.Code, out var q) &&
                    calculator.IsValidRawQuote(q))
                {
                    rawBuy = q.RawBuy;
                    rawSell = q.RawSell;
                }

                var (finalBuy, finalSell) = calculator.ApplyMarginRule(rawBuy, rawSell, item.MarginRule, item.DecimalPlaces);

                // İlk çekilen gerçek piyasa fiyatını baz alarak open_price, daily_high, daily_low sıfırla
                currentRates.Add(new CurrentRate
                {
                    ItemId = item.Id,
                    SourceId = fallbackSource.Id,
                    RawBuy = rawBuy,
                    RawSell = rawSell,
                    FinalBuy = finalBuy,
                    FinalSell = finalSell,
                    OpenPrice = finalSell,
                    DailyHigh = finalSell,
                    DailyLow = finalBuy,
                    ChangePct = 0m,
                    Direction = "SABIT",
                    UpdatedAt = now
                });
            }

            db.CurrentRates.AddRange(currentRates);
            await db.SaveChangesAsync(cancellationToken);
            logger.LogInformation(
                "Initialized {Count} current_rates from live source '{Source}'.",
                currentRates.Count,
                fallbackSource.Name);
        }

        // 4. price_history boşsa o anki gerçek canlı alış/satış fiyatını baz alarak 30 gün + 24 saat + 1 saat geçmişi üret
        if (!await db.PriceHistories.AnyAsync(cancellationToken))
        {
            var itemsWithRates = await db.MarketItems
                .Include(m => m.CurrentRate)
                .ToListAsync(cancellationToken);

            var now = DateTime.UtcNow;
            var allHistory = new List<PriceHistory>(itemsWithRates.Count * 300);

            foreach (var item in itemsWithRates)
            {
                if (item.CurrentRate is null || item.CurrentRate.FinalBuy <= 0m || item.CurrentRate.FinalSell <= 0m)
                    continue;

                var rng = new Random(item.Id * 7919 + 2026);
                var targetBuy = item.CurrentRate.FinalBuy;
                var targetSell = item.CurrentRate.FinalSell;
                var spreadRatio = targetBuy > 0 ? (targetSell - targetBuy) / targetBuy : 0.005m;

                // -30d .. -24h (4 saatte bir), -24h .. -1h (15 dk'da bir), -1h .. şimdi (2 dk'da bir)
                var timestamps = new List<DateTime>(300);
                for (var t = now.AddDays(-30); t < now.AddHours(-24); t = t.AddHours(4))
                    timestamps.Add(t);
                for (var t = now.AddHours(-24); t < now.AddHours(-1); t = t.AddMinutes(15))
                    timestamps.Add(t);
                for (var t = now.AddHours(-1); t <= now; t = t.AddMinutes(2))
                    timestamps.Add(t);

                int count = timestamps.Count;
                double driftStart = item.Category == "DOVIZ_PARITE" ? -0.016 : -0.038;
                double startFactor = 1.0 + driftStart + (rng.NextDouble() - 0.5) * 0.012;
                var walk = new double[count];
                walk[0] = startFactor;

                double stepVolatility = item.Category == "DOVIZ_PARITE" ? 0.0012 : 0.0022;
                for (int i = 1; i < count; i++)
                {
                    double shock = (rng.NextDouble() * 2.0 - 1.0) * stepVolatility;
                    walk[i] = walk[i - 1] + shock;
                }

                // Son noktayı tam olarak güncel gerçek fiyata (1.0) sabitle -> grafikte ani uçurum oluşmaz
                double endError = walk[count - 1] - 1.0;
                for (int i = 0; i < count; i++)
                {
                    double progress = (double)i / (count - 1);
                    double factor = Math.Max(0.80, walk[i] - endError * progress);

                    var buy = i == count - 1
                        ? targetBuy
                        : RateCalculationService.RoundToDecimals(targetBuy * (decimal)factor, item.DecimalPlaces);
                    var sell = i == count - 1
                        ? targetSell
                        : RateCalculationService.RoundToDecimals(buy * (1m + spreadRatio), item.DecimalPlaces);
                    if (sell < buy) sell = buy;

                    allHistory.Add(new PriceHistory
                    {
                        ItemId = item.Id,
                        FinalBuy = buy,
                        FinalSell = sell,
                        RecordedAt = timestamps[i]
                    });
                }
            }

            const int batchSize = 1000;
            for (int i = 0; i < allHistory.Count; i += batchSize)
            {
                db.PriceHistories.AddRange(allHistory.Skip(i).Take(batchSize));
                await db.SaveChangesAsync(cancellationToken);
            }

            logger.LogInformation("Seeded {Count} realistic price_history records anchored to live market prices.", allHistory.Count);
        }
    }

    private static async Task EnsureBilsoftTablesAsync(AppDbContext db, CancellationToken cancellationToken)
    {
        await db.Database.ExecuteSqlRawAsync(@"
CREATE TABLE IF NOT EXISTS bilsoft_stocks (
    id SERIAL PRIMARY KEY,
    external_id INTEGER NULL,
    kod VARCHAR(60) NOT NULL UNIQUE,
    ad VARCHAR(200) NOT NULL,
    grup VARCHAR(100) NOT NULL DEFAULT 'Kuyumculuk',
    a_fiyat NUMERIC(18,2) NOT NULL DEFAULT 0,
    s_fiyat NUMERIC(18,2) NOT NULL DEFAULT 0,
    birim VARCHAR(30) NOT NULL DEFAULT 'GR',
    kdv_oran VARCHAR(16) NOT NULL DEFAULT '0',
    barkod VARCHAR(80) NOT NULL DEFAULT '',
    milyem NUMERIC(10,4) NOT NULL DEFAULT 0.9160,
    gram_agirlik NUMERIC(18,4) NOT NULL DEFAULT 1,
    aciklama VARCHAR(400) NOT NULL DEFAULT '',
    synced_to_bilsoft BOOLEAN NOT NULL DEFAULT FALSE,
    created_at TIMESTAMPTZ NOT NULL DEFAULT NOW()
);

CREATE TABLE IF NOT EXISTS bilsoft_invoices (
    id SERIAL PRIMARY KEY,
    external_id INTEGER NULL,
    evrak_no VARCHAR(60) NOT NULL UNIQUE,
    fatura_turu VARCHAR(20) NOT NULL DEFAULT 'SATIS',
    unvan VARCHAR(200) NOT NULL DEFAULT '',
    fat_tarih TIMESTAMPTZ NOT NULL DEFAULT NOW(),
    toplam NUMERIC(18,2) NOT NULL DEFAULT 0,
    kdv NUMERIC(18,2) NOT NULL DEFAULT 0,
    gtoplam NUMERIC(18,2) NOT NULL DEFAULT 0,
    maliyet NUMERIC(18,2) NOT NULL DEFAULT 0,
    odeme_sekli VARCHAR(60) NOT NULL DEFAULT 'Nakit',
    para_birimi VARCHAR(16) NOT NULL DEFAULT 'TL',
    aciklama VARCHAR(600) NOT NULL DEFAULT '',
    has_rate_at_date NUMERIC(18,4) NULL,
    synced_to_bilsoft BOOLEAN NOT NULL DEFAULT FALSE,
    created_at TIMESTAMPTZ NOT NULL DEFAULT NOW()
);
CREATE INDEX IF NOT EXISTS ix_bilsoft_invoices_fat_tarih ON bilsoft_invoices (fat_tarih);
", cancellationToken);
    }

    private static async Task EnsurePosSettingsTableAsync(AppDbContext db, CancellationToken cancellationToken)
    {
        await db.Database.ExecuteSqlRawAsync(@"
CREATE TABLE IF NOT EXISTS pos_setting_profiles (
    id SERIAL PRIMARY KEY,
    name VARCHAR(150) NOT NULL,
    provider_type VARCHAR(30) NOT NULL DEFAULT 'FizikiPOS',
    bank_name VARCHAR(120) NOT NULL DEFAULT '',
    host VARCHAR(200) NOT NULL DEFAULT '',
    port INTEGER NULL,
    username VARCHAR(160) NOT NULL DEFAULT '',
    protected_password TEXT NOT NULL DEFAULT '',
    protected_secret_key TEXT NOT NULL DEFAULT '',
    bilsoft_bank_account_id INTEGER NULL,
    invoice_prefix VARCHAR(20) NOT NULL DEFAULT 'SAT-',
    is_active BOOLEAN NOT NULL DEFAULT TRUE,
    is_default BOOLEAN NOT NULL DEFAULT FALSE,
    created_at TIMESTAMPTZ NOT NULL DEFAULT NOW(),
    updated_at TIMESTAMPTZ NOT NULL DEFAULT NOW()
);
CREATE INDEX IF NOT EXISTS ix_pos_setting_profiles_is_default ON pos_setting_profiles (is_default);
", cancellationToken);
    }

    private static async Task EnsureDataSourcesAsync(AppDbContext db, ILogger logger, CancellationToken cancellationToken)
    {
        var desired = new List<(string MatchKey, string Name, string Url, int Priority, int TimeoutMs, string Status)>
        {
            ("harem",       "Harem Altın",              "https://www.haremaltin.com/ajax/all_prices",   1, 2500, "HAZIR"),
            ("altinkaynak", "Altınkaynak",              "https://static.altinkaynak.com/public/Gold",   2, 2500, "HAZIR"),
            ("truncgil",    "Truncgil Finans",          "https://finans.truncgil.com/v4/today.json",    3, 2500, "HAZIR"),
            ("internal://", "Canlı Piyasa Simülasyonu", "internal://live-market-simulator",             4,  500, "SON ÇARE YEDEK")
        };

        var existing = await db.DataSources.ToListAsync(cancellationToken);
        bool changed = false;

        foreach (var spec in desired)
        {
            var found = existing.FirstOrDefault(s =>
                s.EndpointUrl.Contains(spec.MatchKey, StringComparison.OrdinalIgnoreCase) ||
                s.Name.Equals(spec.Name, StringComparison.OrdinalIgnoreCase));

            if (found is null)
            {
                db.DataSources.Add(new DataSource
                {
                    Name = spec.Name,
                    EndpointUrl = spec.Url,
                    Priority = spec.Priority,
                    TimeoutMs = spec.TimeoutMs,
                    FailCount = 0,
                    IsActive = true,
                    LastStatus = spec.Status
                });
                changed = true;
            }
            else
            {
                if (found.EndpointUrl != spec.Url || found.Priority != spec.Priority)
                {
                    found.EndpointUrl = spec.Url;
                    found.Priority = spec.Priority;
                    found.TimeoutMs = spec.TimeoutMs;
                    found.FailCount = 0;
                    found.IsActive = true;
                    found.LastStatus = spec.Status;
                    changed = true;
                }
            }
        }

        if (changed)
        {
            await db.SaveChangesAsync(cancellationToken);
            logger.LogInformation("Synchronized data_sources configuration (Harem Altın, Altınkaynak, Truncgil Finans, Simülasyon).");
        }
    }

    private static async Task<(DataSource? Source, Dictionary<string, RawRateQuote>? Quotes)> FetchInitialRealQuotesAsync(
        List<DataSource> sources,
        List<IRateProvider> providers,
        ILogger logger,
        CancellationToken cancellationToken)
    {
        foreach (var source in sources.Where(s => s.IsActive).OrderBy(s => s.Priority))
        {
            var provider = providers.FirstOrDefault(p => p.Matches(source));
            if (provider is null || provider.IsSimulation) continue;

            logger.LogInformation("Startup bootstrap: fetching live prices from {SourceName} ({Url})...", source.Name, source.EndpointUrl);
            var quotes = await provider.FetchRatesAsync(source, cancellationToken);
            if (quotes is { Count: > 0 })
            {
                source.FailCount = 0;
                source.LastStatus = $"BAŞARILI ({quotes.Count} kalem)";
                logger.LogInformation("Startup bootstrap succeeded from {SourceName} with {Count} live quotes.", source.Name, quotes.Count);
                return (source, quotes);
            }
        }

        logger.LogWarning("Startup bootstrap could not reach any external provider; falling back to latest baseline.");
        return (null, null);
    }
}
