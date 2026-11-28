namespace KuyumcuKur.Api.Services;

public sealed class RateEngineOptions
{
    public const string SectionName = "RateEngine";

    public int PollingIntervalSeconds { get; set; } = 3;
    public int HistorySnapshotIntervalSeconds { get; set; } = 60;
    public int CircuitBreakerFailureThreshold { get; set; } = 3;
    public int CircuitBreakerCooldownSeconds { get; set; } = 30;
    public decimal AnomalyJumpThresholdPercent { get; set; } = 15.0m;
    public bool ForceSimulationMode { get; set; } = false;
}
