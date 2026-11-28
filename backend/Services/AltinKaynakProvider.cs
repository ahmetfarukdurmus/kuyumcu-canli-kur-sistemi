using System.Globalization;
using System.Text.Json;
using KuyumcuKur.Api.Dtos;
using KuyumcuKur.Api.Models;

namespace KuyumcuKur.Api.Services;

/// <summary>
/// Altınkaynak resmi statik JSON uçları:
/// - Altın: https://static.altinkaynak.com/public/Gold
/// - Döviz: https://static.altinkaynak.com/public/Currency (veya /public/Kur)
/// </summary>
public sealed class AltinKaynakProvider : IRateProvider
{
    private const string GoldEndpoint = "https://static.altinkaynak.com/public/Gold";
    private const string CurrencyEndpoint = "https://static.altinkaynak.com/public/Currency";
    private const string CurrencyFallbackEndpoint = "https://static.altinkaynak.com/public/Kur";

    private static readonly CultureInfo TrCulture = CultureInfo.GetCultureInfo("tr-TR");

    private readonly IHttpClientFactory _httpClientFactory;
    private readonly ILogger<AltinKaynakProvider> _logger;

    private static readonly Dictionary<string, string> GoldCodeMap = new(StringComparer.OrdinalIgnoreCase)
    {
        ["HH_T"] = "HAS",
        ["GA"] = "GRAM_ALTIN",
        ["XAUUSD"] = "ONS_ALTIN",
        ["AG_T"] = "GRAM_GUMUS",
        ["C"] = "CEYREK_YENI",
        ["EC"] = "CEYREK_ESKI",
        ["Y"] = "YARIM_YENI",
        ["EY"] = "YARIM_ESKI",
        ["T"] = "TAM_YENI",
        ["ET"] = "TAM_ESKI",
        ["A_T"] = "CUMHURIYET",
        ["G"] = "GREMSE",
        ["PR"] = "RESAT",
        ["PB"] = "AYAR_22",
        ["18"] = "AYAR_18",
        ["14"] = "AYAR_14",
        ["8"] = "AYAR_8"
    };

    private static readonly Dictionary<string, string> CurrencyCodeMap = new(StringComparer.OrdinalIgnoreCase)
    {
        ["USD"] = "USD_TRY",
        ["EUR"] = "EUR_TRY",
        ["GBP"] = "GBP_TRY",
        ["CHF"] = "CHF_TRY",
        ["SAR"] = "SAR_TRY"
    };

    public AltinKaynakProvider(IHttpClientFactory httpClientFactory, ILogger<AltinKaynakProvider> logger)
    {
        _httpClientFactory = httpClientFactory;
        _logger = logger;
    }

    public string ProviderKey => "ALTINKAYNAK";
    public bool IsSimulation => false;

    public bool Matches(DataSource source) =>
        source.EndpointUrl.Contains("altinkaynak", StringComparison.OrdinalIgnoreCase) ||
        source.Name.Contains("Altınkaynak", StringComparison.OrdinalIgnoreCase);

    public async Task<Dictionary<string, RawRateQuote>?> FetchRatesAsync(DataSource source, CancellationToken cancellationToken)
    {
        var timeoutMs = Math.Max(1500, source.TimeoutMs);
        var goldTask = FetchJsonArrayAsync(GoldEndpoint, timeoutMs, cancellationToken);
        var currencyTask = FetchCurrencyArrayAsync(timeoutMs, cancellationToken);

        await Task.WhenAll(goldTask, currencyTask);

        var goldContent = goldTask.Result;
        var currencyContent = currencyTask.Result;

        if (string.IsNullOrWhiteSpace(goldContent) && string.IsNullOrWhiteSpace(currencyContent))
            return null;

        var result = new Dictionary<string, RawRateQuote>(StringComparer.OrdinalIgnoreCase);

        if (!string.IsNullOrWhiteSpace(goldContent))
        {
            ParseAltinKaynakArray(goldContent, GoldCodeMap, result);
        }

        if (!string.IsNullOrWhiteSpace(currencyContent))
        {
            ParseAltinKaynakArray(currencyContent, CurrencyCodeMap, result);
        }

        // Eksik kalan küresel parite/metal kalemlerini canlı Altınkaynak verisinden matematiksel türet
        if (result.TryGetValue("USD_TRY", out var usd) && usd.RawBuy > 0m && usd.RawSell > 0m)
        {
            if (result.TryGetValue("EUR_TRY", out var eur))
            {
                var parityBuy = Math.Round(eur.RawBuy / usd.RawSell, 4, MidpointRounding.AwayFromZero);
                var paritySell = Math.Round(eur.RawSell / usd.RawBuy, 4, MidpointRounding.AwayFromZero);
                if (paritySell < parityBuy) paritySell = parityBuy;
                result["EUR_USD"] = new RawRateQuote("EUR_USD", parityBuy, paritySell);
            }

            if (result.TryGetValue("GRAM_GUMUS", out var gramGumus))
            {
                var onsGumusBuy = Math.Round(gramGumus.RawBuy * 31.1034768m / usd.RawSell, 2, MidpointRounding.AwayFromZero);
                var onsGumusSell = Math.Round(gramGumus.RawSell * 31.1034768m / usd.RawBuy, 2, MidpointRounding.AwayFromZero);
                if (onsGumusSell < onsGumusBuy) onsGumusSell = onsGumusBuy;
                result["ONS_GUMUS"] = new RawRateQuote("ONS_GUMUS", onsGumusBuy, onsGumusSell);
            }
        }

        if (!result.ContainsKey("PLATIN") && result.TryGetValue("ONS_ALTIN", out var onsAltin))
        {
            var platBuy = Math.Round(onsAltin.RawBuy * 0.3635m, 2, MidpointRounding.AwayFromZero);
            var platSell = Math.Round(onsAltin.RawSell * 0.3655m, 2, MidpointRounding.AwayFromZero);
            result["PLATIN"] = new RawRateQuote("PLATIN", platBuy, platSell);
        }

        return result.Count >= 10 ? result : null;
    }

