using KuyumcuKur.Api.Data;
using KuyumcuKur.Api.Dtos;
using KuyumcuKur.Api.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace KuyumcuKur.Api.Controllers;

[ApiController]
[Route("api/rates")]
public sealed class RatesController : ControllerBase
{
    private readonly RateCacheService _cacheService;
    private readonly RateEngineState _engineState;
    private readonly AppDbContext _db;

    public RatesController(
        RateCacheService cacheService,
        RateEngineState engineState,
        AppDbContext db)
    {
        _cacheService = cacheService;
        _engineState = engineState;
        _db = db;
    }

    /// <summary>
    /// Ön muhasebe / satış modülleri ve ekranlar için anlık tüm canlı kurlar (IMemoryCache).
    /// </summary>
    [HttpGet("live")]
    public async Task<ActionResult<RateUpdateEnvelopeDto>> GetLiveRates(CancellationToken cancellationToken)
    {
        await _cacheService.EnsureLoadedAsync(cancellationToken);
        var rates = _cacheService.GetAllRates();

        return Ok(new RateUpdateEnvelopeDto
        {
            ActiveSourceName = _engineState.ActiveSourceName,
            IsSimulationActive = _engineState.IsSimulationCurrentlyActive,
            IsFullSnapshot = true,
            ServerTimeUtc = DateTime.UtcNow,
            Rates = rates.ToList()
        });
    }

    /// <summary>
    /// Tekil kalem kodu ile canlı kur sorgulama (örn: /api/rates/HAS veya /api/rates/USD_TRY).
    /// </summary>
    [HttpGet("{code}")]
    public async Task<ActionResult<LiveRateDto>> GetRateByCode(string code, CancellationToken cancellationToken)
    {
        await _cacheService.EnsureLoadedAsync(cancellationToken);
        var rate = _cacheService.GetRateByCode(code);
        if (rate is null)
        {
            return NotFound(new { message = $"'{code}' kodlu kalem bulunamadı." });
        }

        return Ok(rate);
    }

    /// <summary>
    /// Grafik analiz ekranı için geçmiş kur verileri ve dönem özet istatistikleri.
    /// range: 1h, 24h, 7d, 30d
    /// </summary>
    [HttpGet("{code}/history")]
    public async Task<ActionResult<RateHistoryResponseDto>> GetRateHistory(
        string code,
        [FromQuery] string range = "24h",
        CancellationToken cancellationToken = default)
    {
        var normalizedCode = code.Trim().ToUpperInvariant();
        var item = await _db.MarketItems
            .AsNoTracking()
            .FirstOrDefaultAsync(m => m.Code.ToUpper() == normalizedCode, cancellationToken);

        if (item is null)
        {
            return NotFound(new { message = $"'{code}' kodlu kalem bulunamadı." });
        }

        var normalizedRange = (range ?? "24h").Trim().ToLowerInvariant();
        var now = DateTime.UtcNow;
        var since = normalizedRange switch
        {
            "1h" => now.AddHours(-1),
            "24h" => now.AddHours(-24),
            "7d" => now.AddDays(-7),
            "30d" => now.AddDays(-30),
            _ => now.AddHours(-24)
        };

        var points = await _db.PriceHistories
            .AsNoTracking()
            .Where(h => h.ItemId == item.Id && h.RecordedAt >= since)
            .OrderBy(h => h.RecordedAt)
            .Select(h => new PriceHistoryPointDto
            {
                RecordedAt = h.RecordedAt,
                FinalBuy = h.FinalBuy,
                FinalSell = h.FinalSell
            })
            .ToListAsync(cancellationToken);

        // Include current live point as the rightmost latest data point if newer
        var live = _cacheService.GetRateByCode(item.Code);
        if (live is not null && (points.Count == 0 || live.UpdatedAt > points[^1].RecordedAt.AddSeconds(15)))
        {
            points.Add(new PriceHistoryPointDto
            {
                RecordedAt = live.UpdatedAt,
                FinalBuy = live.FinalBuy,
                FinalSell = live.FinalSell
            });
        }

        // Downsample very large histories gently so Recharts renders smoothly (~180 points max)
        if (points.Count > 200)
        {
            var step = (double)(points.Count - 1) / 180.0;
            var sampled = new List<PriceHistoryPointDto>(181);
            for (int i = 0; i < 180; i++)
            {
                sampled.Add(points[(int)Math.Round(i * step)]);
            }
            sampled.Add(points[^1]);
            points = sampled;
        }

        var summary = new RateHistorySummaryDto();
        if (points.Count > 0)
        {
            var decimals = Math.Clamp(item.DecimalPlaces, 0, 4);
            summary.PeriodHigh = Math.Round(points.Max(p => p.FinalSell), decimals);
            summary.PeriodLow = Math.Round(points.Min(p => p.FinalBuy), decimals);
            summary.AverageBuy = Math.Round(points.Average(p => p.FinalBuy), decimals);
            summary.AverageSell = Math.Round(points.Average(p => p.FinalSell), decimals);
            summary.FirstSell = points[0].FinalSell;
            summary.LastSell = points[^1].FinalSell;
            summary.ChangePercent = summary.FirstSell > 0m
                ? Math.Round(((summary.LastSell - summary.FirstSell) / summary.FirstSell) * 100m, 2)
                : 0m;
        }

        return Ok(new RateHistoryResponseDto
        {
            Code = item.Code,
            Name = item.Name,
            Category = item.Category,
            DecimalPlaces = item.DecimalPlaces,
            Range = normalizedRange,
            Summary = summary,
            Points = points
        });
    }
}
