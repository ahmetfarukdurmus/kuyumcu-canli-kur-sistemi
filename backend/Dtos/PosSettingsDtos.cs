using System.ComponentModel.DataAnnotations;

namespace KuyumcuKur.Api.Dtos;

public sealed class PosSettingProfileDto
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public string ProviderType { get; set; } = "FizikiPOS";
    public string BankName { get; set; } = string.Empty;
    public string Host { get; set; } = string.Empty;
    public int? Port { get; set; }
    public string Username { get; set; } = string.Empty;
    public bool HasPassword { get; set; }
    public bool HasSecretKey { get; set; }
    public int? BilsoftBankAccountId { get; set; }
    public string InvoicePrefix { get; set; } = "SAT-";
    public bool IsActive { get; set; } = true;
    public bool IsDefault { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
}

public sealed class PosSettingUpsertRequest
{
    [Required]
    [MaxLength(150)]
    public string Name { get; set; } = string.Empty;

    /// <summary>
    /// FizikiPOS | SanalPOS | BankaAPI
    /// </summary>
    [Required]
    [MaxLength(30)]
    public string ProviderType { get; set; } = "FizikiPOS";

    [MaxLength(120)]
    public string? BankName { get; set; }

    [MaxLength(200)]
    public string? Host { get; set; }

    [Range(1, 65535)]
    public int? Port { get; set; }

    [MaxLength(160)]
    public string? Username { get; set; }

    /// <summary>
    /// Boş gönderilirse mevcut kayıtlı şifre korunur.
    /// </summary>
    public string? Password { get; set; }

    /// <summary>
    /// Boş gönderilirse mevcut kayıtlı secretKey korunur.
    /// </summary>
    public string? SecretKey { get; set; }

    public int? BilsoftBankAccountId { get; set; }

    [MaxLength(20)]
    public string? InvoicePrefix { get; set; }

    public bool IsActive { get; set; } = true;
    public bool IsDefault { get; set; }
}

public sealed class PosSettingTestResultDto
{
    public bool Success { get; set; }
    public int ProfileId { get; set; }
    public string ProfileName { get; set; } = string.Empty;
    public string ProviderType { get; set; } = string.Empty;
    public string Message { get; set; } = string.Empty;
    public List<string> MissingFields { get; set; } = new();
    public bool TcpTested { get; set; }
    public bool? TcpReachable { get; set; }
    public long? LatencyMs { get; set; }
}