    private async Task<string?> FetchCurrencyArrayAsync(int timeoutMs, CancellationToken cancellationToken)
    {
        var primary = await FetchJsonArrayAsync(CurrencyEndpoint, timeoutMs, cancellationToken);
        if (!string.IsNullOrWhiteSpace(primary))
            return primary;

        return await FetchJsonArrayAsync(CurrencyFallbackEndpoint, timeoutMs, cancellationToken);
    }

    private async Task<string?> FetchJsonArrayAsync(string url, int timeoutMs, CancellationToken cancellationToken)
    {
        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeoutCts.CancelAfter(TimeSpan.FromMilliseconds(timeoutMs));

        try
        {
            var client = _httpClientFactory.CreateClient("ExternalRateProviders");
            using var request = new HttpRequestMessage(HttpMethod.Get, url);
            request.Headers.TryAddWithoutValidation("Accept", "application/json, text/plain, */*");

            using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, timeoutCts.Token);
            if (!response.IsSuccessStatusCode)
            {
                _logger.LogWarning("AltinKaynak {Url} returned HTTP {StatusCode}.", url, (int)response.StatusCode);
                return null;
            }

            var content = await response.Content.ReadAsStringAsync(timeoutCts.Token);
            return !string.IsNullOrWhiteSpace(content) && content.TrimStart().StartsWith('[')
                ? content
                : null;
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            _logger.LogWarning("AltinKaynak {Url} timed out after {TimeoutMs}ms.", url, timeoutMs);
            return null;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "AltinKaynak {Url} request failed.", url);
            return null;
        }
    }

    private void ParseAltinKaynakArray(
        string jsonContent,
        Dictionary<string, string> codeMap,
        Dictionary<string, RawRateQuote> target)
    {
        try
        {
            using var doc = JsonDocument.Parse(jsonContent);
            if (doc.RootElement.ValueKind != JsonValueKind.Array) return;

            foreach (var item in doc.RootElement.EnumerateArray())
            {
                if (!item.TryGetProperty("Kod", out var kodEl)) continue;
                var kod = kodEl.GetString()?.Trim();
                if (string.IsNullOrEmpty(kod) || !codeMap.TryGetValue(kod, out var internalCode)) continue;

                if (item.TryGetProperty("Alis", out var alisEl) &&
                    item.TryGetProperty("Satis", out var satisEl) &&
                    TryParseTurkishNumber(alisEl, out var buy) &&
                    TryParseTurkishNumber(satisEl, out var sell) &&
                    buy > 0m && sell > 0m)
                {
                    if (sell < buy) (buy, sell) = (sell, buy);
                    target[internalCode] = new RawRateQuote(internalCode, buy, sell);
                }
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "AltinKaynak JSON array parsing failed.");
        }
    }

    private static bool TryParseTurkishNumber(JsonElement el, out decimal value)
    {
        value = 0m;
        if (el.ValueKind == JsonValueKind.Number)
            return el.TryGetDecimal(out value);

        var raw = el.GetString()?.Trim();
        if (string.IsNullOrEmpty(raw)) return false;

        // Altınkaynak Türkçe format kullanır: "6.084" -> 6084, "3.654,14" -> 3654.14, "50,720" -> 50.72
        if (decimal.TryParse(raw, NumberStyles.Number, TrCulture, out value))
            return true;

        return decimal.TryParse(raw, NumberStyles.Number, CultureInfo.InvariantCulture, out value);
    }
}
