using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace KuyumcuKur.Api.Models;

[Table("pos_setting_profiles")]
public class PosSettingProfile
{
    [Key]
    [Column("id")]
    public int Id { get; set; }

    [Required]
    [MaxLength(150)]
    [Column("name")]
    public string Name { get; set; } = string.Empty;

    /// <summary>
    /// FizikiPOS | SanalPOS | BankaAPI
    /// </summary>
    [Required]
    [MaxLength(30)]
    [Column("provider_type")]
    public string ProviderType { get; set; } = "FizikiPOS";

    [MaxLength(120)]
    [Column("bank_name")]
    public string BankName { get; set; } = string.Empty;

    [MaxLength(200)]
    [Column("host")]
    public string Host { get; set; } = string.Empty;

    [Column("port")]
    public int? Port { get; set; }

    [MaxLength(160)]
    [Column("username")]
    public string Username { get; set; } = string.Empty;

    /// <summary>
    /// IDataProtectionProvider ile şifrelenmiş parola metni (düz metin saklanmaz).
    /// </summary>
    [Column("protected_password")]
    public string ProtectedPassword { get; set; } = string.Empty;

    /// <summary>
    /// IDataProtectionProvider ile şifrelenmiş secretKey metni (düz metin saklanmaz).
    /// </summary>
    [Column("protected_secret_key")]
    public string ProtectedSecretKey { get; set; } = string.Empty;

    [Column("bilsoft_bank_account_id")]
    public int? BilsoftBankAccountId { get; set; }

    [MaxLength(20)]
    [Column("invoice_prefix")]
    public string InvoicePrefix { get; set; } = "SAT-";

    [Column("is_active")]
    public bool IsActive { get; set; } = true;

    [Column("is_default")]
    public bool IsDefault { get; set; } = false;

    [Column("created_at")]
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    [Column("updated_at")]
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
}
