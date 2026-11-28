using KuyumcuKur.Api.Data;
using KuyumcuKur.Api.Dtos;
using KuyumcuKur.Api.Models;

namespace KuyumcuKur.Api.Services;

/// <summary>
/// En son çare Canlı Piyasa Simülasyon Sağlayıcısı.
/// Yalnızca internet tamamen kesikse (tüm 3 gerçek kaynak başarısızsa) veya
/// Yönetim Panelinden manuel açıldığında devreye girer.
/// Gerçek kurlar geldikçe baz fiyatları da otomatik güncel seviyeye senkronize eder.
/// </summary>
public sealed class LiveSimulationProvider : IRateProvider
{
    private readonly object _lock = new();
    private readonly Random _random = new();
    private readonly Dictionary<string, (decimal Buy, decimal Sell, decimal BaseBuy, decimal BaseSell, int Decimals)> _state;

    public LiveSimulationProvider()
    {
        _state = DbSeeder.InitialSpecs.ToDictionary(
            s => s.Code,
            s => (s.BaseRawBuy, s.BaseRawSell, s.BaseRawBuy, s.BaseRawSell, s.DecimalPlaces),
            StringComparer.OrdinalIgnoreCase);
    }

    public string ProviderKey => "SIMULATION";
    public bool IsSimulation => true;

    public bool Matches(DataSource source) =>
        source.EndpointUrl.StartsWith("internal://", StringComparison.OrdinalIgnoreCase) ||
        source.Name.Contains("Simülasyon", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Gerçek veri sağlayıcılarından gelen son geçerli kurları simülatör bazına senkronize eder.
    /// </summary>
    public void SyncBaselineFromRealQuotes(Dictionary<string, RawRateQuote> realQuotes)
    {
        lock (_lock)
        {
            foreach (var (code, quote) in realQuotes)
            {
                if (quote.RawBuy <= 0m || quote.RawSell <= 0m || quote.RawBuy > quote.RawSell) continue;
                if (_state.TryGetValue(code, out var existing))
                {
                    _state[code] = (quote.RawBuy, quote.RawSell, quote.RawBuy, quote.RawSell, existing.Decimals);
                }
            }
        }
    }

    public Task<Dictionary<string, RawRateQuote>?> FetchRatesAsync(DataSource source, CancellationToken cancellationToken)
    {
        lock (_lock)
        {
            var result = new Dictionary<string, RawRateQuote>(StringComparer.OrdinalIgnoreCase);

            var goldMacroShock = NextNormalApprox() * 0.00065m;
            var usdMacroShock = NextNormalApprox() * 0.00030m;
            var eurUsdShock = NextNormalApprox() * 0.00025m;
            var silverMacroShock = goldMacroShock * 1.10m + NextNormalApprox() * 0.0005m;
            var platinShock = goldMacroShock * 0.75m + NextNormalApprox() * 0.0005m;

            foreach (var code in _state.Keys.ToList())
            {
                var entry = _state[code];

                if (_random.NextDouble() < 0.22)
                {
                    result[code] = new RawRateQuote(code, entry.Buy, entry.Sell);
                    continue;
                }

                decimal shock = code switch
                {
                    "ONS_ALTIN" => goldMacroShock + NextNormalApprox() * 0.0002m,
                    "ONS_GUMUS" => silverMacroShock,
                    "GRAM_GUMUS" => silverMacroShock + usdMacroShock * 0.7m,
                    "PLATIN" => platinShock,
                    "USD_TRY" => usdMacroShock + NextNormalApprox() * 0.00015m,
                    "EUR_TRY" => usdMacroShock + eurUsdShock + NextNormalApprox() * 0.00015m,
                    "GBP_TRY" => usdMacroShock + eurUsdShock * 0.85m + NextNormalApprox() * 0.0002m,
                    "CHF_TRY" => usdMacroShock + eurUsdShock * 0.90m + NextNormalApprox() * 0.0002m,
                    "SAR_TRY" => usdMacroShock + NextNormalApprox() * 0.00012m,
                    "EUR_USD" => eurUsdShock,
                    _ => goldMacroShock + usdMacroShock * 0.85m + NextNormalApprox() * 0.00020m
                };

                var deviation = entry.BaseBuy > 0 ? (entry.Buy - entry.BaseBuy) / entry.BaseBuy : 0m;
                var meanRevert = -deviation * 0.015m;

                var factor = 1m + shock + meanRevert;
                var spreadRatio = entry.BaseBuy > 0 ? (entry.BaseSell - entry.BaseBuy) / entry.BaseBuy : 0.005m;
                var spreadJitter = 1m + NextNormalApprox() * 0.02m;
                var effectiveSpread = Math.Max(0.0005m, spreadRatio * spreadJitter);

                var precision = Math.Clamp(entry.Decimals + 1, 2, 5);
                var newBuy = Math.Round(entry.Buy * factor, precision, MidpointRounding.AwayFromZero);
                var newSell = Math.Round(newBuy * (1m + effectiveSpread), precision, MidpointRounding.AwayFromZero);

                if (newBuy <= 0m) newBuy = entry.BaseBuy;
                if (newSell <= newBuy) newSell = newBuy + (decimal)Math.Pow(10, -Math.Min(entry.Decimals, 4));

                _state[code] = (newBuy, newSell, entry.BaseBuy, entry.BaseSell, entry.Decimals);
                result[code] = new RawRateQuote(code, newBuy, newSell);
            }

            return Task.FromResult<Dictionary<string, RawRateQuote>?>(result);
        }
    }

    private decimal NextNormalApprox()
    {
        double u = (_random.NextDouble() + _random.NextDouble() + _random.NextDouble()) - 1.5;
        return (decimal)u;
    }
}
