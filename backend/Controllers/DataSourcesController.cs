using KuyumcuKur.Api.Data;
using KuyumcuKur.Api.Dtos;
using KuyumcuKur.Api.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace KuyumcuKur.Api.Controllers;

[ApiController]
[Route("api/admin/sources")]
public sealed class DataSourcesController : ControllerBase
{
    private readonly AppDbContext _db;
    private readonly RateEngineState _engineState;
    private readonly RateEngineOptions _options;

    public DataSourcesController(
        AppDbContext db,
        RateEngineState engineState,
        IOptions<RateEngineOptions> options)
    {
        _db = db;
        _engineState = engineState;
        _options = options.Value;
    }

    [HttpGet]
    public async Task<ActionResult<DataSourceHealthOverviewDto>> GetSourcesStatus(CancellationToken cancellationToken)
    {
        var sources = await _db.DataSources
            .AsNoTracking()
            .OrderBy(s => s.Priority)
            .ToListAsync(cancellationToken);

        var dto = new DataSourceHealthOverviewDto
        {
            ActiveSourceName = _engineState.ActiveSourceName,
            ForceSimulationMode = _engineState.ForceSimulationMode,
            PreferredSourceId = _engineState.PreferredSourceId,
            LastSuccessfulFetchUtc = _engineState.LastSuccessfulFetchUtc,
            PollingIntervalSeconds = _options.PollingIntervalSeconds,
            Sources = sources.Select(s => new DataSourceStatusDto
            {
                Id = s.Id,
                Name = s.Name,
                EndpointUrl = s.EndpointUrl,
                Priority = s.Priority,
                TimeoutMs = s.TimeoutMs,
                FailCount = s.FailCount,
                IsActive = s.IsActive,
                IsCurrentProvider = _engineState.ActiveSourceId == s.Id,
                IsInCooldown = _engineState.IsInCooldown(s.Id),
                CooldownRemainingSeconds = _engineState.GetCooldownRemainingSeconds(s.Id),
                LastStatus = s.LastStatus
            }).ToList()
        };

        return Ok(dto);
    }

    [HttpPost("simulation")]
    public async Task<ActionResult<DataSourceHealthOverviewDto>> ToggleSimulation(
        [FromBody] ToggleSimulationRequest request,
        CancellationToken cancellationToken)
    {
        _engineState.ForceSimulationMode = request.Enabled;
        if (!request.Enabled)
        {
            _engineState.ResetAllCircuitBreakers();
        }

        return await GetSourcesStatus(cancellationToken);
    }

    [HttpPost("switch")]
    public async Task<ActionResult<DataSourceHealthOverviewDto>> SwitchSource(
        [FromBody] SwitchSourceRequest request,
        CancellationToken cancellationToken)
    {
        if (request.PreferredSourceId.HasValue)
        {
            var source = await _db.DataSources.FindAsync(new object[] { request.PreferredSourceId.Value }, cancellationToken);
            if (source is null)
                return NotFound(new { message = "Veri kaynağı bulunamadı." });

            var isSimulation = source.EndpointUrl.StartsWith("internal://", StringComparison.OrdinalIgnoreCase);
            if (isSimulation)
            {
                _engineState.ForceSimulationMode = true;
                _engineState.PreferredSourceId = source.Id;
            }
            else
            {
                _engineState.ForceSimulationMode = false;
                _engineState.PreferredSourceId = source.Id;
                source.IsActive = true;
                source.FailCount = 0;
                source.LastStatus = "ÖNCELİKLİ SEÇİLDİ";
            }
        }
        else
        {
            _engineState.ForceSimulationMode = false;
            _engineState.PreferredSourceId = null;
        }

        if (request.ResetCircuitBreakers)
        {
            _engineState.ResetAllCircuitBreakers();
            var allSources = await _db.DataSources.ToListAsync(cancellationToken);
            foreach (var s in allSources)
            {
                s.FailCount = 0;
            }
        }

        await _db.SaveChangesAsync(cancellationToken);
        return await GetSourcesStatus(cancellationToken);
    }

    [HttpPatch("{id:int}/toggle")]
    public async Task<ActionResult<DataSourceHealthOverviewDto>> ToggleSourceActive(
        int id,
        CancellationToken cancellationToken)
    {
        var source = await _db.DataSources.FindAsync(new object[] { id }, cancellationToken);
        if (source is null)
            return NotFound(new { message = "Veri kaynağı bulunamadı." });

        source.IsActive = !source.IsActive;
        if (source.IsActive)
        {
            source.FailCount = 0;
            source.LastStatus = "AKTİF EDİLDİ";
            _engineState.ResetCircuitBreaker(source.Id);
        }
        else
        {
            source.LastStatus = "MANUEL PASİF";
        }

        await _db.SaveChangesAsync(cancellationToken);
        return await GetSourcesStatus(cancellationToken);
    }
}
