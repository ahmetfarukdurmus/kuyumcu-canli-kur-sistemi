using System.ComponentModel.DataAnnotations;

namespace KuyumcuKur.Api.Dtos;

public sealed class MarginRuleItemDto
{
    public int ItemId { get; set; }
    public string Code { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string Category { get; set; } = string.Empty;
    public int DecimalPlaces { get; set; }
    public bool IsVitrin { get; set; }
    public int SortOrder { get; set; }

    public string MarginType { get; set; } = "FIXED";
    public decimal BuyMargin { get; set; }
    public decimal SellMargin { get; set; }
    public decimal RoundStep { get; set; }

    public decimal RawBuy { get; set; }
    public decimal RawSell { get; set; }
    public decimal FinalBuy { get; set; }
    public decimal FinalSell { get; set; }
}

public class UpdateMarginRuleRequest
{
    [Required]
    [RegularExpression("^(FIXED|PERCENT)$", ErrorMessage = "MarginType must be FIXED or PERCENT.")]
    public string MarginType { get; set; } = "FIXED";

    [Range(-100000, 100000)]
    public decimal BuyMargin { get; set; }

    [Range(-100000, 100000)]
    public decimal SellMargin { get; set; }

    [Range(0.0001, 1000)]
    public decimal RoundStep { get; set; } = 0.50m;

    public bool IsVitrin { get; set; }
}

public sealed class BulkUpdateMarginRuleItem : UpdateMarginRuleRequest
{
    public int ItemId { get; set; }
}
