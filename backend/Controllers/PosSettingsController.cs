using System.Diagnostics;
using System.Net.Sockets;
using KuyumcuKur.Api.Data;
using KuyumcuKur.Api.Dtos;
using KuyumcuKur.Api.Models;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace KuyumcuKur.Api.Controllers;

[ApiController]
[Route("api/pos-settings")]
public sealed class PosSettingsController : ControllerBase
{
    private const string ProtectorPurpose = "KuyumcuKur.PosSettings.Secrets.v1";

    private static readonly HashSet<string> AllowedProviderTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        "FizikiPOS",
        "SanalPOS",
        "BankaAPI"
    };

    private readonly AppDbContext _db;
    private readonly IDataProtector _protector;
    private readonly ILogger<PosSettingsController> _logger;

    public PosSettingsController(
        AppDbContext db,
        IDataProtectionProvider dataProtectionProvider,
        ILogger<PosSettingsController> logger)
    {
        _db = db;
        _protector = dataProtectionProvider.CreateProtector(ProtectorPurpose);
        _logger = logger;
    }

    [HttpGet]
    public async Task<ActionResult<List<PosSettingProfileDto>>> GetAll(CancellationToken cancellationToken)
    {
        var list = await _db.PosSettingProfiles
            .AsNoTracking()
            .OrderByDescending(p => p.IsDefault)
            .ThenBy(p => p.Id)
            .ToListAsync(cancellationToken);

        return Ok(list.Select(MapToDto).ToList());
    }

    [HttpPost]
    public async Task<ActionResult<PosSettingProfileDto>> Create(
        [FromBody] PosSettingUpsertRequest request,
        CancellationToken cancellationToken)
    {
        var normalizedType = NormalizeProviderType(request.ProviderType);
        if (normalizedType is null)
        {
            return BadRequest(new { message = "Geçersiz providerType. Yalnızca FizikiPOS, SanalPOS veya BankaAPI kabul edilir." });
        }

        var now = DateTime.UtcNow;
        var entity = new PosSettingProfile
        {
            Name = request.Name.Trim(),
            ProviderType = normalizedType,
            BankName = request.BankName?.Trim() ?? string.Empty,
            Host = request.Host?.Trim() ?? string.Empty,
            Port = request.Port,
            Username = request.Username?.Trim() ?? string.Empty,
            ProtectedPassword = ProtectIfNotEmpty(request.Password),
            ProtectedSecretKey = ProtectIfNotEmpty(request.SecretKey),
            BilsoftBankAccountId = request.BilsoftBankAccountId,
            InvoicePrefix = NormalizePrefix(request.InvoicePrefix),
            IsActive = request.IsActive,
            IsDefault = request.IsDefault,
            CreatedAt = now,
            UpdatedAt = now
        };

        if (entity.IsDefault)
        {
            await ClearOtherDefaultsAsync(excludeId: null, cancellationToken);
        }

        _db.PosSettingProfiles.Add(entity);
        await _db.SaveChangesAsync(cancellationToken);

        _logger.LogInformation("POS/Banka profili oluşturuldu: Id={Id}, Name={Name}, Type={Type}", entity.Id, entity.Name, entity.ProviderType);
        return CreatedAtAction(nameof(GetAll), new { id = entity.Id }, MapToDto(entity));
    }

    [HttpPut("{id:int}")]
    public async Task<ActionResult<PosSettingProfileDto>> Update(
        int id,
        [FromBody] PosSettingUpsertRequest request,
        CancellationToken cancellationToken)
    {
        var entity = await _db.PosSettingProfiles.FirstOrDefaultAsync(p => p.Id == id, cancellationToken);
        if (entity is null)
        {
            return NotFound(new { message = $"POS/Banka profili bulunamadı (Id={id})." });
        }

        var normalizedType = NormalizeProviderType(request.ProviderType);
        if (normalizedType is null)
        {
            return BadRequest(new { message = "Geçersiz providerType. Yalnızca FizikiPOS, SanalPOS veya BankaAPI kabul edilir." });
        }

        entity.Name = request.Name.Trim();
        entity.ProviderType = normalizedType;
        entity.BankName = request.BankName?.Trim() ?? string.Empty;
        entity.Host = request.Host?.Trim() ?? string.Empty;
        entity.Port = request.Port;
        entity.Username = request.Username?.Trim() ?? string.Empty;
        entity.BilsoftBankAccountId = request.BilsoftBankAccountId;
        entity.InvoicePrefix = NormalizePrefix(request.InvoicePrefix);
        entity.IsActive = request.IsActive;
        entity.IsDefault = request.IsDefault;
        entity.UpdatedAt = DateTime.UtcNow;

        // Boş gelen şifre veya secretKey mevcut kayıtlı şifreli değeri ASLA silmez
        if (!string.IsNullOrWhiteSpace(request.Password))
        {
            entity.ProtectedPassword = _protector.Protect(request.Password.Trim());
        }

        if (!string.IsNullOrWhiteSpace(request.SecretKey))
        {
            entity.ProtectedSecretKey = _protector.Protect(request.SecretKey.Trim());
        }

        if (entity.IsDefault)
        {
            await ClearOtherDefaultsAsync(excludeId: id, cancellationToken);
        }

        await _db.SaveChangesAsync(cancellationToken);

        _logger.LogInformation("POS/Banka profili güncellendi: Id={Id}, Name={Name}, Type={Type}", entity.Id, entity.Name, entity.ProviderType);
        return Ok(MapToDto(entity));
    }

    [HttpDelete("{id:int}")]
    public async Task<IActionResult> Delete(int id, CancellationToken cancellationToken)
    {
        var entity = await _db.PosSettingProfiles.FirstOrDefaultAsync(p => p.Id == id, cancellationToken);
        if (entity is null)
        {
            return NotFound(new { message = $"POS/Banka profili bulunamadı (Id={id})." });
        }

        _db.PosSettingProfiles.Remove(entity);
        await _db.SaveChangesAsync(cancellationToken);

        _logger.LogInformation("POS/Banka profili silindi: Id={Id}, Name={Name}", entity.Id, entity.Name);
        return NoContent();
    }

    /// <summary>
    /// Eksik alan doğrulaması + host:port tanımlıysa kısa zaman aşımlı TCP bağlantı testi yapar.
    /// Şifre ve secretKey asla loglanmaz veya yanıtta dönülmez.
    /// </summary>
    [HttpPost("{id:int}/test")]
    public async Task<ActionResult<PosSettingTestResultDto>> TestConnection(int id, CancellationToken cancellationToken)
    {
        var entity = await _db.PosSettingProfiles.AsNoTracking().FirstOrDefaultAsync(p => p.Id == id, cancellationToken);
        if (entity is null)
        {
            return NotFound(new { message = $"POS/Banka profili bulunamadı (Id={id})." });
        }

        var missingFields = new List<string>();
        if (string.IsNullOrWhiteSpace(entity.Name)) missingFields.Add("name");
        if (string.IsNullOrWhiteSpace(entity.BankName)) missingFields.Add("bankName");

        if (entity.ProviderType == "FizikiPOS")
        {
            if (string.IsNullOrWhiteSpace(entity.Host)) missingFields.Add("host");
            if (!entity.Port.HasValue || entity.Port.Value is < 1 or > 65535) missingFields.Add("port");
        }
        else if (entity.ProviderType is "SanalPOS" or "BankaAPI")
        {
            if (string.IsNullOrWhiteSpace(entity.Host)) missingFields.Add("host");
            if (string.IsNullOrWhiteSpace(entity.Username) && string.IsNullOrWhiteSpace(entity.ProtectedSecretKey))
            {
                missingFields.Add("username veya secretKey");
            }
        }

        var result = new PosSettingTestResultDto
        {
            ProfileId = entity.Id,
            ProfileName = entity.Name,
            ProviderType = entity.ProviderType,
            MissingFields = missingFields
        };

        // Yalnızca host + geçerli port tanımlıysa kısa timeout'lu TCP bağlantı testi yap
        if (!string.IsNullOrWhiteSpace(entity.Host) && entity.Port.HasValue && entity.Port.Value is >= 1 and <= 65535)
        {
            result.TcpTested = true;
            var sw = Stopwatch.StartNew();
            try
            {
                using var tcp = new TcpClient();
                using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                cts.CancelAfter(TimeSpan.FromMilliseconds(2500));

                await tcp.ConnectAsync(entity.Host.Trim(), entity.Port.Value, cts.Token);
                sw.Stop();

                result.TcpReachable = true;
                result.LatencyMs = sw.ElapsedMilliseconds;
                result.Success = missingFields.Count == 0;
                result.Message = missingFields.Count == 0
                    ? $"TCP bağlantısı başarılı ({entity.Host}:{entity.Port.Value} • {sw.ElapsedMilliseconds} ms)."
                    : $"TCP bağlantısı başarılı ({sw.ElapsedMilliseconds} ms), ancak eksik alanlar var: {string.Join(", ", missingFields)}.";
            }
            catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
            {
                sw.Stop();
                result.TcpReachable = false;
                result.LatencyMs = sw.ElapsedMilliseconds;
                result.Success = false;
                result.Message = $"TCP bağlantı zaman aşımı ({entity.Host}:{entity.Port.Value} • 2500 ms).";
            }
            catch (Exception ex)
            {
                sw.Stop();
                result.TcpReachable = false;
                result.LatencyMs = sw.ElapsedMilliseconds;
                result.Success = false;
                result.Message = $"TCP bağlantısı kurulamadı ({entity.Host}:{entity.Port.Value}): {ex.Message}";
            }

            _logger.LogInformation(
                "POS/Banka TCP testi tamamlandı: ProfileId={Id}, Host={Host}, Port={Port}, Reachable={Reachable}, LatencyMs={Latency}",
                entity.Id,
                entity.Host,
                entity.Port,
                result.TcpReachable,
                result.LatencyMs);

            return Ok(result);
        }

        result.TcpTested = false;
        result.Success = missingFields.Count == 0;
        result.Message = missingFields.Count == 0
            ? "Profil alanları eksiksiz görünüyor (host:port girilmediği için TCP testi atlandı)."
            : $"Eksik profil alanları tespit edildi: {string.Join(", ", missingFields)}.";

        return Ok(result);
    }

    private async Task ClearOtherDefaultsAsync(int? excludeId, CancellationToken cancellationToken)
    {
        var currentDefaults = await _db.PosSettingProfiles
            .Where(p => p.IsDefault && (!excludeId.HasValue || p.Id != excludeId.Value))
            .ToListAsync(cancellationToken);

        foreach (var item in currentDefaults)
        {
            item.IsDefault = false;
        }
    }

    private string ProtectIfNotEmpty(string? plainValue) =>
        string.IsNullOrWhiteSpace(plainValue) ? string.Empty : _protector.Protect(plainValue.Trim());

    private static string? NormalizeProviderType(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return null;
        var trimmed = raw.Trim();
        return AllowedProviderTypes.FirstOrDefault(a => a.Equals(trimmed, StringComparison.OrdinalIgnoreCase));
    }

    private static string NormalizePrefix(string? raw)
    {
        var trimmed = raw?.Trim();
        return string.IsNullOrWhiteSpace(trimmed) ? "SAT-" : trimmed.ToUpperInvariant();
    }

    private static PosSettingProfileDto MapToDto(PosSettingProfile p) => new()
    {
        Id = p.Id,
        Name = p.Name,
        ProviderType = p.ProviderType,
        BankName = p.BankName,
        Host = p.Host,
        Port = p.Port,
        Username = p.Username,
        HasPassword = !string.IsNullOrWhiteSpace(p.ProtectedPassword),
        HasSecretKey = !string.IsNullOrWhiteSpace(p.ProtectedSecretKey),
        BilsoftBankAccountId = p.BilsoftBankAccountId,
        InvoicePrefix = p.InvoicePrefix,
        IsActive = p.IsActive,
        IsDefault = p.IsDefault,
        CreatedAt = p.CreatedAt,
        UpdatedAt = p.UpdatedAt
    };
}
