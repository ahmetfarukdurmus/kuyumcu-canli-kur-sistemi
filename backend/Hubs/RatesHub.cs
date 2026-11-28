using KuyumcuKur.Api.Dtos;
using KuyumcuKur.Api.Services;
using Microsoft.AspNetCore.SignalR;

namespace KuyumcuKur.Api.Hubs;

public sealed class RatesHub : Hub
{
    private readonly RateCacheService _cacheService;
    private readonly RateEngineState _engineState;

    public RatesHub(RateCacheService cacheService, RateEngineState engineState)
    {
        _cacheService = cacheService;
        _engineState = engineState;
    }

    public override async Task OnConnectedAsync()
    {
        await _cacheService.EnsureLoadedAsync();
        var rates = _cacheService.GetAllRates();

        var snapshot = new RateUpdateEnvelopeDto
        {
            ActiveSourceName = _engineState.ActiveSourceName,
            IsSimulationActive = _engineState.IsSimulationCurrentlyActive,
            IsFullSnapshot = true,
            ServerTimeUtc = DateTime.UtcNow,
            Rates = rates.ToList()
        };

        await Clients.Caller.SendAsync("ReceiveRateUpdates", snapshot);
        await base.OnConnectedAsync();
    }

    public async Task<RateUpdateEnvelopeDto> GetSnapshot()
    {
        await _cacheService.EnsureLoadedAsync();
        return new RateUpdateEnvelopeDto
        {
            ActiveSourceName = _engineState.ActiveSourceName,
            IsSimulationActive = _engineState.IsSimulationCurrentlyActive,
            IsFullSnapshot = true,
            ServerTimeUtc = DateTime.UtcNow,
            Rates = _cacheService.GetAllRates().ToList()
        };
    }
}
