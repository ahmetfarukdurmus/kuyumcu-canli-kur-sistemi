namespace KuyumcuKur.Api.Dtos;

public sealed class TcmbCurrencyRateDto
{
    public string Code { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public int Unit { get; set; } = 1;
    public decimal? ForexBuying { get; set; }
    public decimal? ForexSelling { get; set; }
    public decimal? BanknoteBuying { get; set; }
    public decimal? BanknoteSelling { get; set; }
    public string BulletinDate { get; set; } = string.Empty;
}

public sealed class TcmbRatesResponseDto
{
    public bool Success { get; set; }
    public bool FromCache { get; set; }
    public bool IsStaleFallback { get; set; }
    public string BulletinDate { get; set; } = string.Empty;
    public DateTime? FetchedAtUtc { get; set; }
    public string? ErrorMessage { get; set; }
    public List<TcmbCurrencyRateDto> Rates { get; set; } = new();
}
