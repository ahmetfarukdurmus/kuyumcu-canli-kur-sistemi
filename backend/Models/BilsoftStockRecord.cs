using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace KuyumcuKur.Api.Models;

[Table("bilsoft_stocks")]
public class BilsoftStockRecord
{
    [Key]
    [Column("id")]
    public int Id { get; set; }

    [Column("external_id")]
    public int? ExternalId { get; set; }

    [Required]
    [MaxLength(60)]
    [Column("kod")]
    public string Kod { get; set; } = string.Empty;

    [Required]
    [MaxLength(200)]
    [Column("ad")]
    public string Ad { get; set; } = string.Empty;

    [MaxLength(100)]
    [Column("grup")]
    public string Grup { get; set; } = "Kuyumculuk";

    [Column("a_fiyat", TypeName = "numeric(18,2)")]
    public decimal AFiyat { get; set; }

    [Column("s_fiyat", TypeName = "numeric(18,2)")]
    public decimal SFiyat { get; set; }

    [MaxLength(30)]
    [Column("birim")]
    public string Birim { get; set; } = "GR";

    [MaxLength(16)]
    [Column("kdv_oran")]
    public string KdvOran { get; set; } = "0";

    [MaxLength(80)]
    [Column("barkod")]
    public string Barkod { get; set; } = string.Empty;

    [Column("milyem", TypeName = "numeric(10,4)")]
    public decimal Milyem { get; set; } = 0.916m;

    [Column("gram_agirlik", TypeName = "numeric(18,4)")]
    public decimal GramAgirlik { get; set; } = 1m;

    [MaxLength(400)]
    [Column("aciklama")]
    public string Aciklama { get; set; } = string.Empty;

    [Column("synced_to_bilsoft")]
    public bool SyncedToBilsoft { get; set; }

    [Column("created_at")]
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}
