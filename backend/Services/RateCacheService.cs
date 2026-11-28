using KuyumcuKur.Api.Data;
using KuyumcuKur.Api.Dtos;
using KuyumcuKur.Api.Hubs;
using KuyumcuKur.Api.Models;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;

namespace KuyumcuKur.Api.Services;

public sealed class RateCacheService
{
    private const string AllRatesCacheKey = "live_rates_all";
    private const string RateMapCacheKey = "live_rates_by_code";

    private readonly IMemoryCache _memoryCache;
    private readonly IHubContext<RatesHub> _hubContext;
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly RateCalculationService _calculator;
    private readonly RateEngineState _engineState;
    private readonly ILogger<RateCacheService> _logger;
    private readonly SemaphoreSlim _loadLock = new(1, 1);

    public RateCacheService(
        IMemoryCache memoryCache,
        IHubContext<RatesHub> hubContext,
        IServiceScopeFactory scopeFactory,
        RateCalculationService calculator,
        RateEngineState engineState,
        ILogger<RateCacheService> logger)
    {
        _memoryCache = memoryCache;
        _hubContext = hubContext;
        _scopeFactory = scopeFactory;
        _calculator = calculator;
        _engineState = engineState;
        _logger = logger;
    }

    public IReadOnlyList<LiveRateDto> GetAllRates()
    {
        if (_memoryCache.TryGetValue<IReadOnlyList<LiveRateDto>>(AllRatesCacheKey, out var cached) && cached is not null)
            return cached;

        return Array.Empty<LiveRateDto>();
    }

    public LiveRateDto? GetRateByCode(string code)
    {
        if (string.IsNullOrWhiteSpace(code)) return null;

        if (_memoryCache.TryGetValue<Dictionary<string, LiveRateDto>>(RateMapCacheKey, out var map) &&
            map is not null &&
            map.TryGetValue(code.Trim(), out var rate))
        {
            return rate;
        }

        return null;
    }

    public async Task EnsureLoadedAsync(CancellationToken cancellationToken = default)
    {
        if (_memoryCache.TryGetValue<IReadOnlyList<LiveRateDto>>(AllRatesCacheKey, out var cached) &&
            cached is { Count: > 0 })
        {
            return;
        }

        await _loadLock.WaitAsync(cancellationToken);
        try
        {
            if (_memoryCache.TryGetValue<IReadOnlyList<LiveRateDto>>(AllRatesCacheKey, out cached) &&
                cached is { Count: > 0 })
            {
                return;
            }

            await ReloadFromDatabaseInternalAsync(cancellationToken);
        }
        finally
        {
            _loadLock.Release();
        }
    }

    public void SetCache(IReadOnlyList<LiveRateDto> allRates)
    {
        var sorted = allRates.OrderBy(r => r.SortOrder).ThenBy(r => r.ItemId).ToList();
        var map = sorted.ToDictionary(r => r.Code, r => r, StringComparer.OrdinalIgnoreCase);

        var options = new MemoryCacheEntryOptions
        {
            Priority = CacheItemPriority.NeverRemove
        };

        _memoryCache.Set(AllRatesCacheKey, (IReadOnlyList<LiveRateDto>)sorted, options);
        _memoryCache.Set(RateMapCacheKey, map, options);
    }

    public async Task UpdateCacheAndBroadcastAsync(
        List<LiveRateDto> allRates,
        List<LiveRateDto> changedRates,
        bool isFullSnapshot = false,
        bool sendHeartbeatIfEmpty = false,
        CancellationToken cancellationToken = default)
    {
        SetCache(allRates);

        if (!isFullSnapshot && changedRates.Count == 0 && !sendHeartbeatIfEmpty)
            return;

        var payload = new RateUpdateEnvelopeDto
        {
            ActiveSourceName = _engineState.ActiveSourceName,
            IsSimulationActive = _engineState.IsSimulationCurrentlyActive,
            IsFullSnapshot = isFullSnapshot,
            ServerTimeUtc = DateTime.UtcNow,
            Rates = isFullSnapshot ? allRates : changedRates
        };

        await _hubContext.Clients.All.SendAsync("ReceiveRateUpdates", payload, cancellationToken);
    }

