using System.Globalization;
using System.Text.Json;
using KuyumcuKur.Api.Dtos;
using KuyumcuKur.Api.Models;

namespace KuyumcuKur.Api.Services;

public sealed class HaremAltinProvider : IRateProvider
{
    private const string ChromeUserAgent =
        "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.0.0 Safari/537.36";

    private readonly IHttpClientFactory _httpClientFactory;
    private readonly ILogger<HaremAltinProvider> _logger;

    private static readonly Dictionary<string, string> CodeMap = new(StringComparer.OrdinalIgnoreCase)
    {
        ["ALTIN"] = "HAS",
        ["KULCEALTIN"] = "GRAM_ALTIN",
        ["GRAMALTIN"] = "GRAM_ALTIN",
        ["ONS"] = "ONS_ALTIN",
        ["GUMUSTRY"] = "GRAM_GUMUS",
        ["GUMUS"] = "GRAM_GUMUS",
        ["XAGUSD"] = "ONS_GUMUS",
        ["XPTUSD"] = "PLATIN",
        ["PLATIN"] = "PLATIN",
        ["CEYREK_YENI"] = "CEYREK_YENI",
        ["CEYREK_ESKI"] = "CEYREK_ESKI",
        ["YARIM_YENI"] = "YARIM_YENI",
        ["YARIM_ESKI"] = "YARIM_ESKI",
        ["TEK_YENI"] = "TAM_YENI",
        ["TEK_ESKI"] = "TAM_ESKI",
        ["ATA_YENI"] = "CUMHURIYET",
        ["ATA_ESKI"] = "CUMHURIYET",
        ["GREMSE_YENI"] = "GREMSE",
        ["GREMESE_YENI"] = "GREMSE",
        ["ATA5_YENI"] = "RESAT",
        ["RESAT"] = "RESAT",
        ["AYAR22"] = "AYAR_22",
        ["AYAR18"] = "AYAR_18",
        ["AYAR14"] = "AYAR_14",
        ["AYAR8"] = "AYAR_8",
        ["USDTRY"] = "USD_TRY",
        ["EURTRY"] = "EUR_TRY",
        ["GBPTRY"] = "GBP_TRY",
        ["CHFTRY"] = "CHF_TRY",
        ["SARTRY"] = "SAR_TRY",
        ["EURUSD"] = "EUR_USD"
    };

    public HaremAltinProvider(IHttpClientFactory httpClientFactory, ILogger<HaremAltinProvider> logger)
    {
        _httpClientFactory = httpClientFactory;
        _logger = logger;
    }

    public string ProviderKey => "HAREM";
    public bool IsSimulation => false;

    public bool Matches(DataSource source) =>
        source.EndpointUrl.Contains("haremaltin", StringComparison.OrdinalIgnoreCase) ||
        source.Name.Contains("Harem", StringComparison.OrdinalIgnoreCase);

