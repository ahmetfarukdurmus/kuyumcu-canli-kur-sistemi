using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace KuyumcuKur.Api.Models;

[Table("current_rates")]
public class CurrentRate
{
    [Key]
    [Column("item_id")]
    public int ItemId { get; set; }

    [Column("source_id")]
    public int SourceId { get; set; }

    [Column("raw_buy", TypeName = "numeric(18,6)")]
    public decimal RawBuy { get; set; }

    [Column("raw_sell", TypeName = "numeric(18,6)")]
    public decimal RawSell { get; set; }

    [Column("final_buy", TypeName = "numeric(18,6)")]
    public decimal FinalBuy { get; set; }

    [Column("final_sell", TypeName = "numeric(18,6)")]
    public decimal FinalSell { get; set; }

    [Column("open_price", TypeName = "numeric(18,6)")]
    public decimal OpenPrice { get; set; }

    [Column("daily_high", TypeName = "numeric(18,6)")]
    public decimal DailyHigh { get; set; }

    [Column("daily_low", TypeName = "numeric(18,6)")]
    public decimal DailyLow { get; set; }

    [Column("change_pct", TypeName = "numeric(10,4)")]
    public decimal ChangePct { get; set; }

    /// <summary>
    /// ARTIS, DUSUS, SABIT
    /// </summary>
    [Required]
    [MaxLength(16)]
    [Column("direction")]
    public string Direction { get; set; } = "SABIT";

    [Column("updated_at")]
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;

    [ForeignKey(nameof(ItemId))]
    public MarketItem MarketItem { get; set; } = null!;

    [ForeignKey(nameof(SourceId))]
    public DataSource DataSource { get; set; } = null!;
}
