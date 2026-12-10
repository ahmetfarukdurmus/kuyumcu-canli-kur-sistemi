using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace KuyumcuKur.Api.Models;

[Table("bilsoft_invoices")]
public class BilsoftInvoiceRecord
{
    [Key]
    [Column("id")]
    public int Id { get; set; }

    [Column("external_id")]
    public int? ExternalId { get; set; }

    [Required]
    [MaxLength(60)]
    [Column("evrak_no")]
    public string EvrakNo { get; set; } = string.Empty;

    /// <summary>
    /// SATIS veya ALIS
    /// </summary>
    [Required]
    [MaxLength(20)]
    [Column("fatura_turu")]
    public string FaturaTuru { get; set; } = "SATIS";

    [MaxLength(200)]
    [Column("unvan")]
    public string Unvan { get; set; } = string.Empty;

    [Column("fat_tarih")]
    public DateTime FatTarih { get; set; } = DateTime.UtcNow;

    [Column("toplam", TypeName = "numeric(18,2)")]
    public decimal Toplam { get; set; }

    [Column("kdv", TypeName = "numeric(18,2)")]
    public decimal Kdv { get; set; }

    [Column("gtoplam", TypeName = "numeric(18,2)")]
    public decimal GToplam { get; set; }

    [Column("maliyet", TypeName = "numeric(18,2)")]
    public decimal Maliyet { get; set; }

    [MaxLength(60)]
    [Column("odeme_sekli")]
    public string OdemeSekli { get; set; } = "Nakit";

    [MaxLength(16)]
    [Column("para_birimi")]
    public string ParaBirimi { get; set; } = "TL";

    [MaxLength(600)]
    [Column("aciklama")]
    public string Aciklama { get; set; } = string.Empty;

    [Column("has_rate_at_date", TypeName = "numeric(18,4)")]
    public decimal? HasRateAtDate { get; set; }

    [Column("synced_to_bilsoft")]
    public bool SyncedToBilsoft { get; set; }

    [Column("created_at")]
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}
