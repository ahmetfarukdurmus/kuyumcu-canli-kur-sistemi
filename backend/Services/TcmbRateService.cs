using System.Globalization;
using System.Xml.Linq;
using KuyumcuKur.Api.Dtos;
using Microsoft.Extensions.Caching.Memory;

namespace KuyumcuKur.Api.Services;

/// <summary>
/// TCMB günlük döviz kurlarını (https://www.tcmb.gov.tr/kurlar/today.xml) çeker,
/// InvariantCulture ile ayrıştırır ve 15 dakika bellekte önbellekler.
/// Hafta sonu/tatil veya erişim hatasında uygulamayı düşürmeden son önbelleği veya anlaşılır hata döner.
/// </summary>
public sealed class TcmbRateService
{
    private const string TcmbTodayUrl = "https://www.tcmb.gov.tr/kurlar/today.xml";
    private const string CacheKey = "tcmb_today_rates_v1";
    private static readonly TimeSpan CacheDuration = TimeSpan.FromMinutes(15);

    private readonly IHttpClientFactory _httpClientFactory;
    private readonly IMemoryCache _memoryCache;
    private readonly ILogger<TcmbRateService> _logger;
    private readonly SemaphoreSlim _fetchLock = new(1, 1);

    private TcmbRatesResponseDto? _lastKnownGood;

    public TcmbRateService(
        IHttpClientFactory httpClientFactory,
        IMemoryCache memoryCache,
        ILogger<TcmbRateService> logger)
    {
        _httpClientFactory = httpClientFactory;
        _memoryCache = memoryCache;
        _logger = logger;
    }

    public async Task<TcmbRatesResponseDto> GetRatesAsync(bool forceRefresh = false, CancellationToken cancellationToken = default)
    {
        if (!forceRefresh && _memoryCache.TryGetValue<TcmbRatesResponseDto>(CacheKey, out var cached) && cached is not null)
        {
            return new TcmbRatesResponseDto
            {
                Success = cached.Success,
                FromCache = true,
                IsStaleFallback = false,
                BulletinDate = cached.BulletinDate,
                FetchedAtUtc = cached.FetchedAtUtc,
                ErrorMessage = cached.ErrorMessage,
                Rates = cached.Rates
            };
        }

        await _fetchLock.WaitAsync(cancellationToken);
        try
        {
            if (!forceRefresh && _memoryCache.TryGetValue<TcmbRatesResponseDto>(CacheKey, out cached) && cached is not null)
            {
                return new TcmbRatesResponseDto
                {
                    Success = cached.Success,
                    FromCache = true,
                    IsStaleFallback = false,
                    BulletinDate = cached.BulletinDate,
                    FetchedAtUtc = cached.FetchedAtUtc,
                    ErrorMessage = cached.ErrorMessage,
                    Rates = cached.Rates
                };
            }

            try
            {
                var client = _httpClientFactory.CreateClient("TcmbClient");
                using var response = await client.GetAsync(TcmbTodayUrl, cancellationToken);
                if (!response.IsSuccessStatusCode)
                {
                    var err = $"TCMB sunucusu HTTP {(int)response.StatusCode} yanıtı döndürdü (hafta sonu/resmi tatil veya geçici erişim sorunu olabilir).";
                    _logger.LogWarning("TCMB rate fetch failed with HTTP {StatusCode}.", (int)response.StatusCode);
                    return BuildFallbackOrError(err);
                }

                var xmlContent = await response.Content.ReadAsStringAsync(cancellationToken);
                var parsed = ParseTcmbXml(xmlContent);

                if (parsed.Rates.Count == 0)
                {
                    const string emptyErr = "TCMB XML yanıtı alındı ancak geçerli kur kaydı bulunamadı.";
                    _logger.LogWarning(emptyErr);
                    return BuildFallbackOrError(emptyErr);
                }

                _lastKnownGood = parsed;
                _memoryCache.Set(CacheKey, parsed, CacheDuration);
                return parsed;
            }
            catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
            {
                const string timeoutErr = "TCMB kur servisine bağlantı zaman aşımına uğradı.";
                _logger.LogWarning(timeoutErr);
                return BuildFallbackOrError(timeoutErr);
            }
            catch (Exception ex)
            {
                var err = $"TCMB kurları alınırken hata oluştu: {ex.Message}";
                _logger.LogWarning(ex, "TCMB rate fetch threw an exception.");
                return BuildFallbackOrError(err);
            }
        }
        finally
        {
            _fetchLock.Release();
        }
    }

    private TcmbRatesResponseDto BuildFallbackOrError(string errorMessage)
    {
        if (_lastKnownGood is not null && _lastKnownGood.Rates.Count > 0)
        {
            return new TcmbRatesResponseDto
            {
                Success = true,
                FromCache = true,
                IsStaleFallback = true,
                BulletinDate = _lastKnownGood.BulletinDate,
                FetchedAtUtc = _lastKnownGood.FetchedAtUtc,
                ErrorMessage = $"{errorMessage} Son önbellekteki ({_lastKnownGood.BulletinDate}) kurlar gösteriliyor.",
                Rates = _lastKnownGood.Rates
            };
        }

        return new TcmbRatesResponseDto
        {
            Success = false,
            FromCache = false,
            IsStaleFallback = false,
            BulletinDate = string.Empty,
            FetchedAtUtc = null,
            ErrorMessage = errorMessage,
            Rates = new List<TcmbCurrencyRateDto>()
        };
    }

    private static TcmbRatesResponseDto ParseTcmbXml(string xml)
    {
        var doc = XDocument.Parse(xml);
        var root = doc.Root;
        var bulletinDate = root?.Attribute("Tarih")?.Value?.Trim()
                           ?? root?.Attribute("Date")?.Value?.Trim()
                           ?? string.Empty;

        var list = new List<TcmbCurrencyRateDto>();
        if (root is not null)
        {
            foreach (var cur in root.Elements("Currency"))
            {
                var code = cur.Attribute("CurrencyCode")?.Value?.Trim()
                           ?? cur.Attribute("Kod")?.Value?.Trim()
                           ?? string.Empty;
                if (string.IsNullOrWhiteSpace(code)) continue;

                var name = cur.Element("Isim")?.Value?.Trim();
                if (string.IsNullOrWhiteSpace(name))
                {
                    name = cur.Element("CurrencyName")?.Value?.Trim() ?? code;
                }

                var unitStr = cur.Element("Unit")?.Value?.Trim();
                var unit = int.TryParse(unitStr, NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsedUnit) && parsedUnit > 0
                    ? parsedUnit
                    : 1;

                list.Add(new TcmbCurrencyRateDto
                {
                    Code = code,
                    Name = name,
                    Unit = unit,
                    ForexBuying = ParseNullableDecimal(cur.Element("ForexBuying")?.Value),
                    ForexSelling = ParseNullableDecimal(cur.Element("ForexSelling")?.Value),
                    BanknoteBuying = ParseNullableDecimal(cur.Element("BanknoteBuying")?.Value),
                    BanknoteSelling = ParseNullableDecimal(cur.Element("BanknoteSelling")?.Value),
                    BulletinDate = bulletinDate
                });
            }
        }

        return new TcmbRatesResponseDto
        {
            Success = true,
            FromCache = false,
            IsStaleFallback = false,
            BulletinDate = bulletinDate,
            FetchedAtUtc = DateTime.UtcNow,
            ErrorMessage = null,
            Rates = list
        };
    }

    private static decimal? ParseNullableDecimal(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return null;
        return decimal.TryParse(raw.Trim(), NumberStyles.Number, CultureInfo.InvariantCulture, out var val)
            ? val
            : null;
    }
}
