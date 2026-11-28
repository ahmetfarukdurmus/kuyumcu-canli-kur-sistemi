namespace KuyumcuKur.Api.Dtos;

public sealed record RawRateQuote(
    string Code,
    decimal RawBuy,
    decimal RawSell);
