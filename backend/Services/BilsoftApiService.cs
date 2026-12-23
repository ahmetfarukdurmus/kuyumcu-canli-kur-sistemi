using System.Globalization;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using KuyumcuKur.Api.Data;
using KuyumcuKur.Api.Dtos;
using KuyumcuKur.Api.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;

namespace KuyumcuKur.Api.Services;

/// <summary>
/// Bilsoft V4 Ön Muhasebe REST API (https://apiv4.bilsoft.com) istemcisi.
/// - Bearer Token (/api/Auth/GirisYap + /api/Auth/GirisYapDonemGetir)
/// - Stok (/api/Stok/getall, /api/Stok/add)
/// - Cari (/api/CariKart/getall, /api/CariKart/add)
/// - Fatura (/api/Fatura/GetListAll, /api/Fatura/Add)
/// Firma VKN/Kullanıcı bilgileri henüz tanımlanmadıysa API anahtarını canlı doğrular ve
/// PostgreSQL Bilsoft test/ayna tabloları üzerinden kesintisiz çalışır; firma bilgileri
/// girildiği anda tüm işlemler doğrudan canlı Bilsoft V4 sunucusuna akar.
/// </summary>
public sealed class BilsoftApiService
{
    private const string PosLockCachePrefix = "bilsoft_pos_lock_";

    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        PropertyNameCaseInsensitive = true
    };

    private readonly IHttpClientFactory _httpClientFactory;
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly RateCacheService _rateCacheService;
    private readonly IMemoryCache _memoryCache;
    private readonly ILogger<BilsoftApiService> _logger;
    private readonly SemaphoreSlim _authLock = new(1, 1);

    private readonly BilsoftOptions _options;
    private string? _cachedToken;
    private DateTime _tokenExpiresAtUtc = DateTime.MinValue;
    private bool? _isApiKeyVerified;
    private string _lastStatusMessage = "Bilsoft V4 bağlantısı başlatılıyor...";

    public BilsoftApiService(
        IHttpClientFactory httpClientFactory,
        IServiceScopeFactory scopeFactory,
        RateCacheService rateCacheService,
        IMemoryCache memoryCache,
        IOptions<BilsoftOptions> options,
        ILogger<BilsoftApiService> logger)
    {
        _httpClientFactory = httpClientFactory;
        _scopeFactory = scopeFactory;
        _rateCacheService = rateCacheService;
        _memoryCache = memoryCache;
        _logger = logger;

        var opt = options.Value;
        _options = new BilsoftOptions
        {
            BaseUrl = string.IsNullOrWhiteSpace(opt.BaseUrl) ? "https://apiv4.bilsoft.com" : opt.BaseUrl.TrimEnd('/'),
            ApiVersion = string.IsNullOrWhiteSpace(opt.ApiVersion) ? "V4" : opt.ApiVersion,
            ApiKullaniciAdi = opt.ApiKullaniciAdi ?? string.Empty,
            ApiSifre = opt.ApiSifre ?? string.Empty,
            VergiNumarasi = opt.VergiNumarasi ?? string.Empty,
            KullaniciAdi = opt.KullaniciAdi ?? string.Empty,
            KullaniciSifre = opt.KullaniciSifre ?? string.Empty,
            VeritabaniAd = opt.VeritabaniAd ?? string.Empty,
            DonemYil = string.IsNullOrWhiteSpace(opt.DonemYil) ? DateTime.UtcNow.Year.ToString() : opt.DonemYil,
            SubeAd = string.IsNullOrWhiteSpace(opt.SubeAd) ? "Merkez" : opt.SubeAd,
            MacAdresi = string.IsNullOrWhiteSpace(opt.MacAdresi) ? "00-15-5D-01-02-03" : opt.MacAdresi
        };
    }

    public bool HasCompanyCredentials =>
        !string.IsNullOrWhiteSpace(_options.VergiNumarasi) &&
        !string.IsNullOrWhiteSpace(_options.KullaniciAdi) &&
        !string.IsNullOrWhiteSpace(_options.KullaniciSifre);

    public async Task<BilsoftConnectionStatusDto> GetStatusAsync(CancellationToken cancellationToken = default)
    {
        if (HasCompanyCredentials)
        {
            await TryEnsureTokenAsync(cancellationToken);
        }
        else if (_isApiKeyVerified is null)
        {
            await VerifyApiKeyAgainstLiveBilsoftAsync(cancellationToken);
        }

        var isLive = !string.IsNullOrEmpty(_cachedToken) && DateTime.UtcNow < _tokenExpiresAtUtc;
        int stockCount;
        int invoiceCount;

        if (isLive)
        {
            var liveStocks = await FetchLiveStocksFromBilsoftAsync(_cachedToken!, cancellationToken);
            var liveInvoices = await FetchLiveInvoicesFromBilsoftAsync(_cachedToken!, cancellationToken);
            stockCount = liveStocks?.Count ?? 0;
            invoiceCount = liveInvoices?.Count ?? 0;
        }
        else
        {
            using var scope = _scopeFactory.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            stockCount = await db.BilsoftStocks.CountAsync(cancellationToken);
            invoiceCount = await db.BilsoftInvoices.CountAsync(cancellationToken);
        }

        return new BilsoftConnectionStatusDto
        {
            BaseUrl = _options.BaseUrl,
            ApiVersion = _options.ApiVersion,
            ApiKullaniciAdi = _options.ApiKullaniciAdi,
            IsApiKeyVerified = _isApiKeyVerified == true || isLive,
            IsLiveConnected = isLive,
            HasCompanyCredentials = HasCompanyCredentials,
            Mode = isLive
                ? "BILSOFT_V4_LIVE"
                : (_isApiKeyVerified == true ? "API_KEY_VERIFIED_LOCAL_MIRROR" : "LOCAL_MIRROR"),
            StatusMessage = _lastStatusMessage,
            TokenExpiresAtUtc = isLive ? _tokenExpiresAtUtc : null,
            StockCount = stockCount,
            InvoiceCount = invoiceCount
        };
    }

    public async Task<BilsoftConnectionStatusDto> ConfigureCompanyCredentialsAsync(
        BilsoftConfigureRequest request,
        CancellationToken cancellationToken = default)
    {
        await _authLock.WaitAsync(cancellationToken);
        try
        {
            if (!string.IsNullOrWhiteSpace(request.BaseUrl))
                _options.BaseUrl = request.BaseUrl.Trim().TrimEnd('/');

            _options.VergiNumarasi = request.VergiNumarasi?.Trim() ?? string.Empty;
            _options.KullaniciAdi = request.KullaniciAdi?.Trim() ?? string.Empty;
            _options.KullaniciSifre = request.KullaniciSifre?.Trim() ?? string.Empty;
            if (!string.IsNullOrWhiteSpace(request.VeritabaniAd))
                _options.VeritabaniAd = request.VeritabaniAd.Trim();
            if (!string.IsNullOrWhiteSpace(request.DonemYil))
                _options.DonemYil = request.DonemYil.Trim();
            if (!string.IsNullOrWhiteSpace(request.SubeAd))
                _options.SubeAd = request.SubeAd.Trim();

            _cachedToken = null;
            _tokenExpiresAtUtc = DateTime.MinValue;
        }
        finally
        {
            _authLock.Release();
        }

        if (HasCompanyCredentials)
        {
            await TryEnsureTokenAsync(cancellationToken);
        }
        else
        {
            await VerifyApiKeyAgainstLiveBilsoftAsync(cancellationToken);
        }

        return await GetStatusAsync(cancellationToken);
    }

    /// <summary>
    /// BLS- API anahtarının Bilsoft V4 sunucusunda geçerli olduğunu doğrular.
    /// </summary>
    private async Task VerifyApiKeyAgainstLiveBilsoftAsync(CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(_options.ApiKullaniciAdi) || string.IsNullOrWhiteSpace(_options.ApiSifre))
        {
            _isApiKeyVerified = false;
            _lastStatusMessage = "appsettings.json içinde Bilsoft API kullanıcı adı/şifre tanımlı değil.";
            return;
        }

        try
        {
            var client = _httpClientFactory.CreateClient("BilsoftApi");
            var probePayload = new
            {
                vergiNumarasi = "0000000000",
                kullaniciAdi = "_probe_",
                kullaniciSifre = "_probe_",
                veritabaniAd = "probe",
                donemYil = _options.DonemYil,
                subeAd = _options.SubeAd,
                apiKullaniciAdi = _options.ApiKullaniciAdi,
                apiKullaniciSifre = _options.ApiSifre,
                macAdresi = _options.MacAdresi
            };

            using var content = new StringContent(JsonSerializer.Serialize(probePayload), Encoding.UTF8, "application/json");
            using var resp = await client.PostAsync($"{_options.BaseUrl}/api/Auth/GirisYap", content, cancellationToken);
            var raw = await resp.Content.ReadAsStringAsync(cancellationToken);

            // Bilsoft V4 önce API anahtarını doğrular; geçersizse AuthManagerWrongApiUsernameOrPassword döner.
            // Geçerliyse firma kullanıcı kontrolüne geçer (AuthManagerWrongUsernameOrPassword).
            if (raw.Contains("AuthManagerWrongApiUsernameOrPassword", StringComparison.OrdinalIgnoreCase))
            {
                _isApiKeyVerified = false;
                _lastStatusMessage = "Bilsoft V4 API kullanıcı adı veya şifresi sunucu tarafından reddedildi.";
            }
            else if (raw.Contains("AuthManagerWrongUsernameOrPassword", StringComparison.OrdinalIgnoreCase) || resp.IsSuccessStatusCode)
            {
                _isApiKeyVerified = true;
                _lastStatusMessage =
                    $"Bilsoft V4 API anahtarı ({_options.ApiKullaniciAdi}) {_options.BaseUrl} üzerinde doğrulandı. Firma VKN/Kullanıcı bilgisi girilene kadar yerel PostgreSQL Bilsoft ayna deposu aktif.";
            }
            else
            {
                _isApiKeyVerified = false;
                _lastStatusMessage = $"Bilsoft V4 yanıtı: HTTP {(int)resp.StatusCode}";
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Bilsoft V4 API key probe failed.");
            _isApiKeyVerified = false;
            _lastStatusMessage = "Bilsoft V4 sunucusuna şu an ulaşılamıyor; yerel PostgreSQL ayna deposu aktif.";
        }
    }

    /// <summary>
    /// Bilsoft V4 /api/Auth/GirisYapDonemGetir + /api/Auth/GirisYap ile Bearer Token alır.
    /// </summary>
    private async Task<string?> TryEnsureTokenAsync(CancellationToken cancellationToken)
    {
        if (!HasCompanyCredentials)
            return null;

        if (!string.IsNullOrEmpty(_cachedToken) && DateTime.UtcNow.AddMinutes(2) < _tokenExpiresAtUtc)
            return _cachedToken;

        await _authLock.WaitAsync(cancellationToken);
        try
        {
            if (!string.IsNullOrEmpty(_cachedToken) && DateTime.UtcNow.AddMinutes(2) < _tokenExpiresAtUtc)
                return _cachedToken;

            var client = _httpClientFactory.CreateClient("BilsoftApi");

            // VeritabaniAd boşsa önce GirisYapDonemGetir ile firmanın veritabanı/dönem bilgisini otomatik çek
            if (string.IsNullOrWhiteSpace(_options.VeritabaniAd))
            {
                var donemReq = new
                {
                    vergiNumarasi = _options.VergiNumarasi,
                    kullaniciAdi = _options.KullaniciAdi,
                    kullaniciSifre = _options.KullaniciSifre,
                    macAdresi = _options.MacAdresi
                };
                using var donemContent = new StringContent(JsonSerializer.Serialize(donemReq), Encoding.UTF8, "application/json");
                using var donemResp = await client.PostAsync($"{_options.BaseUrl}/api/Auth/GirisYapDonemGetir", donemContent, cancellationToken);
                var donemBody = await donemResp.Content.ReadAsStringAsync(cancellationToken);

                if (donemResp.IsSuccessStatusCode && !string.IsNullOrWhiteSpace(donemBody))
                {
                    TryExtractDonemInfo(donemBody);
                }
            }

            var loginReq = new
            {
                vergiNumarasi = _options.VergiNumarasi,
                kullaniciAdi = _options.KullaniciAdi,
                kullaniciSifre = _options.KullaniciSifre,
                veritabaniAd = _options.VeritabaniAd,
                donemYil = _options.DonemYil,
                subeAd = _options.SubeAd,
                apiKullaniciAdi = _options.ApiKullaniciAdi,
                apiKullaniciSifre = _options.ApiSifre,
                macAdresi = _options.MacAdresi
            };

            using var loginContent = new StringContent(JsonSerializer.Serialize(loginReq), Encoding.UTF8, "application/json");
            using var loginResp = await client.PostAsync($"{_options.BaseUrl}/api/Auth/GirisYap", loginContent, cancellationToken);
            var loginBody = await loginResp.Content.ReadAsStringAsync(cancellationToken);

            if (!loginResp.IsSuccessStatusCode)
            {
                _lastStatusMessage = ExtractBilsoftMessage(loginBody) ?? $"Bilsoft V4 giriş başarısız (HTTP {(int)loginResp.StatusCode})";
                _logger.LogWarning("Bilsoft V4 GirisYap failed: {Message}", _lastStatusMessage);
                return null;
            }

            var token = ExtractTokenFromLoginResponse(loginBody, out var expiresAtUtc);
            if (!string.IsNullOrWhiteSpace(token))
            {
                _cachedToken = token;
                _tokenExpiresAtUtc = expiresAtUtc ?? DateTime.UtcNow.AddHours(6);
                _isApiKeyVerified = true;
                _lastStatusMessage = $"Bilsoft V4 Canlı Bağlı ({_options.BaseUrl} • VKN: {_options.VergiNumarasi})";
                _logger.LogInformation("Authenticated with Bilsoft V4 successfully.");
                return _cachedToken;
            }

            _lastStatusMessage = ExtractBilsoftMessage(loginBody) ?? "Bilsoft V4 token yanıtı ayrıştırılamadı.";
            return null;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Bilsoft V4 authentication error.");
            _lastStatusMessage = $"Bilsoft V4 bağlantı hatası: {ex.Message}";
            return null;
        }
        finally
        {
            _authLock.Release();
        }
    }

    public async Task<List<BilsoftStockDto>> GetStocksAsync(CancellationToken cancellationToken = default)
    {
        var token = await TryEnsureTokenAsync(cancellationToken);
        if (!string.IsNullOrEmpty(token))
        {
            var liveStocks = await FetchLiveStocksFromBilsoftAsync(token, cancellationToken);
            if (liveStocks is not null)
                return liveStocks;
        }

        using var scope = _scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var rows = await db.BilsoftStocks
            .AsNoTracking()
            .OrderBy(s => s.Id)
            .ToListAsync(cancellationToken);

        return rows.Select(MapStockDto).ToList();
    }

    public async Task<List<BilsoftInvoiceDto>> GetInvoicesAsync(CancellationToken cancellationToken = default)
    {
        var token = await TryEnsureTokenAsync(cancellationToken);
        List<BilsoftInvoiceDto> invoices;

        if (!string.IsNullOrEmpty(token))
        {
            var liveInvoices = await FetchLiveInvoicesFromBilsoftAsync(token, cancellationToken);
            if (liveInvoices is not null)
            {
                invoices = liveInvoices;
            }
            else
            {
                invoices = await LoadLocalInvoicesAsync(cancellationToken);
            }
        }
        else
        {
            invoices = await LoadLocalInvoicesAsync(cancellationToken);
        }

        await EnrichInvoicesWithHasRatesAsync(invoices, cancellationToken);
        return invoices.OrderByDescending(i => i.FatTarih).ThenByDescending(i => i.Id).ToList();
    }

    /// <summary>
    /// Tek tıkla 6 kuyumcu stoğu + geçmiş tarihli alış/satış faturalarını oluşturur.
    /// Canlı Bilsoft V4 bağlıysa doğrudan /api/Stok/add ve /api/Fatura/Add uçlarına gönderir,
    /// aynı zamanda yerel ayna tabloya kaydeder.
    /// </summary>
    public async Task<SeedDemoResultDto> SeedDemoDataAsync(CancellationToken cancellationToken = default)
    {
        await _rateCacheService.EnsureLoadedAsync(cancellationToken);
        var hasRate = _rateCacheService.GetRateByCode("HAS");
        var liveHasSell = hasRate?.FinalSell > 0m ? hasRate.FinalSell : 6133.00m;
        var liveHasBuy = hasRate?.FinalBuy > 0m ? hasRate.FinalBuy : 6079.00m;

        var token = await TryEnsureTokenAsync(cancellationToken);
        bool liveConnected = !string.IsNullOrEmpty(token);

        var demoStocks = new List<BilsoftStockRecord>
        {
            new()
            {
                Kod = "KYM-22BLZ",
                Ad = "22 Ayar Adana Burma Bilezik (20 gr)",
                Grup = "Bilezik & 22 Ayar",
                AFiyat = Math.Round(liveHasBuy * 0.916m * 20m, 2),
                SFiyat = Math.Round(liveHasSell * 0.916m * 20m * 1.045m, 2),
                Birim = "ADET",
                KdvOran = "0",
                Barkod = "8690022000011",
                Milyem = 0.916m,
                GramAgirlik = 20m,
                Aciklama = "22 Ayar (0.916 milyem) 20 gr burma bilezik"
            },
            new()
            {
                Kod = "KYM-CEYREK",
                Ad = "Çeyrek Altın (Yeni Tarihli)",
                Grup = "Sarrafiye",
                AFiyat = Math.Round(liveHasBuy * 1.6065m, 2),
                SFiyat = Math.Round(liveHasSell * 1.665m, 2),
                Birim = "ADET",
                KdvOran = "0",
                Barkod = "8690022000028",
                Milyem = 0.916m,
                GramAgirlik = 1.75m,
                Aciklama = "Darphane yeni tarihli çeyrek ziynet"
            },
            new()
            {
                Kod = "KYM-14YZK",
                Ad = "14 Ayar İtalyan Tasarım Yüzük (4,5 gr)",
                Grup = "14 Ayar Takı",
                AFiyat = Math.Round(liveHasBuy * 0.585m * 4.5m * 1.08m, 2),
                SFiyat = Math.Round(liveHasSell * 0.585m * 4.5m * 1.24m, 2),
                Birim = "ADET",
                KdvOran = "20",
                Barkod = "8690014000035",
                Milyem = 0.585m,
                GramAgirlik = 4.5m,
                Aciklama = "14 Ayar (0.585 milyem) özel işçilikli yüzük"
            },
            new()
            {
                Kod = "KYM-24GR",
                Ad = "24 Ayar Külçe Gram Altın (1 gr)",
                Grup = "Has & Gram Altın",
                AFiyat = Math.Round(liveHasBuy * 0.995m, 2),
                SFiyat = Math.Round(liveHasSell * 1.010m, 2),
                Birim = "GR",
                KdvOran = "0",
                Barkod = "8690024000042",
                Milyem = 0.995m,
                GramAgirlik = 1m,
                Aciklama = "995/1000 sertifikalı 1 gram külçe altın"
            },
            new()
            {
                Kod = "KYM-18KLY",
                Ad = "18 Ayar Halat Zincir Kolye (12 gr)",
                Grup = "18 Ayar Takı",
                AFiyat = Math.Round(liveHasBuy * 0.750m * 12m * 1.06m, 2),
                SFiyat = Math.Round(liveHasSell * 0.750m * 12m * 1.18m, 2),
                Birim = "ADET",
                KdvOran = "20",
                Barkod = "8690018000059",
                Milyem = 0.750m,
                GramAgirlik = 12m,
                Aciklama = "18 Ayar (0.750 milyem) 12 gr kolye"
            },
            new()
            {
                Kod = "KYM-ATA",
                Ad = "Cumhuriyet (Ata) Altın",
                Grup = "Sarrafiye",
                AFiyat = Math.Round(liveHasBuy * 6.615m, 2),
                SFiyat = Math.Round(liveHasSell * 6.760m, 2),
                Birim = "ADET",
                KdvOran = "0",
                Barkod = "8690022000066",
                Milyem = 0.916m,
                GramAgirlik = 7.216m,
                Aciklama = "Darphane Ata Cumhuriyet altını"
            }
        };

        using var scope = _scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        int stocksCreated = 0;
        HashSet<string> existingCodes;
        if (liveConnected)
        {
            var liveStocks = await FetchLiveStocksFromBilsoftAsync(token!, cancellationToken) ?? new List<BilsoftStockDto>();
            existingCodes = liveStocks.Select(s => s.Kod).ToHashSet(StringComparer.OrdinalIgnoreCase);
        }
        else
        {
            existingCodes = (await db.BilsoftStocks.Select(s => s.Kod).ToListAsync(cancellationToken))
                .ToHashSet(StringComparer.OrdinalIgnoreCase);
        }

        var localStockCodes = (await db.BilsoftStocks.Select(s => s.Kod).ToListAsync(cancellationToken))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        foreach (var stock in demoStocks)
        {
            if (existingCodes.Contains(stock.Kod))
                continue;

            if (liveConnected)
            {
                var externalId = await PostStockToLiveBilsoftAsync(token!, stock, cancellationToken);
                stock.ExternalId = externalId;
                stock.SyncedToBilsoft = externalId.HasValue;
                if (externalId.HasValue) stocksCreated++;
            }
            else
            {
                stocksCreated++;
            }

            if (!localStockCodes.Contains(stock.Kod))
            {
                db.BilsoftStocks.Add(stock);
            }
        }

        // Geçmiş tarihli gerçekçi alış & satış faturaları (TL'de kâr görünürken kur artışıyla has sermaye farkını net gösterir)
        var now = DateTime.UtcNow;
        var hasHistory = await GetHasPriceHistoryAsync(db, cancellationToken);

        decimal LookupHasRate(DateTime dateUtc, decimal fallbackFactor)
        {
            if (hasHistory.Count > 0)
            {
                var nearest = hasHistory.MinBy(p => Math.Abs((p.RecordedAt - dateUtc).TotalMinutes));
                if (nearest is not null && nearest.FinalSell > 0m)
                    return nearest.FinalSell;
            }
            return Math.Round(liveHasSell * fallbackFactor, 2);
        }

        var d52 = now.AddDays(-52);
        var d44 = now.AddDays(-44);
        var d35 = now.AddDays(-35);
        var d14 = now.AddDays(-14);
        var d9  = now.AddDays(-9);
        var d5  = now.AddDays(-5);
        var d2  = now.AddDays(-2);
        var d1  = now.AddHours(-12);

        // Gerçekçi 2 aylık kur yükselişi (~%9-10 Has Altın artışı):
        // Alışlar daha düşük Has kurundan (130 gr Has ≈ 733.000 ₺),
        // Satışlar yüksek Has kurundan (127.6 gr Has ≈ 782.000 ₺)
        // -> Nominal TL'de ~+48.000 ₺ kâr görünürken, sermaye Has bazında -2,40 gr erir!
        var r52 = Math.Round(liveHasSell * 0.892m, 2);
        var r44 = Math.Round(liveHasSell * 0.905m, 2);
        var r35 = Math.Round(liveHasSell * 0.918m, 2);
        var r14 = LookupHasRate(d14, 0.972m);
        var r9  = LookupHasRate(d9,  0.980m);
        var r5  = LookupHasRate(d5,  0.988m);
        var r2  = LookupHasRate(d2,  0.996m);
        var r1  = liveHasSell;

        var demoInvoices = new List<BilsoftInvoiceRecord>
        {
            BuildSeedInvoice("ALS-2026-001", "ALIS",  "Kapalıçarşı Toptan Kuyumculuk A.Ş.", d52, Math.Round(r52 * 50.00m, 2), r52, "Havale / EFT", "50 gr Has karşılığı 22 ayar bilezik toptan alımı"),
            BuildSeedInvoice("ALS-2026-002", "ALIS",  "İstanbul Rafineri Kıymetli Madenler", d44, Math.Round(r44 * 45.00m, 2), r44, "Havale / EFT", "45 gr Has karşılığı çeyrek ve gram altın stok alımı"),
            BuildSeedInvoice("ALS-2026-003", "ALIS",  "Anadolu Ziynet Toptan Ticaret",       d35, Math.Round(r35 * 35.00m, 2), r35, "Havale / EFT", "35 gr Has karşılığı 14 ve 18 ayar takı grubu alımı"),
            BuildSeedInvoice("STS-2026-001", "SATIS", "Mehmet Yılmaz (Düğün Seti)",          d14, Math.Round(r14 * 34.20m, 2), r14, "Nakit",        "2 adet 22 ayar burma bilezik + 4 adet çeyrek satış"),
            BuildSeedInvoice("STS-2026-002", "SATIS", "Ayşe Demir",                          d9,  Math.Round(r9  * 28.50m, 2), r9,  "Kredi Kartı",  "18 ayar halat kolye + 14 ayar yüzük + 3 çeyrek (POS)"),
            BuildSeedInvoice("STS-2026-003", "SATIS", "Kaya Ailesi Perakende Satış",         d5,  Math.Round(r5  * 36.10m, 2), r5,  "Havale / EFT", "5 adet Cumhuriyet (Ata) altın + 22 ayar bilezik"),
            BuildSeedInvoice("STS-2026-004", "SATIS", "Zeynep Arslan",                       d2,  Math.Round(r2  * 18.80m, 2), r2,  "Nakit",        "22 ayar burma bilezik (20 gr) peşin satış"),
            BuildSeedInvoice("STS-2026-005", "SATIS", "Hakan Çelik",                         d1,  Math.Round(r1  * 10.00m, 2), r1,  "Kredi Kartı",  "10 adet 24 ayar 1 gr külçe altın satışı")
        };

        int invoicesCreated = 0;
        var seedErrors = new List<string>();
        HashSet<string> existingEvrakNos;
        LiveBilsoftContext? liveCtx = null;

        if (liveConnected)
        {
            liveCtx = await ResolveLiveBilsoftContextAsync(token!, cancellationToken);
            var liveInvs = await FetchLiveInvoicesFromBilsoftAsync(token!, cancellationToken) ?? new List<BilsoftInvoiceDto>();
            existingEvrakNos = liveInvs.Select(i => i.EvrakNo).ToHashSet(StringComparer.OrdinalIgnoreCase);
        }
        else
        {
            existingEvrakNos = (await db.BilsoftInvoices.Select(i => i.EvrakNo).ToListAsync(cancellationToken))
                .ToHashSet(StringComparer.OrdinalIgnoreCase);
        }

        var localEvrakNos = (await db.BilsoftInvoices.Select(i => i.EvrakNo).ToListAsync(cancellationToken))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        var stockCodeByEvrak = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["ALS-2026-001"] = "KYM-22BLZ",
            ["ALS-2026-002"] = "KYM-CEYREK",
            ["ALS-2026-003"] = "KYM-14YZK",
            ["STS-2026-001"] = "KYM-22BLZ",
            ["STS-2026-002"] = "KYM-18KLY",
            ["STS-2026-003"] = "KYM-ATA",
            ["STS-2026-004"] = "KYM-22BLZ",
            ["STS-2026-005"] = "KYM-24GR"
        };

        foreach (var inv in demoInvoices)
        {
            if (existingEvrakNos.Contains(inv.EvrakNo))
                continue;

            if (liveConnected)
            {
                stockCodeByEvrak.TryGetValue(inv.EvrakNo, out var stockCode);
                var (externalId, liveErr) = await PostInvoiceToLiveBilsoftAsync(
                    token!, inv, liveCtx!, stockCode, 1m, cancellationToken);

                if (externalId.HasValue)
                {
                    inv.ExternalId = externalId;
                    inv.SyncedToBilsoft = true;
                    invoicesCreated++;
                }
                else
                {
                    seedErrors.Add($"{inv.EvrakNo}: {liveErr ?? "Bilsoft V4 fatura kaydı başarısız."}");
                    continue;
                }
            }
            else
            {
                invoicesCreated++;
            }

            if (!localEvrakNos.Contains(inv.EvrakNo))
            {
                db.BilsoftInvoices.Add(inv);
            }
        }

        await db.SaveChangesAsync(cancellationToken);

        return new SeedDemoResultDto
        {
            Success = seedErrors.Count == 0,
            SyncedToLiveBilsoft = liveConnected && seedErrors.Count == 0,
            StocksCreated = stocksCreated,
            InvoicesCreated = invoicesCreated,
            Errors = seedErrors,
            Message = liveConnected
                ? (seedErrors.Count == 0
                    ? $"{stocksCreated} stok ve {invoicesCreated} örnek kuyumcu faturası doğrudan canlı Bilsoft V4 hesabına (Cari/Stok/Depo/Kasa eşleşmeli) işlendi."
                    : $"{stocksCreated} stok, {invoicesCreated} fatura canlı Bilsoft V4'e işlendi; {seedErrors.Count} fatura hata döndürdü: {seedErrors[0]}")
                : $"{stocksCreated} örnek kuyumcu stoğu ve {invoicesCreated} geçmiş tarihli alış/satış faturası yerel Bilsoft ayna deposuna yüklendi."
        };
    }

    /// <summary>
    /// FARK MODÜLÜ 1: Has Altın Bazlı Gerçek Kâr / Zarar Analizi.
    /// Her faturayı işlem tarihindeki Has Altın kuruna bölerek nominal TL kârı ile gerçek Has sermaye değişimini kıyaslar.
    /// </summary>
    public async Task<HasProfitLossAnalysisDto> GetHasProfitLossAnalysisAsync(CancellationToken cancellationToken = default)
    {
        await _rateCacheService.EnsureLoadedAsync(cancellationToken);
        var status = await GetStatusAsync(cancellationToken);
        var invoices = await GetInvoicesAsync(cancellationToken);

        var liveHas = _rateCacheService.GetRateByCode("HAS");
        var currentHasSell = liveHas?.FinalSell > 0m ? liveHas.FinalSell : 6133.00m;
        var currentHasBuy = liveHas?.FinalBuy > 0m ? liveHas.FinalBuy : 6079.00m;

        var purchases = invoices.Where(i => i.FaturaTuru.Equals("ALIS", StringComparison.OrdinalIgnoreCase)).ToList();
        var sales = invoices.Where(i => !i.FaturaTuru.Equals("ALIS", StringComparison.OrdinalIgnoreCase)).ToList();

        var totalPurchaseTl = purchases.Sum(i => i.GToplam);
        var totalSalesTl = sales.Sum(i => i.GToplam);
        var netTlProfit = Math.Round(totalSalesTl - totalPurchaseTl, 2);

        var totalPurchaseHas = Math.Round(purchases.Sum(i => i.HasEquivalentGrams), 3);
        var totalSalesHas = Math.Round(sales.Sum(i => i.HasEquivalentGrams), 3);
        var netHasGrams = Math.Round(totalSalesHas - totalPurchaseHas, 3);

        var netHasValueTodayTl = Math.Round(netHasGrams * currentHasSell, 2);
        var nominalVsRealGapTl = Math.Round(netTlProfit - netHasValueTodayTl, 2);
        var isEroding = netHasGrams < 0m;

        var trCulture = CultureInfo.GetCultureInfo("tr-TR");
        string headline;
        string detail;

        if (invoices.Count == 0)
        {
            headline = "Henüz analiz edilecek alış/satış faturası bulunmuyor.";
            detail = "Bilsoft hesabınız boşsa yukarıdaki 'Demo Verisi Yükle' butonuyla örnek kuyumcu stok ve faturalarını tek tıkla oluşturabilirsiniz.";
        }
        else if (netTlProfit > 0m && netHasGrams < 0m)
        {
            headline = $"TL'de +{netTlProfit.ToString("N0", trCulture)} ₺ kârdasınız ama kur artışı nedeniyle sermayeniz has bazında {netHasGrams.ToString("N2", trCulture)} gr eridi!";
            detail = $"Nominal TL bilançosu kâr gösterse de, sattığınız altını bugünkü Has Altın kuru ({currentHasSell.ToString("N2", trCulture)} ₺/gr) ile yerine koymak için {Math.Abs(netHasValueTodayTl).ToString("N0", trCulture)} ₺ ek sermaye gerekiyor.";
        }
        else if (netHasGrams >= 0m)
        {
            headline = $"Gerçek sermayeniz has altın bazında +{netHasGrams.ToString("N2", trCulture)} gr büyüdü (TL Kârı: {(netTlProfit >= 0 ? "+" : "")}{netTlProfit.ToString("N0", trCulture)} ₺).";
            detail = $"Alış ve satış faturalarınızın işlem tarihlerindeki Has Altın karşılıklarına göre bugünkü güncel değerle +{netHasValueTodayTl.ToString("N0", trCulture)} ₺ reel altın sermaye artışı sağladınız.";
        }
        else
        {
            headline = $"Hem TL ({netTlProfit.ToString("N0", trCulture)} ₺) hem Has Altın ({netHasGrams.ToString("N2", trCulture)} gr) bazında açık görünüyor.";
            detail = "Stok alım tutarlarınız mevcut satış faturalarınızın üzerinde; kalan fiziksel stoklar satıldıkça has dengesi pozitife dönecektir.";
        }

        return new HasProfitLossAnalysisDto
        {
            Connection = status,
            CurrentHasSellRate = currentHasSell,
            CurrentHasBuyRate = currentHasBuy,
            PurchaseCount = purchases.Count,
            SalesCount = sales.Count,
            TotalPurchaseTl = Math.Round(totalPurchaseTl, 2),
            TotalSalesTl = Math.Round(totalSalesTl, 2),
            NetTlProfit = netTlProfit,
            TotalPurchaseHasGrams = totalPurchaseHas,
            TotalSalesHasGrams = totalSalesHas,
            NetHasGrams = netHasGrams,
            NetHasValueTodayTl = netHasValueTodayTl,
            NominalVsRealGapTl = nominalVsRealGapTl,
            IsCapitalEroding = isEroding,
            HeadlineMessage = headline,
            DetailMessage = detail,
            Invoices = invoices
        };
    }

    private static readonly Dictionary<string, decimal> MintHasGramsByCode = new(StringComparer.OrdinalIgnoreCase)
    {
        ["CEYREK_YENI"] = 1.603m, // 1.75 gr × 0.916
        ["CEYREK_ESKI"] = 1.603m,
        ["YARIM_YENI"] = 3.206m,  // 3.50 gr × 0.916
        ["YARIM_ESKI"] = 3.206m,
        ["TAM_YENI"] = 6.412m,    // 7.00 gr × 0.916
        ["TAM_ESKI"] = 6.412m,
        ["CUMHURIYET"] = 6.610m,  // 7.216 gr × 0.916
        ["RESAT"] = 6.610m,
        ["GREMSE"] = 16.030m,     // 17.50 gr × 0.916
        ["GRAM_ALTIN"] = 0.995m   // 1.00 gr × 0.995
    };

    /// <summary>
    /// FARK MODÜLÜ 2: Tezgah pazarlığı için Has Altın + tüm Sarrafiye ve Gram kurlarını 60 saniye boyunca kilitler.
    /// </summary>
    public async Task<PosRateLockDto> CreatePosRateLockAsync(CancellationToken cancellationToken = default)
    {
        await _rateCacheService.EnsureLoadedAsync(cancellationToken);

        var allRates = _rateCacheService.GetAllRates();
        var lockedItems = new Dictionary<string, PosLockedItemRateDto>(StringComparer.OrdinalIgnoreCase);

        foreach (var r in allRates)
        {
            lockedItems[r.Code] = new PosLockedItemRateDto
            {
                Code = r.Code,
                Name = r.Name,
                Buy = r.FinalBuy,
                Sell = r.FinalSell,
                DecimalPlaces = r.DecimalPlaces
            };
        }

        var has = _rateCacheService.GetRateByCode("HAS");
        var gram = _rateCacheService.GetRateByCode("GRAM_ALTIN");
        var ayar22 = _rateCacheService.GetRateByCode("AYAR_22");
        var ceyrek = _rateCacheService.GetRateByCode("CEYREK_YENI");

        var now = DateTime.UtcNow;
        var lockDto = new PosRateLockDto
        {
            LockId = Guid.NewGuid().ToString("N")[..12].ToUpperInvariant(),
            LockedAtUtc = now,
            ExpiresAtUtc = now.AddSeconds(60),
            DurationSeconds = 60,
            HasBuy = has?.FinalBuy ?? 6079m,
            HasSell = has?.FinalSell ?? 6133m,
            GramBuy = gram?.FinalBuy ?? 6061m,
            GramSell = gram?.FinalSell ?? 6192m,
            Ayar22Buy = ayar22?.FinalBuy ?? 5539m,
            Ayar22Sell = ayar22?.FinalSell ?? 5975m,
            CeyrekBuy = ceyrek?.FinalBuy ?? 9875m,
            CeyrekSell = ceyrek?.FinalSell ?? 10200m,
            LockedItems = lockedItems
        };

        _memoryCache.Set($"{PosLockCachePrefix}{lockDto.LockId}", lockDto, TimeSpan.FromSeconds(75));
        return lockDto;
    }

    /// <summary>
    /// FARK MODÜLÜ 2: 60 sn kur kilitli tezgah işlemi (Satis / SadeceBozum / Takas).
    /// - Satis: yalnızca SATIŞ (TZG-...) faturası
    /// - SadeceBozum: yalnızca ALIŞ / BOZUM (BZM-...) faturası (satış tutarı 0)
    /// - Takas: satılan ürün için SATIŞ (TZG-...) + alınan bozumlar için ayrı ALIŞ (BZM-...) faturası
    /// </summary>
    public async Task<PosCheckoutResponseDto> ExecutePosCheckoutAsync(
        PosCheckoutRequest request,
        CancellationToken cancellationToken = default)
    {
        await _rateCacheService.EnsureLoadedAsync(cancellationToken);

        // İşlem tipini normalize et (Satis | SadeceBozum | Takas)
        var rawTx = (request.TransactionType ?? string.Empty).Trim().ToUpperInvariant();
        string transactionType;
        if (rawTx is "SADECEBOZUM" or "SADECE_BOZUM" or "BOZUM" or "ALIS")
        {
            transactionType = "SadeceBozum";
        }
        else if (rawTx == "TAKAS")
        {
            transactionType = "Takas";
        }
        else if (rawTx == "SATIS")
        {
            transactionType = "Satis";
        }
        else
        {
            var hasAnyScrap = (request.ScrapLines ?? new List<PosScrapGoldLineDto>())
                .Any(l => string.Equals(l.ScrapMode, "SARRAFIYE", StringComparison.OrdinalIgnoreCase)
                    ? l.Quantity > 0m
                    : l.Grams > 0m);
            transactionType = hasAnyScrap ? "Takas" : "Satis";
        }

        var isSadeceBozum = transactionType == "SadeceBozum";
        var isTakas = transactionType == "Takas";
        var customerName = string.IsNullOrWhiteSpace(request.CustomerName)
            ? "Perakende Müşteri"
            : request.CustomerName.Trim();

        PosRateLockDto? activeLock = null;
        decimal hasBuy;
        decimal hasSell;

        if (!string.IsNullOrWhiteSpace(request.LockId) &&
            _memoryCache.TryGetValue<PosRateLockDto>($"{PosLockCachePrefix}{request.LockId.Trim().ToUpperInvariant()}", out var locked) &&
            locked is not null)
        {
            if (DateTime.UtcNow > locked.ExpiresAtUtc.AddSeconds(3))
            {
                return new PosCheckoutResponseDto
                {
                    Success = false,
                    BlockedByLossGuard = false,
                    TransactionType = transactionType,
                    Message = "60 saniyelik kur kilidinin süresi doldu! Lütfen yeni kur kilidi alıp tekrar deneyin."
                };
            }

            activeLock = locked;
            hasBuy = locked.HasBuy;
            hasSell = locked.HasSell;
        }
        else
        {
            var liveHas = _rateCacheService.GetRateByCode("HAS");
            hasBuy = liveHas?.FinalBuy ?? 6079m;
            hasSell = liveHas?.FinalSell ?? 6133m;
        }

        (decimal Buy, decimal Sell) ResolveItemRate(string? code)
        {
            if (!string.IsNullOrWhiteSpace(code))
            {
                if (activeLock?.LockedItems is not null &&
                    activeLock.LockedItems.TryGetValue(code, out var lockedRate))
                {
                    return (lockedRate.Buy, lockedRate.Sell);
                }

                var live = _rateCacheService.GetRateByCode(code);
                if (live is not null)
                {
                    return (live.FinalBuy, live.FinalSell);
                }
            }

            return (hasBuy, hasSell);
        }

        // 1. Müşteriden alınan hurda / sarrafiye bozum kalemlerini hesapla (SadeceBozum ve Takas modlarında)
        decimal scrapPureHasGrams = 0m;
        decimal scrapDeductionTl = 0m;
        decimal bozumTotalQuantity = 0m;
        string? preferredBozumStockCode = null;
        var scrapBozumDescParts = new List<string>();

        if (isSadeceBozum || isTakas)
        {
            foreach (var line in request.ScrapLines ?? new List<PosScrapGoldLineDto>())
            {
                var isScrapSarrafiye = string.Equals(line.ScrapMode, "SARRAFIYE", StringComparison.OrdinalIgnoreCase);
                if (isScrapSarrafiye)
                {
                    if (line.Quantity <= 0m || string.IsNullOrWhiteSpace(line.RateCode)) continue;
                    var code = line.RateCode.Trim().ToUpperInvariant();
                    var (unitVitrinBuy, _) = ResolveItemRate(code);
                    var unitHas = MintHasGramsByCode.TryGetValue(code, out var stdHas) ? stdHas : 1.603m;

                    var lineHas = Math.Round(line.Quantity * unitHas, 4);
                    var lineTl = Math.Round(line.Quantity * unitVitrinBuy, 2);
                    scrapPureHasGrams += lineHas;
                    scrapDeductionTl += lineTl;
                    bozumTotalQuantity += line.Quantity;
                    preferredBozumStockCode ??= InferBozumStockCode(code);
                    scrapBozumDescParts.Add($"{line.Quantity:0.##} Adet {line.Label} ({lineTl:N2} ₺ • {lineHas:N3} gr Has)");
                }
                else
                {
                    if (line.Grams <= 0m || line.Milyem <= 0m) continue;
                    var lineHas = Math.Round(line.Grams * line.Milyem, 4);
                    var lineTl = Math.Round(lineHas * hasBuy, 2);
                    scrapPureHasGrams += lineHas;
                    scrapDeductionTl += lineTl;
                    bozumTotalQuantity += line.Grams;
                    preferredBozumStockCode ??= "KYM-22BLZ";
                    scrapBozumDescParts.Add($"{line.Grams:N2} gr {line.Label} ({line.Milyem:0.000} • {lineTl:N2} ₺ • {lineHas:N3} gr Has)");
                }
            }
        }

        scrapPureHasGrams = Math.Round(scrapPureHasGrams, 4);
        scrapDeductionTl = Math.Round(scrapDeductionTl, 2);
        var trNow = DateTime.UtcNow.AddHours(3);

        // ================= MOD 2: SADECE BOZUM (MÜŞTERİDEN ALIŞ) =================
        if (isSadeceBozum)
        {
            if (scrapDeductionTl <= 0m || scrapPureHasGrams <= 0m)
            {
                return new PosCheckoutResponseDto
                {
                    Success = false,
                    BlockedByLossGuard = false,
                    TransactionType = transactionType,
                    Message = "Sadece Bozum işlemi için en az bir geçerli hurda veya sarrafiye bozum kalemi girilmelidir."
                };
            }

            var bozumPaymentLabel = string.Equals(request.PaymentMethod, "HAVALE", StringComparison.OrdinalIgnoreCase)
                ? "Havale / EFT"
                : "Nakit";
            var bozumEvrakNo = $"BZM-{trNow:yyyyMMdd-HHmmss}";

            var bozumRecord = new BilsoftInvoiceRecord
            {
                EvrakNo = bozumEvrakNo,
                FaturaTuru = "ALIS",
                Unvan = customerName,
                FatTarih = DateTime.UtcNow,
                Toplam = scrapDeductionTl,
                Kdv = 0m,
                GToplam = scrapDeductionTl,
                Maliyet = scrapDeductionTl,
                OdemeSekli = bozumPaymentLabel,
                ParaBirimi = "TL",
                Aciklama = $"BOZUM (Müşteriden Alış): {string.Join(" + ", scrapBozumDescParts)} | Kasaya Giren Has: {scrapPureHasGrams:N3} gr • Has Alış: {hasBuy:N2} ₺",
                HasRateAtDate = hasBuy
            };

            var bozumToken = await TryEnsureTokenAsync(cancellationToken);
            bool bozumSyncedLive = false;
            if (!string.IsNullOrEmpty(bozumToken))
            {
                var liveCtx = await ResolveLiveBilsoftContextAsync(bozumToken, cancellationToken);
                var (externalId, liveError) = await PostInvoiceToLiveBilsoftAsync(
                    bozumToken,
                    bozumRecord,
                    liveCtx,
                    preferredBozumStockCode ?? "KYM-22BLZ",
                    Math.Max(1m, bozumTotalQuantity),
                    cancellationToken);

                if (!externalId.HasValue)
                {
                    return new PosCheckoutResponseDto
                    {
                        Success = false,
                        BlockedByLossGuard = false,
                        TransactionType = transactionType,
                        SyncedToLiveBilsoft = false,
                        Message = $"Canlı Bilsoft V4 bozum (ALIŞ) kaydı reddedildi: {liveError ?? "Bilinmeyen API hatası"}",
                        UsedHasSellRate = hasSell,
                        UsedHasBuyRate = hasBuy,
                        ScrapTotalPureHasGrams = scrapPureHasGrams,
                        ScrapDeductionTl = scrapDeductionTl,
                        NetPayableToCustomerTl = scrapDeductionTl
                    };
                }

                bozumRecord.ExternalId = externalId;
                bozumRecord.SyncedToBilsoft = true;
                bozumSyncedLive = true;
            }

            using (var bozumScope = _scopeFactory.CreateScope())
            {
                var bozumDb = bozumScope.ServiceProvider.GetRequiredService<AppDbContext>();
                bozumDb.BilsoftInvoices.Add(bozumRecord);
                await bozumDb.SaveChangesAsync(cancellationToken);
            }

            var bozumDto = MapInvoiceDto(bozumRecord);
            bozumDto.IsBozum = true;
            bozumDto.HasRateAtDate = hasBuy;
            bozumDto.HasEquivalentGrams = hasBuy > 0m ? Math.Round(bozumDto.GToplam / hasBuy, 3) : Math.Round(scrapPureHasGrams, 3);
            bozumDto.SignedTl = -bozumDto.GToplam;
            bozumDto.SignedHasGrams = -bozumDto.HasEquivalentGrams;

            return new PosCheckoutResponseDto
            {
                Success = true,
                BlockedByLossGuard = false,
                TransactionType = transactionType,
                Message = bozumSyncedLive
                    ? $"Bozum (Müşteriden Alış) onaylandı ve {bozumEvrakNo} evrak numarasıyla canlı Bilsoft V4 hesabına ALIŞ faturası olarak işlendi."
                    : $"Bozum (Müşteriden Alış) onaylandı ve {bozumEvrakNo} evrak numarasıyla Bilsoft ayna muhasebe defterine ALIŞ faturası olarak işlendi.",
                EvrakNo = bozumEvrakNo,
                BozumEvrakNo = bozumEvrakNo,
                SyncedToLiveBilsoft = bozumSyncedLive,
                UsedHasSellRate = hasSell,
                UsedHasBuyRate = hasBuy,
                PureGoldGramsSold = 0m,
                ProductGoldCostTl = 0m,
                MinimumAllowedSaleTl = 0m,
                GrossSalePriceTl = 0m,
                ScrapTotalPureHasGrams = scrapPureHasGrams,
                ScrapDeductionTl = scrapDeductionTl,
                PosCommissionTl = 0m,
                NetCollectibleTl = 0m,
                NetPayableToCustomerTl = scrapDeductionTl,
                NetProfitTl = 0m,
                NetProfitHasGrams = 0m,
                CreatedInvoice = bozumDto,
                CreatedBozumInvoice = bozumDto
            };
        }

        // ================= MOD 1 (SATIŞ) VE MOD 3 (TAKAS: SATIŞ + BOZUM) =================
        if (isTakas && (scrapDeductionTl <= 0m || scrapPureHasGrams <= 0m))
        {
            return new PosCheckoutResponseDto
            {
                Success = false,
                BlockedByLossGuard = false,
                TransactionType = transactionType,
                Message = "Takas (Satış + Bozum) modu için en az bir hurda veya sarrafiye bozum satırı girilmelidir. Bozum yoksa Satış modunu kullanın."
            };
        }

        var isSarrafiyeMode = string.Equals(request.SaleMode, "SARRAFIYE", StringComparison.OrdinalIgnoreCase);
        var productName = string.IsNullOrWhiteSpace(request.ProductName)
            ? (isSarrafiyeMode ? "Sarrafiye Altın" : "Kuyumcu Satış Ürünü")
            : request.ProductName.Trim();

        decimal pureGoldSold;
        decimal productGoldCostTl;
        decimal calculatedGross;
        decimal invoiceQuantity;
        string itemDetailText;

        if (isSarrafiyeMode)
        {
            var qty = request.Quantity > 0m ? request.Quantity : 0m;
            if (qty <= 0m)
            {
                return new PosCheckoutResponseDto
                {
                    Success = false,
                    TransactionType = transactionType,
                    Message = "Sarrafiye satışı için geçerli bir adet girilmelidir."
                };
            }

            var rateCode = string.IsNullOrWhiteSpace(request.RateCode) ? "CEYREK_YENI" : request.RateCode.Trim().ToUpperInvariant();
            var (_, unitVitrinSell) = ResolveItemRate(rateCode);
            var mintHasPerUnit = MintHasGramsByCode.TryGetValue(rateCode, out var stdHas)
                ? stdHas
                : Math.Round((request.Grams > 0m ? request.Grams : 1.75m) * (request.PurityMilyem > 0m ? request.PurityMilyem : 0.916m), 4);

            pureGoldSold = Math.Round(qty * mintHasPerUnit, 4);
            productGoldCostTl = Math.Round(pureGoldSold * hasSell, 2);
            calculatedGross = Math.Max(0m, Math.Round((qty * unitVitrinSell) - request.DiscountTl, 2));
            invoiceQuantity = qty;
            itemDetailText = $"{productName} ({qty:0.##} Adet × {unitVitrinSell:N2} ₺ • {pureGoldSold:N3} gr Has)";
        }
        else
        {
            var gr = request.Grams > 0m ? request.Grams : 0m;
            var milyem = request.PurityMilyem > 0m ? request.PurityMilyem : 0.916m;
            if (gr <= 0m)
            {
                return new PosCheckoutResponseDto
                {
                    Success = false,
                    TransactionType = transactionType,
                    Message = "Terazili takı satışı için geçerli bir gramaj girilmelidir."
                };
            }

            pureGoldSold = Math.Round(gr * milyem, 4);
            productGoldCostTl = Math.Round(pureGoldSold * hasSell, 2);
            calculatedGross = Math.Max(0m, Math.Round(productGoldCostTl + request.LaborFeeTl - request.DiscountTl, 2));
            invoiceQuantity = gr;
            itemDetailText = $"{productName} ({gr:N2} gr • {milyem:0.000} milyem • İşçilik: {request.LaborFeeTl:N2} ₺)";
        }

        var grossSalePriceTl = request.OverrideSalePriceTl.HasValue && request.OverrideSalePriceTl.Value > 0m
            ? Math.Round(request.OverrideSalePriceTl.Value, 2)
            : calculatedGross;

        // 2. Ödeme tipi, Takas farkı (Tahsil edilecek / Müşteriye ödenecek) ve POS komisyonu
        var rawNetDiff = Math.Round(grossSalePriceTl - scrapDeductionTl, 2);
        var netCollectibleTl = rawNetDiff > 0m ? rawNetDiff : 0m;
        var netPayableToCustomerTl = rawNetDiff < 0m ? Math.Abs(rawNetDiff) : 0m;

        var posCommissionRate = netCollectibleTl > 0m &&
                                request.PaymentMethod.StartsWith("KART", StringComparison.OrdinalIgnoreCase)
            ? request.PosCommissionPercent
            : 0m;
        var posCommissionTl = Math.Round(netCollectibleTl * (posCommissionRate / 100m), 2);

        var effectiveNetRevenueTl = grossSalePriceTl - posCommissionTl;
        var minimumAllowedSaleTl = Math.Round(productGoldCostTl * (1m + request.MinMarginPercent / 100m), 2);
        var netProfitTl = Math.Round(effectiveNetRevenueTl - productGoldCostTl, 2);
        var netProfitHasGrams = hasSell > 0m ? Math.Round(netProfitTl / hasSell, 3) : 0m;

        // 3. ZARARINA SATIŞ ENGELİ
        if (effectiveNetRevenueTl < minimumAllowedSaleTl)
        {
            var shortage = Math.Round(minimumAllowedSaleTl - effectiveNetRevenueTl, 2);
            return new PosCheckoutResponseDto
            {
                Success = false,
                BlockedByLossGuard = true,
                TransactionType = transactionType,
                Message = $"ZARARINA SATIŞ ENGELİ: POS komisyonu düşüldükten sonraki net satış ({effectiveNetRevenueTl:N2} ₺), minimum %{request.MinMarginPercent:N1} marjlı taban fiyatın ({minimumAllowedSaleTl:N2} ₺) {shortage:N2} ₺ altında kalıyor!",
                UsedHasSellRate = hasSell,
                UsedHasBuyRate = hasBuy,
                PureGoldGramsSold = pureGoldSold,
                ProductGoldCostTl = productGoldCostTl,
                MinimumAllowedSaleTl = minimumAllowedSaleTl,
                GrossSalePriceTl = grossSalePriceTl,
                ScrapTotalPureHasGrams = scrapPureHasGrams,
                ScrapDeductionTl = scrapDeductionTl,
                PosCommissionTl = posCommissionTl,
                NetCollectibleTl = netCollectibleTl,
                NetPayableToCustomerTl = netPayableToCustomerTl,
                NetProfitTl = netProfitTl,
                NetProfitHasGrams = netProfitHasGrams
            };
        }

        // 4. Satış faturası (TZG-...) ve Takas ise ayrı Bozum Alış faturası (BZM-...) oluştur
        var paymentLabel = request.PaymentMethod.ToUpperInvariant() switch
        {
            "HAVALE" => "Havale / EFT",
            "KART_TEK" when netCollectibleTl > 0m => $"Kredi Kartı Tek Çekim (%{posCommissionRate:0.##} POS)",
            "KART_TAKSIT" when netCollectibleTl > 0m => $"Kredi Kartı Taksitli (%{posCommissionRate:0.##} POS)",
            _ => "Nakit"
        };

        var saleEvrakNo = $"TZG-{trNow:yyyyMMdd-HHmmss}";
        string? takasBozumEvrakNo = isTakas ? $"BZM-{trNow:yyyyMMdd-HHmmss}" : null;

        var takasLinkNote = isTakas
            ? $" | Takas Bağlantılı Bozum: {takasBozumEvrakNo} (-{scrapDeductionTl:N2} ₺)"
            : string.Empty;

        var invoiceRecord = new BilsoftInvoiceRecord
        {
            EvrakNo = saleEvrakNo,
            FaturaTuru = "SATIS",
            Unvan = customerName,
            FatTarih = DateTime.UtcNow,
            Toplam = grossSalePriceTl,
            Kdv = 0m,
            GToplam = grossSalePriceTl,
            Maliyet = productGoldCostTl,
            OdemeSekli = paymentLabel,
            ParaBirimi = "TL",
            Aciklama = $"{itemDetailText}{takasLinkNote} | Kilitli Has: {hasSell:N2} ₺",
            HasRateAtDate = hasSell
        };

        BilsoftInvoiceRecord? takasBozumRecord = null;
        if (isTakas && takasBozumEvrakNo is not null)
        {
            var bozumPayMode = netPayableToCustomerTl > 0m
                ? (string.Equals(request.PaymentMethod, "HAVALE", StringComparison.OrdinalIgnoreCase) ? "Havale / EFT" : "Nakit")
                : "Takas Mahsup";

            takasBozumRecord = new BilsoftInvoiceRecord
            {
                EvrakNo = takasBozumEvrakNo,
                FaturaTuru = "ALIS",
                Unvan = customerName,
                FatTarih = DateTime.UtcNow,
                Toplam = scrapDeductionTl,
                Kdv = 0m,
                GToplam = scrapDeductionTl,
                Maliyet = scrapDeductionTl,
                OdemeSekli = bozumPayMode,
                ParaBirimi = "TL",
                Aciklama = $"BOZUM (Takas Alışı • {saleEvrakNo}): {string.Join(" + ", scrapBozumDescParts)} | Kasaya Giren Has: {scrapPureHasGrams:N3} gr • Has Alış: {hasBuy:N2} ₺",
                HasRateAtDate = hasBuy
            };
        }

        var token = await TryEnsureTokenAsync(cancellationToken);
        bool syncedLive = false;
        if (!string.IsNullOrEmpty(token))
        {
            var liveCtx = await ResolveLiveBilsoftContextAsync(token, cancellationToken);
            var (externalId, liveError) = await PostInvoiceToLiveBilsoftAsync(
                token,
                invoiceRecord,
                liveCtx,
                request.ProductCode,
                Math.Max(1m, invoiceQuantity),
                cancellationToken);

            if (!externalId.HasValue)
            {
                return new PosCheckoutResponseDto
                {
                    Success = false,
                    BlockedByLossGuard = false,
                    TransactionType = transactionType,
                    SyncedToLiveBilsoft = false,
                    Message = $"Canlı Bilsoft V4 satış faturası reddedildi: {liveError ?? "Bilinmeyen API hatası"}",
                    UsedHasSellRate = hasSell,
                    UsedHasBuyRate = hasBuy,
                    PureGoldGramsSold = pureGoldSold,
                    ProductGoldCostTl = productGoldCostTl,
                    MinimumAllowedSaleTl = minimumAllowedSaleTl,
                    GrossSalePriceTl = grossSalePriceTl,
                    ScrapTotalPureHasGrams = scrapPureHasGrams,
                    ScrapDeductionTl = scrapDeductionTl,
                    PosCommissionTl = posCommissionTl,
                    NetCollectibleTl = netCollectibleTl,
                    NetPayableToCustomerTl = netPayableToCustomerTl,
                    NetProfitTl = netProfitTl,
                    NetProfitHasGrams = netProfitHasGrams
                };
            }

            invoiceRecord.ExternalId = externalId;
            invoiceRecord.SyncedToBilsoft = true;

            if (takasBozumRecord is not null)
            {
                var (bozumExternalId, bozumErr) = await PostInvoiceToLiveBilsoftAsync(
                    token,
                    takasBozumRecord,
                    liveCtx,
                    preferredBozumStockCode ?? "KYM-22BLZ",
                    Math.Max(1m, bozumTotalQuantity),
                    cancellationToken);

                if (!bozumExternalId.HasValue)
                {
                    // Satış faturası Bilsoft'a geçti; yerel DB'ye de kaydet ve kullanıcıya bozum kaydı hatasını bildir
                    using var partialScope = _scopeFactory.CreateScope();
                    var partialDb = partialScope.ServiceProvider.GetRequiredService<AppDbContext>();
                    partialDb.BilsoftInvoices.Add(invoiceRecord);
                    await partialDb.SaveChangesAsync(cancellationToken);

                    return new PosCheckoutResponseDto
                    {
                        Success = false,
                        BlockedByLossGuard = false,
                        TransactionType = transactionType,
                        SyncedToLiveBilsoft = false,
                        EvrakNo = saleEvrakNo,
                        Message = $"Satış faturası ({saleEvrakNo}) Bilsoft'a işlendi ancak Takas Bozum (ALIŞ) kaydı reddedildi: {bozumErr ?? "Bilinmeyen API hatası"}",
                        UsedHasSellRate = hasSell,
                        UsedHasBuyRate = hasBuy,
                        PureGoldGramsSold = pureGoldSold,
                        ProductGoldCostTl = productGoldCostTl,
                        MinimumAllowedSaleTl = minimumAllowedSaleTl,
                        GrossSalePriceTl = grossSalePriceTl,
                        ScrapTotalPureHasGrams = scrapPureHasGrams,
                        ScrapDeductionTl = scrapDeductionTl,
                        PosCommissionTl = posCommissionTl,
                        NetCollectibleTl = netCollectibleTl,
                        NetPayableToCustomerTl = netPayableToCustomerTl,
                        NetProfitTl = netProfitTl,
                        NetProfitHasGrams = netProfitHasGrams
                    };
                }

                takasBozumRecord.ExternalId = bozumExternalId;
                takasBozumRecord.SyncedToBilsoft = true;
            }

            syncedLive = true;
        }

        using var scope = _scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        db.BilsoftInvoices.Add(invoiceRecord);
        if (takasBozumRecord is not null)
        {
            db.BilsoftInvoices.Add(takasBozumRecord);
        }
        await db.SaveChangesAsync(cancellationToken);

        var createdDto = MapInvoiceDto(invoiceRecord);
        createdDto.IsBozum = false;
        createdDto.HasRateAtDate = hasSell;
        createdDto.HasEquivalentGrams = hasSell > 0m ? Math.Round(createdDto.GToplam / hasSell, 3) : 0m;
        createdDto.SignedTl = createdDto.GToplam;
        createdDto.SignedHasGrams = createdDto.HasEquivalentGrams;

        BilsoftInvoiceDto? createdBozumDto = null;
        if (takasBozumRecord is not null)
        {
            createdBozumDto = MapInvoiceDto(takasBozumRecord);
            createdBozumDto.IsBozum = true;
            createdBozumDto.HasRateAtDate = hasBuy;
            createdBozumDto.HasEquivalentGrams = hasBuy > 0m ? Math.Round(createdBozumDto.GToplam / hasBuy, 3) : Math.Round(scrapPureHasGrams, 3);
            createdBozumDto.SignedTl = -createdBozumDto.GToplam;
            createdBozumDto.SignedHasGrams = -createdBozumDto.HasEquivalentGrams;
        }

        string successMessage;
        if (isTakas)
        {
            successMessage = syncedLive
                ? $"Takas onaylandı! Satış ({saleEvrakNo}) ve Bozum Alış ({takasBozumEvrakNo}) ayrı faturalar olarak canlı Bilsoft V4 hesabına işlendi."
                : $"Takas onaylandı! Satış ({saleEvrakNo}) ve Bozum Alış ({takasBozumEvrakNo}) ayrı faturalar olarak Bilsoft ayna defterine işlendi.";
        }
        else
        {
            successMessage = syncedLive
                ? $"Satış onaylandı ve {saleEvrakNo} evrak numarasıyla canlı Bilsoft V4 hesabına işlendi."
                : $"Satış onaylandı ve {saleEvrakNo} evrak numarasıyla Bilsoft ayna muhasebe defterine işlendi.";
        }

        return new PosCheckoutResponseDto
        {
            Success = true,
            BlockedByLossGuard = false,
            TransactionType = transactionType,
            Message = successMessage,
            EvrakNo = saleEvrakNo,
            BozumEvrakNo = takasBozumEvrakNo,
            SyncedToLiveBilsoft = syncedLive,
            UsedHasSellRate = hasSell,
            UsedHasBuyRate = hasBuy,
            PureGoldGramsSold = pureGoldSold,
            ProductGoldCostTl = productGoldCostTl,
            MinimumAllowedSaleTl = minimumAllowedSaleTl,
            GrossSalePriceTl = grossSalePriceTl,
            ScrapTotalPureHasGrams = scrapPureHasGrams,
            ScrapDeductionTl = scrapDeductionTl,
            PosCommissionTl = posCommissionTl,
            NetCollectibleTl = netCollectibleTl,
            NetPayableToCustomerTl = netPayableToCustomerTl,
            NetProfitTl = netProfitTl,
            NetProfitHasGrams = netProfitHasGrams,
            CreatedInvoice = createdDto,
            CreatedBozumInvoice = createdBozumDto
        };
    }

    private static string InferBozumStockCode(string rateCode) => rateCode.ToUpperInvariant() switch
    {
        "CEYREK_ESKI" or "CEYREK_YENI" => "KYM-CEYREK",
        "CUMHURIYET" or "RESAT" => "KYM-ATA",
        "GRAM_ALTIN" => "KYM-24GR",
        _ => "KYM-22BLZ"
    };

    private static bool IsBozumRecord(string? evrakNo, string? faturaTuru, string? aciklama)
    {
        if (!string.IsNullOrWhiteSpace(evrakNo) &&
            evrakNo.Trim().StartsWith("BZM-", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        return string.Equals(faturaTuru, "ALIS", StringComparison.OrdinalIgnoreCase) &&
               !string.IsNullOrWhiteSpace(aciklama) &&
               aciklama.Contains("BOZUM", StringComparison.OrdinalIgnoreCase);
    }

    // ==================== BILSOFT V4 LIVE HTTP HELPERS ====================

    private async Task<List<BilsoftStockDto>?> FetchLiveStocksFromBilsoftAsync(string token, CancellationToken cancellationToken)
    {
        try
        {
            var client = CreateAuthorizedClient(token);
            using var content = new StringContent("{}", Encoding.UTF8, "application/json");
            using var resp = await client.PostAsync($"{_options.BaseUrl}/api/Stok/getall", content, cancellationToken);
            if (!resp.IsSuccessStatusCode) return null;

            var body = await resp.Content.ReadAsStringAsync(cancellationToken);
            using var doc = JsonDocument.Parse(body);
            if (!TryGetDataArray(doc.RootElement, out var arr)) return null;

            var list = new List<BilsoftStockDto>();
            foreach (var el in arr.EnumerateArray())
            {
                list.Add(new BilsoftStockDto
                {
                    Id = ReadInt(el, "id"),
                    Kod = ReadString(el, "kod"),
                    Ad = ReadString(el, "ad"),
                    Grup = ReadString(el, "grup", "Kuyumculuk"),
                    AFiyat = ReadDecimal(el, "aFiyat"),
                    SFiyat = ReadDecimal(el, "sFiyat"),
                    Birim = ReadString(el, "birim", "ADET"),
                    KdvOran = ReadString(el, "kdvOran", "0"),
                    Barkod = ReadString(el, "barkod"),
                    Aciklama = ReadString(el, "aciklama"),
                    Milyem = InferMilyemFromName(ReadString(el, "ad")),
                    GramAgirlik = 1m,
                    SyncedToBilsoft = true
                });
            }

            return list;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Live Bilsoft V4 /api/Stok/getall failed.");
            return null;
        }
    }

    private async Task<List<BilsoftInvoiceDto>?> FetchLiveInvoicesFromBilsoftAsync(string token, CancellationToken cancellationToken)
    {
        try
        {
            var client = CreateAuthorizedClient(token);
            using var content = new StringContent("{}", Encoding.UTF8, "application/json");
            using var resp = await client.PostAsync($"{_options.BaseUrl}/api/Fatura/GetListAll", content, cancellationToken);
            if (!resp.IsSuccessStatusCode) return null;

            var body = await resp.Content.ReadAsStringAsync(cancellationToken);
            using var doc = JsonDocument.Parse(body);
            if (!TryGetDataArray(doc.RootElement, out var arr)) return null;

            var list = new List<BilsoftInvoiceDto>();
            foreach (var el in arr.EnumerateArray())
            {
                var rawType = ReadString(el, "faturaTuru", "SATIS");
                var faturaTurId = ReadInt(el, "faturaTurId");
                var normalizedType = (faturaTurId == 2 ||
                                      rawType.Contains("ALIŞ", StringComparison.OrdinalIgnoreCase) ||
                                      rawType.Contains("ALIS", StringComparison.OrdinalIgnoreCase) ||
                                      rawType.Contains("Alış", StringComparison.OrdinalIgnoreCase))
                    ? "ALIS"
                    : "SATIS";

                var gToplam = ReadDecimal(el, "gtoplam");
                var toplam = ReadDecimal(el, "toplam");

                list.Add(new BilsoftInvoiceDto
                {
                    Id = ReadInt(el, "id"),
                    EvrakNo = ReadString(el, "evrakNo", $"BLS-{ReadInt(el, "id")}"),
                    FaturaTuru = normalizedType,
                    Unvan = ReadString(el, "unvan", "Müşteri"),
                    FatTarih = ParseBilsoftDate(ReadString(el, "fatTarih")),
                    Toplam = toplam,
                    Kdv = ReadDecimal(el, "kdv"),
                    GToplam = gToplam > 0m ? gToplam : toplam,
                    Maliyet = ReadDecimal(el, "maliyet"),
                    OdemeSekli = ReadString(el, "odemeSekli", "Nakit"),
                    ParaBirimi = ReadString(el, "paraBirimi", "TRY"),
                    Aciklama = ReadString(el, "aciklama"),
                    SyncedToBilsoft = true
                });
            }

            return list;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Live Bilsoft V4 /api/Fatura/GetListAll failed.");
            return null;
        }
    }

    private async Task<int?> PostStockToLiveBilsoftAsync(string token, BilsoftStockRecord stock, CancellationToken cancellationToken)
    {
        try
        {
            var client = CreateAuthorizedClient(token);
            var payload = new
            {
                kod = stock.Kod,
                ad = stock.Ad,
                grup = stock.Grup,
                aFiyat = stock.AFiyat,
                sFiyat = stock.SFiyat,
                kdvOran = stock.KdvOran,
                kdvDahil = "Kdv Dahil",
                otvOran = "0",
                otvDahil = "Ötv Haric",
                birim = string.IsNullOrWhiteSpace(stock.Birim) ? "Adet" : stock.Birim,
                barkod = stock.Barkod,
                marka = "Bilsoft",
                aciklama = stock.Aciklama,
                stokGrupId = 1,
                kdvDahilId = 1,
                otvDahilId = 4,
                oivDahilId = 6,
                birimId = 1,
                markaId = 1,
                alisDovizTurId = 2,
                satisDovizTurId = 2,
                subeAdi = _options.SubeAd,
                kullaniciAdi = _options.KullaniciAdi
            };

            using var content = new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json");
            using var resp = await client.PostAsync($"{_options.BaseUrl}/api/Stok/add", content, cancellationToken);
            var body = await resp.Content.ReadAsStringAsync(cancellationToken);
            if (!resp.IsSuccessStatusCode)
            {
                _logger.LogWarning("Bilsoft V4 /api/Stok/add HTTP {Code} for {Kod}: {Body}", (int)resp.StatusCode, stock.Kod, body);
                return null;
            }

            return TryExtractIdFromResponse(body) ?? 1;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Bilsoft V4 /api/Stok/add failed for {Kod}.", stock.Kod);
            return null;
        }
    }

    private sealed record LiveBilsoftContext(
        int CariId,
        string CariKod,
        string CariUnvan,
        string CariGrup,
        int CariGrupId,
        int KasaId,
        int DepoId,
        int BirimId,
        string BirimAd,
        List<BilsoftStockDto> LiveStocks);

    /// <summary>
    /// Canlı Bilsoft V4 hesabındaki gerçek CariId (yoksa "Perakende Kuyum Müşterisi" oluşturur),
    /// KasaId (Merkez TL Kasa), DepoId, BirimId ve KYM-* StokId bilgilerini çeker.
    /// </summary>
    private async Task<LiveBilsoftContext> ResolveLiveBilsoftContextAsync(string token, CancellationToken cancellationToken)
    {
        var client = CreateAuthorizedClient(token);

        var stocksTask = FetchLiveStocksFromBilsoftAsync(token, cancellationToken);
        var cariTask = ResolveOrCreateDefaultCariAsync(client, cancellationToken);
        var kasaTask = FetchFirstIdAsync(client, "/api/Kasalar/getall", preferDovizTurId: 2, defaultId: 1, cancellationToken);
        var depoTask = FetchFirstIdAsync(client, "/api/StokDepo/getall", preferDovizTurId: null, defaultId: 1, cancellationToken);
        var birimTask = FetchFirstBirimAsync(client, cancellationToken);

        await Task.WhenAll(stocksTask, cariTask, kasaTask, depoTask, birimTask);

        var (cariId, cariKod, cariUnvan, cariGrup, cariGrupId) = cariTask.Result;
        var (birimId, birimAd) = birimTask.Result;

        return new LiveBilsoftContext(
            CariId: cariId,
            CariKod: cariKod,
            CariUnvan: cariUnvan,
            CariGrup: cariGrup,
            CariGrupId: cariGrupId,
            KasaId: kasaTask.Result,
            DepoId: depoTask.Result,
            BirimId: birimId,
            BirimAd: birimAd,
            LiveStocks: stocksTask.Result ?? new List<BilsoftStockDto>());
    }

    private async Task<(int Id, string Kod, string Unvan, string Grup, int GrupId)> ResolveOrCreateDefaultCariAsync(
        HttpClient client,
        CancellationToken cancellationToken)
    {
        try
        {
            using var reqContent = new StringContent("{}", Encoding.UTF8, "application/json");
            using var resp = await client.PostAsync($"{_options.BaseUrl}/api/CariKart/getall", reqContent, cancellationToken);
            if (resp.IsSuccessStatusCode)
            {
                var body = await resp.Content.ReadAsStringAsync(cancellationToken);
                using var doc = JsonDocument.Parse(body);
                if (TryGetDataArray(doc.RootElement, out var arr))
                {
                    JsonElement? firstCari = null;
                    foreach (var el in arr.EnumerateArray())
                    {
                        firstCari ??= el.Clone();
                        var unvan = ReadString(el, "faturaUnvan");
                        var kod = ReadString(el, "cariKod");
                        if (kod.Equals("KYM-MUSTERI", StringComparison.OrdinalIgnoreCase) ||
                            unvan.Contains("Perakende Kuyum", StringComparison.OrdinalIgnoreCase))
                        {
                            return (
                                ReadInt(el, "id"),
                                string.IsNullOrWhiteSpace(kod) ? "KYM-MUSTERI" : kod,
                                string.IsNullOrWhiteSpace(unvan) ? "Perakende Kuyum Müşterisi" : unvan,
                                ReadString(el, "grup", "MÜŞTERİLER"),
                                ReadInt(el, "grupId") > 0 ? ReadInt(el, "grupId") : 2
                            );
                        }
                    }

                    // "Perakende Kuyum Müşterisi" yoksa canlı Bilsoft'ta oluşturmayı dene
                    var created = await TryCreateKuyumCariAsync(client, cancellationToken);
                    if (created.HasValue)
                        return created.Value;

                    // Oluşturulamazsa mevcut ilk gerçek cariyi kullan
                    if (firstCari.HasValue)
                    {
                        var el = firstCari.Value;
                        return (
                            ReadInt(el, "id"),
                            ReadString(el, "cariKod", "1"),
                            ReadString(el, "faturaUnvan", "Perakende Kuyum Müşterisi"),
                            ReadString(el, "grup", "MÜŞTERİLER"),
                            ReadInt(el, "grupId") > 0 ? ReadInt(el, "grupId") : 2
                        );
                    }
                }
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Bilsoft V4 /api/CariKart/getall lookup failed.");
        }

        return (1, "1", "Perakende Kuyum Müşterisi", "MÜŞTERİLER", 2);
    }

    private async Task<(int Id, string Kod, string Unvan, string Grup, int GrupId)?> TryCreateKuyumCariAsync(
        HttpClient client,
        CancellationToken cancellationToken)
    {
        try
        {
            var payload = new
            {
                cariKod = "KYM-MUSTERI",
                faturaUnvan = "Perakende Kuyum Müşterisi",
                yetkili = "Perakende Müşteri",
                grup = "MÜŞTERİLER",
                grupId = 2,
                vergiDairesi = "Merkez",
                vergiNo = "11111111111",
                faturaIl = "İstanbul",
                faturaIlce = "Merkez",
                faturaAdres = "Kuyumcu Tezgah Satışı",
                faturaUlke = "Türkiye",
                varsayilanKasa = "Merkez Kasa",
                varsayilanVadeGunu = 0,
                riskLimiti = "0",
                riskLimitDovizTurId = 2,
                personelMi = 0,
                subeAdi = _options.SubeAd,
                kullaniciAdi = _options.KullaniciAdi
            };

            using var content = new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json");
            using var resp = await client.PostAsync($"{_options.BaseUrl}/api/CariKart/add", content, cancellationToken);
            var body = await resp.Content.ReadAsStringAsync(cancellationToken);
            if (!resp.IsSuccessStatusCode)
            {
                _logger.LogWarning("Bilsoft V4 /api/CariKart/add returned HTTP {Code}: {Body}", (int)resp.StatusCode, body);
                return null;
            }

            var newId = TryExtractIdFromResponse(body);
            if (newId.HasValue && newId.Value > 0)
            {
                return (newId.Value, "KYM-MUSTERI", "Perakende Kuyum Müşterisi", "MÜŞTERİLER", 2);
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Bilsoft V4 /api/CariKart/add failed.");
        }

        return null;
    }

    private async Task<int> FetchFirstIdAsync(
        HttpClient client,
        string path,
        int? preferDovizTurId,
        int defaultId,
        CancellationToken cancellationToken)
    {
        try
        {
            using var content = new StringContent("{}", Encoding.UTF8, "application/json");
            using var resp = await client.PostAsync($"{_options.BaseUrl}{path}", content, cancellationToken);
            if (!resp.IsSuccessStatusCode) return defaultId;

            var body = await resp.Content.ReadAsStringAsync(cancellationToken);
            using var doc = JsonDocument.Parse(body);
            if (!TryGetDataArray(doc.RootElement, out var arr)) return defaultId;

            int? fallback = null;
            foreach (var el in arr.EnumerateArray())
            {
                var id = ReadInt(el, "id");
                if (id <= 0) continue;
                fallback ??= id;

                if (preferDovizTurId.HasValue && ReadInt(el, "dovizTurId") == preferDovizTurId.Value)
                    return id;
            }

            return fallback ?? defaultId;
        }
        catch
        {
            return defaultId;
        }
    }

    private async Task<(int Id, string Birim)> FetchFirstBirimAsync(HttpClient client, CancellationToken cancellationToken)
    {
        try
        {
            using var content = new StringContent("{}", Encoding.UTF8, "application/json");
            using var resp = await client.PostAsync($"{_options.BaseUrl}/api/StokBirim/getall", content, cancellationToken);
            if (!resp.IsSuccessStatusCode) return (1, "Adet");

            var body = await resp.Content.ReadAsStringAsync(cancellationToken);
            using var doc = JsonDocument.Parse(body);
            if (!TryGetDataArray(doc.RootElement, out var arr)) return (1, "Adet");

            foreach (var el in arr.EnumerateArray())
            {
                var id = ReadInt(el, "id");
                var ad = ReadString(el, "birim", "Adet");
                if (id > 0) return (id, ad);
            }
        }
        catch
        {
            // ignore
        }

        return (1, "Adet");
    }

    private async Task<(int? ExternalId, string? ErrorMessage)> PostInvoiceToLiveBilsoftAsync(
        string token,
        BilsoftInvoiceRecord inv,
        LiveBilsoftContext ctx,
        string? preferredStockCodeOrId,
        decimal quantity,
        CancellationToken cancellationToken)
    {
        try
        {
            var client = CreateAuthorizedClient(token);
            var isPurchase = inv.FaturaTuru.Equals("ALIS", StringComparison.OrdinalIgnoreCase);
            var localDt = inv.FatTarih.AddHours(3);
            var isoDate = localDt.ToString("yyyy-MM-dd'T'00:00:00");

            // Gerçek KYM-* stok kartını bul
            BilsoftStockDto? matchedStock = null;
            if (!string.IsNullOrWhiteSpace(preferredStockCodeOrId))
            {
                matchedStock = ctx.LiveStocks.FirstOrDefault(s =>
                    s.Kod.Equals(preferredStockCodeOrId, StringComparison.OrdinalIgnoreCase) ||
                    s.Id.ToString() == preferredStockCodeOrId);
            }
            matchedStock ??= ctx.LiveStocks.FirstOrDefault(s => s.Kod.StartsWith("KYM-", StringComparison.OrdinalIgnoreCase))
                             ?? ctx.LiveStocks.FirstOrDefault();

            var stokId = matchedStock?.Id ?? 1;
            var urunKodu = matchedStock?.Kod ?? "KYM-22BLZ";
            var barkod = string.IsNullOrWhiteSpace(matchedStock?.Barkod) ? "8690022000011" : matchedStock!.Barkod;
            var urunAd = matchedStock?.Ad ?? "22 Ayar Kuyum Ürünü";
            var birimAd = string.IsNullOrWhiteSpace(matchedStock?.Birim) ? ctx.BirimAd : matchedStock!.Birim;

            var qty = quantity > 0m ? quantity : 1m;
            var unitPrice = Math.Round(inv.GToplam / qty, 2);
            var qtyStr = qty.ToString("0.##", CultureInfo.InvariantCulture);
            var descPrefix = isPurchase ? "Alış" : "Satış";
            var fullDesc = $"{descPrefix} - {inv.Unvan} | {inv.Aciklama}";

            // Bilsoft V4 Fatura/Add tam ilişkisel nesne grafiği (CariKart + CariIsl + KasalarIsl + FatIsl + StokIsl)
            var payload = new
            {
                cariId = ctx.CariId,
                cariKod = ctx.CariKod,
                unvan = string.IsNullOrWhiteSpace(inv.Unvan) ? ctx.CariUnvan : inv.Unvan,
                adres = "Kuyumcu İşlemi",
                vd = "Merkez",
                vn = "11111111111",
                il = "İstanbul",
                ilce = "Merkez",
                ulke = "Türkiye",
                evrakNo = inv.EvrakNo,
                fatTarih = isoDate,
                sevkTarih = isoDate,
                saat = localDt.ToString("HH:mm"),
                toplam = inv.Toplam,
                kdv = inv.Kdv,
                gtoplam = inv.GToplam,
                odenen = inv.GToplam,
                alinan = inv.Toplam,
                maliyet = inv.Maliyet,
                iskonto = 0m,
                odemeSekli = "Nakit",
                odemeSekliId = 2,
                faturaTuru = isPurchase ? "ALIŞ FATURASI" : "SATIŞ FATURASI",
                faturaTurId = isPurchase ? 2 : 1,
                paraBirimi = "TRY",
                dovizTurId = 2,
                dovizKur = "1",
                eFaturaDovizKur = "1",
                eFaturaSenaryo = "Normal",
                tevkifatOran = "Yok",
                tevkifatTutar = 0m,
                otvTutar = 0m,
                oivTutar = 0m,
                aciklama = inv.Aciklama,
                subeAdi = _options.SubeAd,
                kullaniciAdi = _options.KullaniciAdi,
                cariKart = new[]
                {
                    new
                    {
                        id = ctx.CariId,
                        cariKod = ctx.CariKod,
                        faturaUnvan = ctx.CariUnvan,
                        grup = ctx.CariGrup,
                        grupId = ctx.CariGrupId,
                        subeAdi = _options.SubeAd,
                        kullaniciAdi = _options.KullaniciAdi,
                        cariIsl = new[]
                        {
                            new
                            {
                                cariId = ctx.CariId,
                                tarih = isoDate,
                                vade = isoDate,
                                odemeSekli = "Nakit",
                                odemeSekliId = 2,
                                aciklama = fullDesc,
                                borc = inv.GToplam,
                                alacak = inv.GToplam,
                                tip = "4",
                                evrakNo = inv.EvrakNo,
                                odendiMi = true,
                                dovizTurId = 2,
                                dovizKur = 1.0m,
                                subeAdi = _options.SubeAd,
                                kullaniciAdi = _options.KullaniciAdi
                            }
                        }
                    }
                },
                kasalarIsl = new
                {
                    kasalarId = ctx.KasaId,
                    tip = isPurchase ? "ÇIKIŞ" : "GİRİŞ",
                    tipId = isPurchase ? 2 : 1,
                    tarih = isoDate,
                    tutar = inv.GToplam,
                    aciklama = fullDesc,
                    evrakNo = inv.EvrakNo,
                    dovizTurId = 2,
                    dovizKur = 1.0m,
                    subeAdi = _options.SubeAd,
                    kullaniciAdi = _options.KullaniciAdi
                },
                fatIsl = new[]
                {
                    new
                    {
                        stokId = stokId,
                        urunKodu = urunKodu,
                        barkod = barkod,
                        ad = urunAd,
                        miktar = qtyStr,
                        brfiyat = unitPrice,
                        topfiyat = inv.Toplam,
                        gtopfiyat = inv.GToplam,
                        kdvTutar = inv.Kdv,
                        kdvOran = "0",
                        maliyet = inv.Maliyet,
                        iskontoOran = 0m,
                        iskontoTutar = 0m,
                        birim = birimAd,
                        depoId = ctx.DepoId,
                        kdvDahil = "Kdv Dahil",
                        otvDahil = "Ötv Hariç",
                        oivDahil = "Öiv Hariç",
                        kdvDahilId = 1,
                        otvDahilId = 4,
                        oivDahilId = 6,
                        satisDovizTurId = 2,
                        satisDovizKur = 1.0m,
                        alisDovizTurId = 2,
                        alisDovizKur = 1.0m,
                        subeAdi = _options.SubeAd,
                        kullaniciAdi = _options.KullaniciAdi
                    }
                },
                stokIsl = new[]
                {
                    new
                    {
                        stokId = stokId,
                        tur = isPurchase ? "GİRİŞ" : "ÇIKIŞ",
                        tipId = isPurchase ? 1 : 2,
                        adet = qtyStr,
                        tarih = isoDate,
                        aciklama = fullDesc,
                        depoId = ctx.DepoId,
                        hedefdepoId = 0,
                        lotId = 0,
                        subeAdi = _options.SubeAd,
                        kullaniciAdi = _options.KullaniciAdi
                    }
                }
            };

            using var content = new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json");
            using var resp = await client.PostAsync($"{_options.BaseUrl}/api/Fatura/Add", content, cancellationToken);
            var body = await resp.Content.ReadAsStringAsync(cancellationToken);

            if (!resp.IsSuccessStatusCode)
            {
                var errMsg = ExtractBilsoftMessage(body) ?? $"HTTP {(int)resp.StatusCode}: {body}";
                _logger.LogWarning("Bilsoft V4 /api/Fatura/Add HTTP {Code} for {EvrakNo}: {Body}", (int)resp.StatusCode, inv.EvrakNo, body);
                return (null, errMsg);
            }

            // HTTP 200 dönse bile Bilsoft zarfında success:false kontrolü yap
            if (IsBilsoftFailureEnvelope(body, out var envelopeErr))
            {
                _logger.LogWarning("Bilsoft V4 /api/Fatura/Add returned success=false for {EvrakNo}: {Msg}", inv.EvrakNo, envelopeErr);
                return (null, envelopeErr);
            }

            var createdId = TryExtractIdFromResponse(body) ?? 1;
            _logger.LogInformation("Bilsoft V4 /api/Fatura/Add succeeded for {EvrakNo} (Id={Id}).", inv.EvrakNo, createdId);
            return (createdId, null);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Bilsoft V4 /api/Fatura/Add failed for {EvrakNo}.", inv.EvrakNo);
            return (null, ex.Message);
        }
    }

    private static bool IsBilsoftFailureEnvelope(string json, out string errorMessage)
    {
        errorMessage = string.Empty;
        try
        {
            using var doc = JsonDocument.Parse(json);
            if (doc.RootElement.TryGetProperty("success", out var succEl) &&
                succEl.ValueKind == JsonValueKind.False)
            {
                errorMessage = ExtractBilsoftMessage(json) ?? "Bilsoft API işlemi reddetti (success=false).";
                return true;
            }
        }
        catch
        {
            // ignore
        }

        return false;
    }

    private HttpClient CreateAuthorizedClient(string token)
    {
        var client = _httpClientFactory.CreateClient("BilsoftApi");
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return client;
    }

    // ==================== LOCAL DB & HAS ENRICHMENT HELPERS ====================

    private async Task<List<BilsoftInvoiceDto>> LoadLocalInvoicesAsync(CancellationToken cancellationToken)
    {
        using var scope = _scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var rows = await db.BilsoftInvoices
            .AsNoTracking()
            .OrderByDescending(i => i.FatTarih)
            .ToListAsync(cancellationToken);

        return rows.Select(MapInvoiceDto).ToList();
    }

    private async Task EnrichInvoicesWithHasRatesAsync(List<BilsoftInvoiceDto> invoices, CancellationToken cancellationToken)
    {
        if (invoices.Count == 0) return;

        using var scope = _scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var hasHistory = await GetHasPriceHistoryAsync(db, cancellationToken);

        // Yerel veritabanında kayıtlı (POS / Seed) faturaların kilitli Has kurunu evrak no ile eşleştir
        var localHasRates = await db.BilsoftInvoices
            .AsNoTracking()
            .Where(i => i.HasRateAtDate.HasValue && i.HasRateAtDate.Value > 0m)
            .Select(i => new { i.EvrakNo, Rate = i.HasRateAtDate!.Value })
            .ToListAsync(cancellationToken);

        var localRateMap = new Dictionary<string, decimal>(StringComparer.OrdinalIgnoreCase);
        foreach (var item in localHasRates)
        {
            if (!string.IsNullOrWhiteSpace(item.EvrakNo) && !localRateMap.ContainsKey(item.EvrakNo))
            {
                localRateMap[item.EvrakNo] = item.Rate;
            }
        }

        var liveHas = _rateCacheService.GetRateByCode("HAS");
        var fallbackHasSell = liveHas?.FinalSell > 0m ? liveHas.FinalSell : 6133.00m;
        var fallbackHasBuy = liveHas?.FinalBuy > 0m ? liveHas.FinalBuy : 6079.00m;

        foreach (var inv in invoices)
        {
            inv.IsBozum = IsBozumRecord(inv.EvrakNo, inv.FaturaTuru, inv.Aciklama);

            if (inv.HasRateAtDate <= 0m &&
                !string.IsNullOrWhiteSpace(inv.EvrakNo) &&
                localRateMap.TryGetValue(inv.EvrakNo, out var savedRate))
            {
                inv.HasRateAtDate = savedRate;
            }

            if (inv.HasRateAtDate <= 0m)
            {
                if (hasHistory.Count > 0)
                {
                    var nearest = hasHistory.MinBy(p => Math.Abs((p.RecordedAt - inv.FatTarih).TotalMinutes));
                    if (inv.IsBozum)
                    {
                        inv.HasRateAtDate = nearest is not null && nearest.FinalBuy > 0m
                            ? nearest.FinalBuy
                            : fallbackHasBuy;
                    }
                    else
                    {
                        inv.HasRateAtDate = nearest is not null && nearest.FinalSell > 0m
                            ? nearest.FinalSell
                            : fallbackHasSell;
                    }
                }
                else
                {
                    inv.HasRateAtDate = inv.IsBozum ? fallbackHasBuy : fallbackHasSell;
                }
            }

            var hasGrams = inv.HasRateAtDate > 0m
                ? Math.Round(inv.GToplam / inv.HasRateAtDate, 3)
                : 0m;
            var isPurchase = inv.FaturaTuru.Equals("ALIS", StringComparison.OrdinalIgnoreCase);

            inv.HasEquivalentGrams = hasGrams;
            inv.SignedTl = isPurchase ? -inv.GToplam : inv.GToplam;
            inv.SignedHasGrams = isPurchase ? -hasGrams : hasGrams;
        }
    }

    private static async Task<List<PriceHistory>> GetHasPriceHistoryAsync(AppDbContext db, CancellationToken cancellationToken)
    {
        var hasItemId = await db.MarketItems
            .AsNoTracking()
            .Where(m => m.Code == "HAS")
            .Select(m => m.Id)
            .FirstOrDefaultAsync(cancellationToken);

        if (hasItemId == 0) return new List<PriceHistory>();

        return await db.PriceHistories
            .AsNoTracking()
            .Where(h => h.ItemId == hasItemId)
            .OrderBy(h => h.RecordedAt)
            .ToListAsync(cancellationToken);
    }

    private static BilsoftInvoiceRecord BuildSeedInvoice(
        string evrakNo,
        string tur,
        string unvan,
        DateTime dateUtc,
        decimal gToplam,
        decimal hasRateAtDate,
        string odemeSekli,
        string aciklama) => new()
    {
        EvrakNo = evrakNo,
        FaturaTuru = tur,
        Unvan = unvan,
        FatTarih = dateUtc,
        Toplam = gToplam,
        Kdv = 0m,
        GToplam = gToplam,
        Maliyet = Math.Round(gToplam * 0.96m, 2),
        OdemeSekli = odemeSekli,
        ParaBirimi = "TL",
        Aciklama = aciklama,
        HasRateAtDate = hasRateAtDate
    };

    private static BilsoftStockDto MapStockDto(BilsoftStockRecord r) => new()
    {
        Id = r.Id,
        Kod = r.Kod,
        Ad = r.Ad,
        Grup = r.Grup,
        AFiyat = r.AFiyat,
        SFiyat = r.SFiyat,
        Birim = r.Birim,
        KdvOran = r.KdvOran,
        Barkod = r.Barkod,
        Milyem = r.Milyem,
        GramAgirlik = r.GramAgirlik,
        Aciklama = r.Aciklama,
        SyncedToBilsoft = r.SyncedToBilsoft
    };

    private static BilsoftInvoiceDto MapInvoiceDto(BilsoftInvoiceRecord r) => new()
    {
        Id = r.Id,
        EvrakNo = r.EvrakNo,
        FaturaTuru = r.FaturaTuru,
        Unvan = r.Unvan,
        FatTarih = r.FatTarih,
        Toplam = r.Toplam,
        Kdv = r.Kdv,
        GToplam = r.GToplam,
        Maliyet = r.Maliyet,
        OdemeSekli = r.OdemeSekli,
        ParaBirimi = r.ParaBirimi,
        Aciklama = r.Aciklama,
        SyncedToBilsoft = r.SyncedToBilsoft,
        IsBozum = IsBozumRecord(r.EvrakNo, r.FaturaTuru, r.Aciklama),
        HasRateAtDate = r.HasRateAtDate ?? 0m
    };

    private void TryExtractDonemInfo(string json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            if (!doc.RootElement.TryGetProperty("data", out var dataEl)) return;

            // Bilsoft V4 format: data.firmaVeritabaniDTO[0].veritabaniAd & firmaVeritabaniDonemDTO[0].donemYil
            if (dataEl.ValueKind == JsonValueKind.Object &&
                dataEl.TryGetProperty("firmaVeritabaniDTO", out var vtArr) &&
                vtArr.ValueKind == JsonValueKind.Array &&
                vtArr.GetArrayLength() > 0)
            {
                var vt = vtArr[0];
                var dbAd = ReadString(vt, "veritabaniAd");
                if (!string.IsNullOrWhiteSpace(dbAd)) _options.VeritabaniAd = dbAd;

                if (vt.TryGetProperty("firmaVeritabaniDonemDTO", out var dArr) &&
                    dArr.ValueKind == JsonValueKind.Array &&
                    dArr.GetArrayLength() > 0)
                {
                    var donem = ReadString(dArr[0], "donemYil");
                    if (!string.IsNullOrWhiteSpace(donem)) _options.DonemYil = donem;
                }
                return;
            }

            JsonElement first = dataEl.ValueKind == JsonValueKind.Array && dataEl.GetArrayLength() > 0
                ? dataEl[0]
                : dataEl;

            if (first.ValueKind != JsonValueKind.Object) return;

            var fallbackDb = ReadString(first, "veritabaniAd");
            var fallbackDonem = ReadString(first, "donemYil");
            var sube = ReadString(first, "subeAd");

            if (!string.IsNullOrWhiteSpace(fallbackDb)) _options.VeritabaniAd = fallbackDb;
            if (!string.IsNullOrWhiteSpace(fallbackDonem)) _options.DonemYil = fallbackDonem;
            if (!string.IsNullOrWhiteSpace(sube)) _options.SubeAd = sube;
        }
        catch
        {
            // ignore
        }
    }

    private static string? ExtractTokenFromLoginResponse(string json, out DateTime? expiresAtUtc)
    {
        expiresAtUtc = null;
        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            if (root.TryGetProperty("data", out var dataEl))
            {
                if (dataEl.ValueKind == JsonValueKind.String)
                    return dataEl.GetString();

                if (dataEl.ValueKind == JsonValueKind.Object)
                {
                    if (dataEl.TryGetProperty("expiration", out var expEl) && DateTime.TryParse(expEl.GetString(), out var dt))
                        expiresAtUtc = dt.ToUniversalTime();

                    foreach (var key in new[] { "token", "accessToken", "jwtToken" })
                    {
                        if (dataEl.TryGetProperty(key, out var tokEl) && tokEl.ValueKind == JsonValueKind.String)
                            return tokEl.GetString();
                    }
                }
            }

            if (root.TryGetProperty("token", out var rootTok) && rootTok.ValueKind == JsonValueKind.String)
                return rootTok.GetString();
        }
        catch
        {
            // ignore
        }

        return null;
    }

    private static string? ExtractBilsoftMessage(string json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            if (doc.RootElement.TryGetProperty("message", out var msg))
                return msg.GetString();
        }
        catch
        {
            // ignore
        }

        return null;
    }

    private static bool TryGetDataArray(JsonElement root, out JsonElement arrayEl)
    {
        if (root.ValueKind == JsonValueKind.Array)
        {
            arrayEl = root;
            return true;
        }

        if (root.ValueKind == JsonValueKind.Object &&
            root.TryGetProperty("data", out var dataEl) &&
            dataEl.ValueKind == JsonValueKind.Array)
        {
            arrayEl = dataEl;
            return true;
        }

        arrayEl = default;
        return false;
    }

    private static int? TryExtractIdFromResponse(string json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            if (doc.RootElement.TryGetProperty("data", out var dataEl))
            {
                if (dataEl.ValueKind == JsonValueKind.Number && dataEl.TryGetInt32(out var id)) return id;
                if (dataEl.ValueKind == JsonValueKind.Object && dataEl.TryGetProperty("id", out var idEl) && idEl.TryGetInt32(out var objId)) return objId;
            }
        }
        catch
        {
            // ignore
        }
        return null;
    }

    private static string ReadString(JsonElement el, string prop, string fallback = "")
    {
        if (el.TryGetProperty(prop, out var p) && p.ValueKind == JsonValueKind.String)
            return p.GetString() ?? fallback;
        return fallback;
    }

    private static int ReadInt(JsonElement el, string prop)
    {
        if (el.TryGetProperty(prop, out var p) && p.ValueKind == JsonValueKind.Number && p.TryGetInt32(out var v))
            return v;
        return 0;
    }

    private static decimal ReadDecimal(JsonElement el, string prop)
    {
        if (!el.TryGetProperty(prop, out var p)) return 0m;
        if (p.ValueKind == JsonValueKind.Number && p.TryGetDecimal(out var d)) return d;
        if (p.ValueKind == JsonValueKind.String &&
            decimal.TryParse(p.GetString(), NumberStyles.Any, CultureInfo.InvariantCulture, out var parsed))
            return parsed;
        return 0m;
    }

    private static DateTime ParseBilsoftDate(string raw)
    {
        if (DateTime.TryParse(raw, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var dt))
            return dt.ToUniversalTime();
        if (DateTime.TryParse(raw, CultureInfo.GetCultureInfo("tr-TR"), DateTimeStyles.AssumeLocal, out var trDt))
            return trDt.ToUniversalTime();
        return DateTime.UtcNow;
    }

    private static decimal InferMilyemFromName(string name)
    {
        if (name.Contains("24", StringComparison.OrdinalIgnoreCase) || name.Contains("Has", StringComparison.OrdinalIgnoreCase)) return 0.995m;
        if (name.Contains("22", StringComparison.OrdinalIgnoreCase) || name.Contains("Çeyrek", StringComparison.OrdinalIgnoreCase) || name.Contains("Ata", StringComparison.OrdinalIgnoreCase)) return 0.916m;
        if (name.Contains("18", StringComparison.OrdinalIgnoreCase)) return 0.750m;
        if (name.Contains("14", StringComparison.OrdinalIgnoreCase)) return 0.585m;
        if (name.Contains("8 Ayar", StringComparison.OrdinalIgnoreCase)) return 0.333m;
        return 0.916m;
    }
}