    /// <summary>
    /// Admin panelinden marj veya vitrin ayarı kaydedildiğinde 3 sn beklemeden
    /// veritabanını, IMemoryCache'i günceller ve SignalR ile tüm ekranlara anında yayınlar.
    /// </summary>
    public async Task<List<LiveRateDto>> RecalculateAndBroadcastForItemsAsync(
        IReadOnlyCollection<int> itemIds,
        CancellationToken cancellationToken = default)
    {
        using var scope = _scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        var items = await db.MarketItems
            .Include(m => m.MarginRule)
            .Include(m => m.CurrentRate)
            .ThenInclude(r => r!.DataSource)
            .Where(m => m.IsActive)
            .OrderBy(m => m.SortOrder)
            .ToListAsync(cancellationToken);

        var targetSet = itemIds.ToHashSet();
        var now = DateTime.UtcNow;
        var changedDtos = new List<LiveRateDto>();
        var allDtos = new List<LiveRateDto>(items.Count);

        foreach (var item in items)
        {
            var current = item.CurrentRate;
            if (current is null) continue;

            if (targetSet.Contains(item.Id))
            {
                var prevBuy = current.FinalBuy;
                var prevSell = current.FinalSell;

                var (finalBuy, finalSell) = _calculator.ApplyMarginRule(
                    current.RawBuy,
                    current.RawSell,
                    item.MarginRule,
                    item.DecimalPlaces);

                current.FinalBuy = finalBuy;
                current.FinalSell = finalSell;
                current.DailyHigh = Math.Max(current.DailyHigh, finalSell);
                current.DailyLow = current.DailyLow > 0 ? Math.Min(current.DailyLow, finalBuy) : finalBuy;
                current.ChangePct = _calculator.ComputeChangePercent(finalSell, current.OpenPrice);
                current.Direction = _calculator.ComputeDirection(finalBuy, finalSell, prevBuy, prevSell);
                current.UpdatedAt = now;

                var dto = MapToDto(item, current);
                changedDtos.Add(dto);
                allDtos.Add(dto);
            }
            else
            {
                allDtos.Add(MapToDto(item, current));
            }
        }

        await db.SaveChangesAsync(cancellationToken);

        await UpdateCacheAndBroadcastAsync(allDtos, changedDtos, isFullSnapshot: false, sendHeartbeatIfEmpty: false, cancellationToken: cancellationToken);
        _logger.LogInformation("Admin margin/vitrin change recalculated and broadcast immediately for {Count} item(s).", changedDtos.Count);

        return changedDtos;
    }

    private async Task ReloadFromDatabaseInternalAsync(CancellationToken cancellationToken)
    {
        using var scope = _scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        var items = await db.MarketItems
            .AsNoTracking()
            .Include(m => m.CurrentRate)
            .ThenInclude(r => r!.DataSource)
            .Where(m => m.IsActive && m.CurrentRate != null)
            .OrderBy(m => m.SortOrder)
            .ToListAsync(cancellationToken);

        var dtos = items.Select(m => MapToDto(m, m.CurrentRate!)).ToList();
        SetCache(dtos);
    }

    public static LiveRateDto MapToDto(MarketItem item, CurrentRate rate) => new()
    {
        ItemId = item.Id,
        Code = item.Code,
        Name = item.Name,
        Category = item.Category,
        DecimalPlaces = item.DecimalPlaces,
        IsVitrin = item.IsVitrin,
        IsActive = item.IsActive,
        SortOrder = item.SortOrder,
        SourceId = rate.SourceId,
        SourceName = rate.DataSource?.Name ?? "Bilinmiyor",
        RawBuy = rate.RawBuy,
        RawSell = rate.RawSell,
        FinalBuy = rate.FinalBuy,
        FinalSell = rate.FinalSell,
        OpenPrice = rate.OpenPrice,
        DailyHigh = rate.DailyHigh,
        DailyLow = rate.DailyLow,
        ChangePct = rate.ChangePct,
        Direction = rate.Direction,
        UpdatedAt = rate.UpdatedAt
    };
}
