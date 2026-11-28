namespace KuyumcuKur.Api.Dtos;

public sealed class PriceHistoryPointDto
{
    public DateTime RecordedAt { get; set; }
    public decimal FinalBuy { get; set; }
    public decimal FinalSell { get; set; }
}

public sealed class RateHistorySummaryDto
{
    public decimal PeriodHigh { get; set; }
    public decimal PeriodLow { get; set; }
    public decimal AverageBuy { get; set; }
    public decimal AverageSell { get; set; }
    public decimal ChangePercent { get; set; }
    public decimal FirstSell { get; set; }
    public decimal LastSell { get; set; }
}

public sealed class RateHistoryResponseDto
{
    public string Code { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string Category { get; set; } = string.Empty;
    public int DecimalPlaces { get; set; }
    public string Range { get; set; } = "24h";
    public RateHistorySummaryDto Summary { get; set; } = new();
    public List<PriceHistoryPointDto> Points { get; set; } = new();
}
