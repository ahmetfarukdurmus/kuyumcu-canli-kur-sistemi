using System.Globalization;
using System.Text.Json;
using KuyumcuKur.Api.Dtos;
using KuyumcuKur.Api.Models;

namespace KuyumcuKur.Api.Services;

/// <summary>
/// Üçüncü gerçek piyasa kaynağı: https://finans.truncgil.com/v4/today.json
/// Harem Altın ve Altınkaynak geçici erişilemez olursa simülasyona düşmeden gerçek veri sağlar.
/// </summary>
public sealed class TruncgilProvider : IRateProvider
{
    private const string DefaultEndpoint = "https://finans.truncgil.com/v4/today.json";

    private readonly IHttpClientFactory _httpClientFactory;
    private readonly ILogger<TruncgilProvider> _logger;

    private static readonly Dictionary<string, string> DirectCodeMap = new(StringComparer.OrdinalIgnoreCase)
    {
        ["HAS"] = "HAS",
        ["GRA"] = "GRAM_ALTIN",
        ["GUMUS"] = "GRAM_GUMUS",
        ["CEYREKALTIN"] = "CEYREK_YENI",
        ["YARIMALTIN"] = "YARIM_YENI",
        ["TAMALTIN"] = "TAM_YENI",
        ["CUMHURIYETALTINI"] = "CUMHURIYET",
        ["GREMSEALTIN"] = "GREMSE",
        ["RESATALTIN"] = "RESAT",
        ["YIA"] = "AYAR_22",
        ["18AYARALTIN"] = "AYAR_18",
        ["14AYARALTIN"] = "AYAR_14",
        ["USD"] = "USD_TRY",
        ["EUR"] = "EUR_TRY",
        ["GBP"] = "GBP_TRY",
        ["CHF"] = "CHF_TRY",
        ["SAR"] = "SAR_TRY"
    };

    public TruncgilProvider(IHttpClientFactory httpClientFactory, ILogger<TruncgilProvider> logger)
    {
        _httpClientFactory = httpClientFactory;
        _logger = logger;
    }

    public string ProviderKey => "TRUNCGIL";
    public bool IsSimulation => false;

    public bool Matches(DataSource source) =>
        source.EndpointUrl.Contains("truncgil", StringComparison.OrdinalIgnoreCase) ||
        source.Name.Contains("Truncgil", StringComparison.OrdinalIgnoreCase);

