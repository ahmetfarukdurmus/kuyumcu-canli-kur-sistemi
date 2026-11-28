using KuyumcuKur.Api.Data;
using KuyumcuKur.Api.Dtos;
using KuyumcuKur.Api.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace KuyumcuKur.Api.Services;

public sealed class MarketRateBackgroundService : BackgroundService
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly IReadOnlyList<IRateProvider> _providers;
    private readonly LiveSimulationProvider _simulationProvider;
    private readonly RateCalculationService _calculator;
    private readonly RateCacheService _cacheService;
    private readonly RateEngineState _engineState;
    private readonly RateEngineOptions _options;
    private readonly ILogger<MarketRateBackgroundService> _logger;

    private readonly SemaphoreSlim _semaphore = new(1, 1);
    private DateTime _lastHistorySavedUtc = DateTime.UtcNow;

    public MarketRateBackgroundService(
        IServiceScopeFactory scopeFactory,
        IEnumerable<IRateProvider> providers,
        LiveSimulationProvider simulationProvider,
        RateCalculationService calculator,
        RateCacheService cacheService,
        RateEngineState engineState,
        IOptions<RateEngineOptions> options,
        ILogger<MarketRateBackgroundService> logger)
    {
        _scopeFactory = scopeFactory;
        _providers = providers.ToList();
        _simulationProvider = simulationProvider;
        _calculator = calculator;
        _cacheService = cacheService;
        _engineState = engineState;
        _options = options.Value;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await _cacheService.EnsureLoadedAsync(stoppingToken);

        var intervalSeconds = Math.Max(1, _options.PollingIntervalSeconds);
        _logger.LogInformation("MarketRateBackgroundService started. Polling interval: {Seconds}s", intervalSeconds);

        // İlk döngüyü hemen çalıştır
        await TryExecuteCycleAsync(stoppingToken);

        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(intervalSeconds));
        while (!stoppingToken.IsCancellationRequested && await timer.WaitForNextTickAsync(stoppingToken))
        {
            await TryExecuteCycleAsync(stoppingToken);
        }
    }

    private async Task TryExecuteCycleAsync(CancellationToken stoppingToken)
    {
        // SemaphoreSlim(1,1): önceki istek bitmeden yeni turun çakışmasını engelle
        if (!await _semaphore.WaitAsync(0, stoppingToken))
        {
            _logger.LogDebug("Previous polling cycle still running; skipping tick to prevent overlap.");
            return;
        }

        try
        {
            await RunCycleCoreAsync(stoppingToken);
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // Normal graceful shutdown
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Unhandled error inside 3-second market rate cycle.");
        }
        finally
        {
            _semaphore.Release();
        }
    }

    private async Task RunCycleCoreAsync(CancellationToken stoppingToken)
    {
        using var scope = _scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        var sources = await db.DataSources
            .OrderBy(s => s.Priority)
            .ToListAsync(stoppingToken);

        if (sources.Count == 0)
            return;

        var (selectedSource, rawQuotes, isSelectedSimulation) =
            await FetchFromSourcesWithCircuitBreakerAsync(sources, stoppingToken);

        if (selectedSource is null || rawQuotes is null || rawQuotes.Count == 0)
        {
            await db.SaveChangesAsync(stoppingToken);
            return;
        }

        // Gerçek kaynak geldiğinde yedek simülatörün taban fiyatını da güncel tut
        if (!isSelectedSimulation)
        {
            _simulationProvider.SyncBaselineFromRealQuotes(rawQuotes);
        }

        Dictionary<string, RawRateQuote>? backupQuotes = null;
        bool backupAttempted = false;

        var simSourceIds = sources
            .Where(s => FindProvider(s)?.IsSimulation == true)
            .Select(s => s.Id)
            .ToHashSet();

        var items = await db.MarketItems
            .Include(m => m.MarginRule)
            .Include(m => m.CurrentRate)
            .Where(m => m.IsActive)
            .OrderBy(m => m.SortOrder)
            .ToListAsync(stoppingToken);

        var now = DateTime.UtcNow;
        var turkeyNowDate = now.AddHours(3).Date;

        var allDtos = new List<LiveRateDto>(items.Count);
        var changedDtos = new List<LiveRateDto>();
        var shouldSaveHistory = (now - _lastHistorySavedUtc).TotalSeconds >= _options.HistorySnapshotIntervalSeconds;
        var historyBatch = shouldSaveHistory ? new List<PriceHistory>(items.Count) : null;

        foreach (var item in items)
        {
            var current = item.CurrentRate;
            var hasQuote = rawQuotes.TryGetValue(item.Code, out var rawQuote);

            if (hasQuote && _calculator.IsValidRawQuote(rawQuote))
            {
                bool transitioningFromSimToReal = current is not null &&
                                                  simSourceIds.Contains(current.SourceId) &&
                                                  !isSelectedSimulation;

                // Anomali filtresi: yalnızca gerçek -> gerçek akışta %15 üzeri sıçrama olursa yedek kaynaktan teyit iste
                // İlk açılışta veya simülasyondan gerçek kaynağa geçerken gerçek veriyi engelleme!
                bool acceptQuote = true;
                if (current is not null &&
                    !transitioningFromSimToReal &&
                    _calculator.IsAnomalousJump(rawQuote!, current.RawBuy, current.RawSell, _options.AnomalyJumpThresholdPercent))
                {
                    if (!backupAttempted)
                    {
                        backupAttempted = true;
                        backupQuotes = await FetchBackupConfirmationQuotesAsync(sources, selectedSource.Id, stoppingToken);
                    }

                    RawRateQuote? backupQuote = null;
                    backupQuotes?.TryGetValue(item.Code, out backupQuote);

                    if (!_calculator.IsConfirmedByBackup(rawQuote!, backupQuote))
                    {
                        _logger.LogWarning(
                            "Anomaly filter rejected sudden >{Threshold}% jump on {Code}: prev=({PrevBuy}/{PrevSell}), new=({NewBuy}/{NewSell}). Keeping previous valid price.",
                            _options.AnomalyJumpThresholdPercent,
                            item.Code,
                            current.RawBuy,
                            current.RawSell,
                            rawQuote!.RawBuy,
                            rawQuote.RawSell);
                        acceptQuote = false;
                    }
                }

                if (acceptQuote)
                {
                    var (finalBuy, finalSell) = _calculator.ApplyMarginRule(
                        rawQuote!.RawBuy,
                        rawQuote.RawSell,
                        item.MarginRule,
                        item.DecimalPlaces);

                    if (current is null)
                    {
                        current = new CurrentRate
                        {
                            ItemId = item.Id,
                            SourceId = selectedSource.Id,
                            DataSource = selectedSource,
                            RawBuy = rawQuote.RawBuy,
                            RawSell = rawQuote.RawSell,
                            FinalBuy = finalBuy,
                            FinalSell = finalSell,
                            OpenPrice = finalSell,
                            DailyHigh = finalSell,
                            DailyLow = finalBuy,
                            ChangePct = 0m,
                            Direction = "SABIT",
                            UpdatedAt = now
                        };
                        db.CurrentRates.Add(current);
                        item.CurrentRate = current;
                        changedDtos.Add(RateCacheService.MapToDto(item, current));
                    }
                    else
                    {
                        var isNewTradingDay = current.UpdatedAt.AddHours(3).Date < turkeyNowDate;
                        var prevBuy = current.FinalBuy;
                        var prevSell = current.FinalSell;
                        var priceChanged = finalBuy != prevBuy || finalSell != prevSell;

                        current.SourceId = selectedSource.Id;
                        current.DataSource = selectedSource;
                        current.RawBuy = rawQuote.RawBuy;
                        current.RawSell = rawQuote.RawSell;

                        if (isNewTradingDay || transitioningFromSimToReal)
                        {
                            current.OpenPrice = finalSell;
                            current.DailyHigh = finalSell;
                            current.DailyLow = finalBuy;
                        }
                        else
                        {
                            if (current.OpenPrice <= 0m) current.OpenPrice = finalSell;
                            current.DailyHigh = Math.Max(current.DailyHigh, finalSell);
                            current.DailyLow = current.DailyLow > 0m ? Math.Min(current.DailyLow, finalBuy) : finalBuy;
                        }

                        current.FinalBuy = finalBuy;
                        current.FinalSell = finalSell;
                        current.ChangePct = _calculator.ComputeChangePercent(finalSell, current.OpenPrice);
                        current.Direction = priceChanged
                            ? _calculator.ComputeDirection(finalBuy, finalSell, prevBuy, prevSell)
                            : "SABIT";
                        current.UpdatedAt = now;

                        if (priceChanged || transitioningFromSimToReal)
                        {
                            changedDtos.Add(RateCacheService.MapToDto(item, current));
                        }
                    }
                }
            }
            else if (hasQuote && rawQuote is not null)
            {
                _logger.LogWarning(
                    "Invalid raw quote rejected for {Code}: Buy={Buy}, Sell={Sell}",
                    item.Code, rawQuote.RawBuy, rawQuote.RawSell);
            }

            if (current is not null)
            {
                current.DataSource ??= sources.FirstOrDefault(s => s.Id == current.SourceId) ?? selectedSource;
                allDtos.Add(RateCacheService.MapToDto(item, current));

                if (historyBatch is not null)
                {
                    historyBatch.Add(new PriceHistory
                    {
                        ItemId = item.Id,
                        FinalBuy = current.FinalBuy,
                        FinalSell = current.FinalSell,
                        RecordedAt = now
                    });
                }
            }
        }

        if (historyBatch is { Count: > 0 })
        {
            db.PriceHistories.AddRange(historyBatch);
            _lastHistorySavedUtc = now;
            _logger.LogInformation("Persisted 60-second price_history snapshot ({Count} items).", historyBatch.Count);
        }

        await db.SaveChangesAsync(stoppingToken);
        await _cacheService.UpdateCacheAndBroadcastAsync(
            allDtos,
            changedDtos,
            isFullSnapshot: false,
            sendHeartbeatIfEmpty: true,
            cancellationToken: stoppingToken);
    }

    private async Task<(DataSource? SelectedSource, Dictionary<string, RawRateQuote>? Quotes, bool IsSimulation)>
        FetchFromSourcesWithCircuitBreakerAsync(List<DataSource> sources, CancellationToken stoppingToken)
    {
        var simulationSource = sources.FirstOrDefault(s => FindProvider(s)?.IsSimulation == true);
        var simulationProvider = simulationSource is not null ? FindProvider(simulationSource) : null;

        // Yönetim Panelinden manuel Simülasyon Modu açıldıysa
        if (_engineState.ForceSimulationMode && simulationSource is not null && simulationProvider is not null)
        {
            var simQuotes = await simulationProvider.FetchRatesAsync(simulationSource, stoppingToken);
            simulationSource.FailCount = 0;
            simulationSource.LastStatus = "AKTİF (MANUEL SİMÜLASYON)";
            _engineState.SetActiveSource(simulationSource.Id, simulationSource.Name, isSimulation: true);
            return (simulationSource, simQuotes, true);
        }

        var externalSources = sources
            .Where(s => s.IsActive && FindProvider(s)?.IsSimulation == false)
            .OrderByDescending(s => _engineState.PreferredSourceId.HasValue && s.Id == _engineState.PreferredSourceId.Value)
            .ThenBy(s => s.Priority)
            .ToList();

        foreach (var source in externalSources)
        {
            var provider = FindProvider(source);
            if (provider is null) continue;

            if (_engineState.IsInCooldown(source.Id))
            {
                var remaining = _engineState.GetCooldownRemainingSeconds(source.Id);
                source.LastStatus = $"DEVRE KESİCİ ({remaining} sn pasif)";
                continue;
            }

            var quotes = await provider.FetchRatesAsync(source, stoppingToken);
            if (quotes is { Count: > 0 })
            {
                source.FailCount = 0;
                source.LastStatus = $"CANLI BAŞARILI ({quotes.Count} kalem)";
                _engineState.ResetCircuitBreaker(source.Id);
                _engineState.SetActiveSource(source.Id, source.Name, isSimulation: false);
                return (source, quotes, false);
            }

            // Hata / Timeout durumu -> Devre Kesici sayacını artır
            source.FailCount++;
            if (source.FailCount >= _options.CircuitBreakerFailureThreshold)
            {
                _engineState.TripCircuitBreaker(source.Id, _options.CircuitBreakerCooldownSeconds);
                source.FailCount = 0;
                source.LastStatus = $"DEVRE KESİCİ ({_options.CircuitBreakerCooldownSeconds} sn pasif)";
                _logger.LogWarning(
                    "Circuit breaker tripped for {SourceName} after {Threshold} consecutive failures. Cooldown: {Cooldown}s.",
                    source.Name, _options.CircuitBreakerFailureThreshold, _options.CircuitBreakerCooldownSeconds);
            }
            else
            {
                source.LastStatus = $"HATA / TIMEOUT ({source.FailCount}/{_options.CircuitBreakerFailureThreshold})";
            }
        }

        // Yalnızca tüm gerçek kaynaklar erişilemezse (internet kesikse) son çare simülasyona düş
        if (simulationSource is not null && simulationProvider is not null && simulationSource.IsActive)
        {
            var simQuotes = await simulationProvider.FetchRatesAsync(simulationSource, stoppingToken);
            simulationSource.FailCount = 0;
            simulationSource.LastStatus = "AKTİF (ÇEVRİMDIŞI YEDEK)";
            _engineState.SetActiveSource(simulationSource.Id, simulationSource.Name, isSimulation: true);
            return (simulationSource, simQuotes, true);
        }

        return (null, null, false);
    }

    private async Task<Dictionary<string, RawRateQuote>?> FetchBackupConfirmationQuotesAsync(
        List<DataSource> sources,
        int primarySourceId,
        CancellationToken stoppingToken)
    {
        var backupCandidates = sources
            .Where(s => s.Id != primarySourceId && s.IsActive && FindProvider(s)?.IsSimulation == false)
            .OrderBy(s => s.Priority)
            .ToList();

        foreach (var candidate in backupCandidates)
        {
            if (_engineState.IsInCooldown(candidate.Id)) continue;
            var provider = FindProvider(candidate);
            if (provider is null) continue;

            var quotes = await provider.FetchRatesAsync(candidate, stoppingToken);
            if (quotes is { Count: > 0 })
                return quotes;
        }

        return null;
    }

    private IRateProvider? FindProvider(DataSource source) =>
        _providers.FirstOrDefault(p => p.Matches(source));
}
