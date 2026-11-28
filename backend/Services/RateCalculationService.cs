using KuyumcuKur.Api.Dtos;
using KuyumcuKur.Api.Models;

namespace KuyumcuKur.Api.Services;

public sealed class RateCalculationService
{
    public bool IsValidRawQuote(RawRateQuote? quote)
    {
        if (quote is null) return false;
        if (quote.RawBuy <= 0m || quote.RawSell <= 0m) return false;
        if (quote.RawBuy > quote.RawSell) return false;
        return true;
    }

    public bool IsAnomalousJump(
        RawRateQuote candidate,
        decimal previousRawBuy,
        decimal previousRawSell,
        decimal thresholdPercent = 15.0m)
    {
        if (previousRawBuy <= 0m || previousRawSell <= 0m) return false;

        var prevMid = (previousRawBuy + previousRawSell) / 2m;
        var nextMid = (candidate.RawBuy + candidate.RawSell) / 2m;
        if (prevMid <= 0m) return false;

        var jumpPct = Math.Abs(nextMid - prevMid) / prevMid * 100m;
        return jumpPct > thresholdPercent;
    }

    public bool IsConfirmedByBackup(RawRateQuote candidate, RawRateQuote? backupQuote, decimal tolerancePercent = 5.0m)
    {
        if (!IsValidRawQuote(backupQuote)) return false;

        var candMid = (candidate.RawBuy + candidate.RawSell) / 2m;
        var backupMid = (backupQuote!.RawBuy + backupQuote.RawSell) / 2m;
        if (backupMid <= 0m) return false;

        var diffPct = Math.Abs(candMid - backupMid) / backupMid * 100m;
        return diffPct <= tolerancePercent;
    }

    public (decimal FinalBuy, decimal FinalSell) ApplyMarginRule(
        decimal rawBuy,
        decimal rawSell,
        MarginRule? rule,
        int decimalPlaces)
    {
        decimal finalBuy = rawBuy;
        decimal finalSell = rawSell;

        if (rule is not null)
        {
            if (string.Equals(rule.MarginType, "PERCENT", StringComparison.OrdinalIgnoreCase))
            {
                finalBuy = rawBuy * (1m - rule.BuyMargin / 100m);
                finalSell = rawSell * (1m + rule.SellMargin / 100m);
            }
            else
            {
                finalBuy = rawBuy - rule.BuyMargin;
                finalSell = rawSell + rule.SellMargin;
            }

            finalBuy = RoundToStep(finalBuy, rule.RoundStep, decimalPlaces);
            finalSell = RoundToStep(finalSell, rule.RoundStep, decimalPlaces);
        }
        else
        {
            finalBuy = RoundToDecimals(finalBuy, decimalPlaces);
            finalSell = RoundToDecimals(finalSell, decimalPlaces);
        }

        if (finalBuy <= 0m)
        {
            finalBuy = RoundToDecimals(rawBuy, decimalPlaces);
        }

        if (finalSell < finalBuy)
        {
            finalSell = finalBuy;
        }

        return (finalBuy, finalSell);
    }

    public string ComputeDirection(decimal newFinalBuy, decimal newFinalSell, decimal prevFinalBuy, decimal prevFinalSell)
    {
        if (prevFinalSell <= 0m && prevFinalBuy <= 0m) return "SABIT";

        var prevMid = (prevFinalBuy + prevFinalSell) / 2m;
        var newMid = (newFinalBuy + newFinalSell) / 2m;

        if (newMid > prevMid) return "ARTIS";
        if (newMid < prevMid) return "DUSUS";
        return "SABIT";
    }

    public decimal ComputeChangePercent(decimal finalSell, decimal openPrice)
    {
        if (openPrice <= 0m) return 0m;
        return Math.Round(((finalSell - openPrice) / openPrice) * 100m, 2, MidpointRounding.AwayFromZero);
    }

    public static decimal RoundToStep(decimal value, decimal step, int decimalPlaces)
    {
        if (step > 0m)
        {
            value = Math.Round(value / step, MidpointRounding.AwayFromZero) * step;
        }

        return RoundToDecimals(value, decimalPlaces);
    }

    public static decimal RoundToDecimals(decimal value, int decimalPlaces) =>
        Math.Round(value, Math.Clamp(decimalPlaces, 0, 6), MidpointRounding.AwayFromZero);
}
