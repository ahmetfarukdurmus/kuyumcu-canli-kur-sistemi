namespace KuyumcuKur.Api.Dtos;

public sealed class DataSourceStatusDto
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public string EndpointUrl { get; set; } = string.Empty;
    public int Priority { get; set; }
    public int TimeoutMs { get; set; }
    public int FailCount { get; set; }
    public bool IsActive { get; set; }
    public bool IsCurrentProvider { get; set; }
    public bool IsInCooldown { get; set; }
    public int CooldownRemainingSeconds { get; set; }
    public string LastStatus { get; set; } = string.Empty;
}

public sealed class DataSourceHealthOverviewDto
{
    public string ActiveSourceName { get; set; } = string.Empty;
    public bool ForceSimulationMode { get; set; }
    public int? PreferredSourceId { get; set; }
    public DateTime? LastSuccessfulFetchUtc { get; set; }
    public int PollingIntervalSeconds { get; set; }
    public List<DataSourceStatusDto> Sources { get; set; } = new();
}

public sealed class ToggleSimulationRequest
{
    public bool Enabled { get; set; }
}

public sealed class SwitchSourceRequest
{
    public int? PreferredSourceId { get; set; }
    public bool ResetCircuitBreakers { get; set; } = true;
}