    public async Task<Dictionary<string, RawRateQuote>?> FetchRatesAsync(DataSource source, CancellationToken cancellationToken)
    {
        var endpoint = string.IsNullOrWhiteSpace(source.EndpointUrl)
            ? "https://www.haremaltin.com/ajax/all_prices"
            : source.EndpointUrl;

        var content = await TryFetchPayloadAsync(endpoint, HttpMethod.Post, source.TimeoutMs, cancellationToken)
                      ?? await TryFetchPayloadAsync(endpoint, HttpMethod.Get, source.TimeoutMs, cancellationToken);

        if (string.IsNullOrWhiteSpace(content))
            return null;

        try
        {
            var trimmed = content.TrimStart();
            if (!trimmed.StartsWith('{') && !trimmed.StartsWith('['))
            {
                _logger.LogWarning("HaremAltin returned non-JSON payload.");
                return null;
            }

            using var doc = JsonDocument.Parse(content);
            var root = doc.RootElement;
            var container = root.ValueKind == JsonValueKind.Object &&
                            root.TryGetProperty("data", out var dataEl) &&
                            dataEl.ValueKind == JsonValueKind.Object
                ? dataEl
                : root;

            if (container.ValueKind != JsonValueKind.Object)
                return null;

            var result = new Dictionary<string, RawRateQuote>(StringComparer.OrdinalIgnoreCase);

            foreach (var prop in container.EnumerateObject())
            {
                if (!CodeMap.TryGetValue(prop.Name, out var internalCode))
                    continue;

                if (TryParseBuySell(prop.Value, out var buy, out var sell) && buy > 0m && sell > 0m)
                {
                    if (sell < buy) (buy, sell) = (sell, buy);
                    result[internalCode] = new RawRateQuote(internalCode, buy, sell);
                }
            }

            FillDerivedItems(result);
            return result.Count >= 5 ? result : null;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "HaremAltin JSON parse failed.");
            return null;
        }
    }

    private async Task<string?> TryFetchPayloadAsync(
        string url,
        HttpMethod method,
        int timeoutMs,
        CancellationToken cancellationToken)
    {
        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeoutCts.CancelAfter(TimeSpan.FromMilliseconds(Math.Max(1000, timeoutMs)));

        try
        {
            var client = _httpClientFactory.CreateClient("ExternalRateProviders");
            using var request = new HttpRequestMessage(method, url);
            request.Headers.Remove("User-Agent");
            request.Headers.TryAddWithoutValidation("User-Agent", ChromeUserAgent);
            request.Headers.TryAddWithoutValidation("Referer", "https://www.haremaltin.com/");
            request.Headers.TryAddWithoutValidation("X-Requested-With", "XMLHttpRequest");
            request.Headers.TryAddWithoutValidation("Accept", "application/json, text/javascript, */*; q=0.01");

            if (method == HttpMethod.Post)
            {
                request.Content = new FormUrlEncodedContent(new[]
                {
                    new KeyValuePair<string, string>("dil_kodu", "tr")
                });
            }

            using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, timeoutCts.Token);
            if (!response.IsSuccessStatusCode)
            {
                _logger.LogWarning("HaremAltin {Method} {Url} returned HTTP {StatusCode}.", method, url, (int)response.StatusCode);
                return null;
            }

            return await response.Content.ReadAsStringAsync(timeoutCts.Token);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            _logger.LogWarning("HaremAltin {Method} timed out after {TimeoutMs}ms.", method, timeoutMs);
            return null;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "HaremAltin {Method} request failed.", method);
            return null;
        }
    }

    private static void FillDerivedItems(Dictionary<string, RawRateQuote> result)
    {
        if (result.TryGetValue("HAS", out var has))
        {
            result.TryAdd("GRAM_ALTIN", new RawRateQuote("GRAM_ALTIN", has.RawBuy * 0.997m, has.RawSell * 1.005m));
            result.TryAdd("AYAR_22", new RawRateQuote("AYAR_22", has.RawBuy * 0.912m, has.RawSell * 0.968m));
            result.TryAdd("AYAR_18", new RawRateQuote("AYAR_18", has.RawBuy * 0.690m, has.RawSell * 0.750m));
            result.TryAdd("AYAR_14", new RawRateQuote("AYAR_14", has.RawBuy * 0.565m, has.RawSell * 0.585m));
            result.TryAdd("AYAR_8", new RawRateQuote("AYAR_8", has.RawBuy * 0.300m, has.RawSell * 0.337m));
        }

        if (result.TryGetValue("USD_TRY", out var usd) && usd.RawBuy > 0m && usd.RawSell > 0m)
        {
            if (!result.ContainsKey("EUR_USD") && result.TryGetValue("EUR_TRY", out var eur))
            {
                var pBuy = Math.Round(eur.RawBuy / usd.RawSell, 4);
                var pSell = Math.Round(eur.RawSell / usd.RawBuy, 4);
                if (pSell < pBuy) pSell = pBuy;
                result["EUR_USD"] = new RawRateQuote("EUR_USD", pBuy, pSell);
            }

            if (!result.ContainsKey("ONS_GUMUS") && result.TryGetValue("GRAM_GUMUS", out var ag))
            {
                var ozBuy = Math.Round(ag.RawBuy * 31.1034768m / usd.RawSell, 2);
                var ozSell = Math.Round(ag.RawSell * 31.1034768m / usd.RawBuy, 2);
                if (ozSell < ozBuy) ozSell = ozBuy;
                result["ONS_GUMUS"] = new RawRateQuote("ONS_GUMUS", ozBuy, ozSell);
            }
        }

        if (!result.ContainsKey("PLATIN") && result.TryGetValue("ONS_ALTIN", out var ons))
        {
            result["PLATIN"] = new RawRateQuote("PLATIN", Math.Round(ons.RawBuy * 0.363m, 2), Math.Round(ons.RawSell * 0.366m, 2));
        }
    }

    private static bool TryParseBuySell(JsonElement element, out decimal buy, out decimal sell)
    {
        buy = 0m;
        sell = 0m;
        if (element.ValueKind != JsonValueKind.Object) return false;

        var hasBuy = element.TryGetProperty("alis", out var buyEl) || element.TryGetProperty("Alis", out buyEl);
        var hasSell = element.TryGetProperty("satis", out var sellEl) || element.TryGetProperty("Satis", out sellEl);
        if (!hasBuy || !hasSell) return false;

        return TryParseFlexibleDecimal(buyEl, out buy) && TryParseFlexibleDecimal(sellEl, out sell);
    }

    private static bool TryParseFlexibleDecimal(JsonElement el, out decimal value)
    {
        value = 0m;
        if (el.ValueKind == JsonValueKind.Number)
            return el.TryGetDecimal(out value);

        if (el.ValueKind != JsonValueKind.String)
            return false;

        var raw = el.GetString()?.Trim();
        if (string.IsNullOrEmpty(raw)) return false;

        // If string contains comma (e.g. "3.654,14" or "50,72"), parse as tr-TR
        if (raw.Contains(','))
        {
            return decimal.TryParse(raw, NumberStyles.Number, CultureInfo.GetCultureInfo("tr-TR"), out value);
        }

        // If invariant decimal (e.g. "50.7200" or "3042.50")
        return decimal.TryParse(raw, NumberStyles.Number, CultureInfo.InvariantCulture, out value);
    }
}
