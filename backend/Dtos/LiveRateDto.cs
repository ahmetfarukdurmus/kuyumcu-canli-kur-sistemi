namespace KuyumcuKur.Api.Dtos;

public sealed class LiveRateDto
{
    public int ItemId { get; set; }
    public string Code { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string Category { get; set; } = string.Empty;
    public int DecimalPlaces { get; set; }
    public bool IsVitrin { get; set; }
    public bool IsActive { get; set; }
    public int SortOrder { get; set; }

    public int SourceId { get; set; }
    public string SourceName { get; set; } = string.Empty;

    public decimal RawBuy { get; set; }
    public decimal RawSell { get; set; }
    public decimal FinalBuy { get; set; }
    public decimal FinalSell { get; set; }
    public decimal Spread => Math.Max(0m, FinalSell - FinalBuy);

    public decimal OpenPrice { get; set; }
    public decimal DailyHigh { get; set; }
    public decimal DailyLow { get; set; }
    public decimal ChangePct { get; set; }
    public string Direction { get; set; } = "SABIT";
    public DateTime UpdatedAt { get; set; }
}

public sealed class RateUpdateEnvelopeDto
{
    public string ActiveSourceName { get; set; } = string.Empty;
    public bool IsSimulationActive { get; set; }
    public bool IsFullSnapshot { get; set; }
    public DateTime ServerTimeUtc { get; set; } = DateTime.UtcNow;
    public List<LiveRateDto> Rates { get; set; } = new();
}
