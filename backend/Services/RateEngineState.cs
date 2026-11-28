using System.Collections.Concurrent;
using Microsoft.Extensions.Options;

namespace KuyumcuKur.Api.Services;

public sealed class RateEngineState
{
    private readonly ConcurrentDictionary<int, DateTime> _cooldowns = new();
    private readonly object _lock = new();

    private bool _forceSimulationMode;
    private int? _preferredSourceId;
    private int _activeSourceId;
    private string _activeSourceName = "Canlı Piyasa Simülasyonu";
    private bool _isSimulationCurrentlyActive = true;
    private DateTime? _lastSuccessfulFetchUtc;

    public RateEngineState(IOptions<RateEngineOptions> options)
    {
        _forceSimulationMode = options.Value.ForceSimulationMode;
    }

    public bool ForceSimulationMode
    {
        get { lock (_lock) return _forceSimulationMode; }
        set { lock (_lock) _forceSimulationMode = value; }
    }

    public int? PreferredSourceId
    {
        get { lock (_lock) return _preferredSourceId; }
        set { lock (_lock) _preferredSourceId = value; }
    }

    public int ActiveSourceId
    {
        get { lock (_lock) return _activeSourceId; }
    }

    public string ActiveSourceName
    {
        get { lock (_lock) return _activeSourceName; }
    }

    public bool IsSimulationCurrentlyActive
    {
        get { lock (_lock) return _isSimulationCurrentlyActive; }
    }

    public DateTime? LastSuccessfulFetchUtc
    {
        get { lock (_lock) return _lastSuccessfulFetchUtc; }
    }

    public void SetActiveSource(int sourceId, string sourceName, bool isSimulation)
    {
        lock (_lock)
        {
            _activeSourceId = sourceId;
            _activeSourceName = sourceName;
            _isSimulationCurrentlyActive = isSimulation;
            _lastSuccessfulFetchUtc = DateTime.UtcNow;
        }
    }

    public void TripCircuitBreaker(int sourceId, int cooldownSeconds)
    {
        _cooldowns[sourceId] = DateTime.UtcNow.AddSeconds(cooldownSeconds);
    }

    public bool IsInCooldown(int sourceId)
    {
        if (_cooldowns.TryGetValue(sourceId, out var until))
        {
            if (DateTime.UtcNow < until)
                return true;

            _cooldowns.TryRemove(sourceId, out _);
        }

        return false;
    }

    public int GetCooldownRemainingSeconds(int sourceId)
    {
        if (_cooldowns.TryGetValue(sourceId, out var until))
        {
            var remaining = (int)Math.Ceiling((until - DateTime.UtcNow).TotalSeconds);
            if (remaining > 0)
                return remaining;

            _cooldowns.TryRemove(sourceId, out _);
        }

        return 0;
    }

    public void ResetCircuitBreaker(int sourceId)
    {
        _cooldowns.TryRemove(sourceId, out _);
    }

    public void ResetAllCircuitBreakers()
    {
        _cooldowns.Clear();
    }
}
