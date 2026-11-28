using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace KuyumcuKur.Api.Models;

[Table("market_items")]
public class MarketItem
{
    [Key]
    [Column("id")]
    public int Id { get; set; }

    [Required]
    [MaxLength(40)]
    [Column("code")]
    public string Code { get; set; } = string.Empty;

    [Required]
    [MaxLength(120)]
    [Column("name")]
    public string Name { get; set; } = string.Empty;

    /// <summary>
    /// HAS_KURESEL, SARRAFIYE, BIL_AYAR, DOVIZ_PARITE
    /// </summary>
    [Required]
    [MaxLength(32)]
    [Column("category")]
    public string Category { get; set; } = string.Empty;

    [Column("decimal_places")]
    public int DecimalPlaces { get; set; } = 2;

    [Column("is_vitrin")]
    public bool IsVitrin { get; set; }

    [Column("is_active")]
    public bool IsActive { get; set; } = true;

    [Column("sort_order")]
    public int SortOrder { get; set; }

    public MarginRule? MarginRule { get; set; }
    public CurrentRate? CurrentRate { get; set; }
    public ICollection<PriceHistory> PriceHistories { get; set; } = new List<PriceHistory>();
}
