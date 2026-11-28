using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace KuyumcuKur.Api.Models;

[Table("margin_rules")]
public class MarginRule
{
    [Key]
    [Column("id")]
    public int Id { get; set; }

    [Column("item_id")]
    public int ItemId { get; set; }

    /// <summary>
    /// FIXED veya PERCENT
    /// </summary>
    [Required]
    [MaxLength(16)]
    [Column("margin_type")]
    public string MarginType { get; set; } = "FIXED";

    [Column("buy_margin", TypeName = "numeric(18,6)")]
    public decimal BuyMargin { get; set; }

    [Column("sell_margin", TypeName = "numeric(18,6)")]
    public decimal SellMargin { get; set; }

    [Column("round_step", TypeName = "numeric(18,6)")]
    public decimal RoundStep { get; set; } = 0.50m;

    [ForeignKey(nameof(ItemId))]
    public MarketItem MarketItem { get; set; } = null!;
}