    public async Task<Dictionary<string, RawRateQuote>?> FetchRatesAsync(DataSource source, CancellationToken cancellationToken)
    {
        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeoutCts.CancelAfter(TimeSpan.FromMilliseconds(Math.Max(1500, source.TimeoutMs)));

        try
        {
            var url = string.IsNullOrWhiteSpace(source.EndpointUrl) ? DefaultEndpoint : source.EndpointUrl;
            var client = _httpClientFactory.CreateClient("ExternalRateProviders");
            using var request = new HttpRequestMessage(HttpMethod.Get, url);
            request.Headers.TryAddWithoutValidation("Accept", "application/json");

            using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, timeoutCts.Token);
            if (!response.IsSuccessStatusCode)
            {
                _logger.LogWarning("Truncgil returned HTTP {StatusCode}.", (int)response.StatusCode);
                return null;
            }

            var content = await response.Content.ReadAsStringAsync(timeoutCts.Token);
            if (string.IsNullOrWhiteSpace(content) || !content.TrimStart().StartsWith('{'))
                return null;

            using var doc = JsonDocument.Parse(content);
            var result = new Dictionary<string, RawRateQuote>(StringComparer.OrdinalIgnoreCase);
            decimal gplBuy = 0m, gplSell = 0m;

            foreach (var prop in doc.RootElement.EnumerateObject())
            {
                if (prop.Value.ValueKind != JsonValueKind.Object) continue;

                if (!TryParseBuySell(prop.Value, out var buy, out var sell) || buy <= 0m || sell <= 0m)
                    continue;

                if (sell < buy) (buy, sell) = (sell, buy);

                if (prop.Name.Equals("GPL", StringComparison.OrdinalIgnoreCase))
                {
                    gplBuy = buy;
                    gplSell = sell;
                    continue;
                }

                if (DirectCodeMap.TryGetValue(prop.Name, out var internalCode))
                {
                    result[internalCode] = new RawRateQuote(internalCode, buy, sell);
                }
            }

            // Eski sarrafiye & 8 ayar & parite/ons değerlerini canlı Truncgil kurlarından türet
            if (result.TryGetValue("CEYREK_YENI", out var cy))
                result.TryAdd("CEYREK_ESKI", new RawRateQuote("CEYREK_ESKI", cy.RawBuy, Math.Max(cy.RawBuy, cy.RawSell - 15m)));
            if (result.TryGetValue("YARIM_YENI", out var yy))
                result.TryAdd("YARIM_ESKI", new RawRateQuote("YARIM_ESKI", yy.RawBuy, Math.Max(yy.RawBuy, yy.RawSell - 30m)));
            if (result.TryGetValue("TAM_YENI", out var ty))
                result.TryAdd("TAM_ESKI", new RawRateQuote("TAM_ESKI", ty.RawBuy, Math.Max(ty.RawBuy, ty.RawSell - 50m)));

            if (result.TryGetValue("HAS", out var has))
                result.TryAdd("AYAR_8", new RawRateQuote("AYAR_8", Math.Round(has.RawBuy * 0.300m, 2), Math.Round(has.RawSell * 0.337m, 2)));

            if (result.TryGetValue("USD_TRY", out var usd) && usd.RawBuy > 0m && usd.RawSell > 0m)
            {
                if (result.TryGetValue("EUR_TRY", out var eur))
                {
                    var pBuy = Math.Round(eur.RawBuy / usd.RawSell, 4);
                    var pSell = Math.Round(eur.RawSell / usd.RawBuy, 4);
                    if (pSell < pBuy) pSell = pBuy;
                    result["EUR_USD"] = new RawRateQuote("EUR_USD", pBuy, pSell);
                }

                if (result.TryGetValue("HAS", out var hasQuote))
                {
                    var ozBuy = Math.Round(hasQuote.RawBuy * 31.1034768m / usd.RawSell, 2);
                    var ozSell = Math.Round(hasQuote.RawSell * 31.1034768m / usd.RawBuy, 2);
                    if (ozSell < ozBuy) ozSell = ozBuy;
                    result["ONS_ALTIN"] = new RawRateQuote("ONS_ALTIN", ozBuy, ozSell);
                }

                if (result.TryGetValue("GRAM_GUMUS", out var agQuote))
                {
                    var ozBuy = Math.Round(agQuote.RawBuy * 31.1034768m / usd.RawSell, 2);
                    var ozSell = Math.Round(agQuote.RawSell * 31.1034768m / usd.RawBuy, 2);
                    if (ozSell < ozBuy) ozSell = ozBuy;
                    result["ONS_GUMUS"] = new RawRateQuote("ONS_GUMUS", ozBuy, ozSell);
                }

                if (gplBuy > 0m && gplSell > 0m)
                {
                    var pBuy = Math.Round(gplBuy * 31.1034768m / usd.RawSell, 2);
                    var pSell = Math.Round(gplSell * 31.1034768m / usd.RawBuy, 2);
                    if (pSell < pBuy) pSell = pBuy;
                    result["PLATIN"] = new RawRateQuote("PLATIN", pBuy, pSell);
                }
            }

            return result.Count >= 10 ? result : null;
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            _logger.LogWarning("Truncgil timed out after {TimeoutMs}ms.", source.TimeoutMs);
            return null;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Truncgil provider failed.");
            return null;
        }
    }

    private static bool TryParseBuySell(JsonElement element, out decimal buy, out decimal sell)
    {
        buy = 0m;
        sell = 0m;

        if (!element.TryGetProperty("Buying", out var buyEl) || !element.TryGetProperty("Selling", out var sellEl))
            return false;

        return TryParseNumber(buyEl, out buy) && TryParseNumber(sellEl, out sell);
    }

    private static bool TryParseNumber(JsonElement el, out decimal value)
    {
        value = 0m;
        if (el.ValueKind == JsonValueKind.Number)
            return el.TryGetDecimal(out value);

        if (el.ValueKind == JsonValueKind.String)
        {
            var s = el.GetString()?.Trim();
            if (string.IsNullOrEmpty(s)) return false;
            return decimal.TryParse(s, NumberStyles.Any, CultureInfo.InvariantCulture, out value);
        }

        return false;
    }
}
