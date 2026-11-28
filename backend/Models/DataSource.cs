using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace KuyumcuKur.Api.Models;

[Table("data_sources")]
public class DataSource
{
    [Key]
    [Column("id")]
    public int Id { get; set; }

    [Required]
    [MaxLength(100)]
    [Column("name")]
    public string Name { get; set; } = string.Empty;

    [Required]
    [MaxLength(300)]
    [Column("endpoint_url")]
    public string EndpointUrl { get; set; } = string.Empty;

    [Column("priority")]
    public int Priority { get; set; }

    [Column("timeout_ms")]
    public int TimeoutMs { get; set; } = 2500;

    [Column("fail_count")]
    public int FailCount { get; set; }

    [Column("is_active")]
    public bool IsActive { get; set; } = true;

    [MaxLength(200)]
    [Column("last_status")]
    public string LastStatus { get; set; } = "HAZIR";
}
