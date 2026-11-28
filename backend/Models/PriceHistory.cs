using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace KuyumcuKur.Api.Models;

[Table("price_history")]
public class PriceHistory
{
    [Key]
    [Column("id")]
    public long Id { get; set; }

    [Column("item_id")]
    public int ItemId { get; set; }

    [Column("final_buy", TypeName = "numeric(18,6)")]
    public decimal FinalBuy { get; set; }

    [Column("final_sell", TypeName = "numeric(18,6)")]
    public decimal FinalSell { get; set; }

    [Column("recorded_at")]
    public DateTime RecordedAt { get; set; } = DateTime.UtcNow;

    [ForeignKey(nameof(ItemId))]
    public MarketItem MarketItem { get; set; } = null!;
}
