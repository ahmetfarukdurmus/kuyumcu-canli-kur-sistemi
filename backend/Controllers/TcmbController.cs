using KuyumcuKur.Api.Dtos;
using KuyumcuKur.Api.Services;
using Microsoft.AspNetCore.Mvc;

namespace KuyumcuKur.Api.Controllers;

[ApiController]
[Route("api/tcmb")]
public sealed class TcmbController : ControllerBase
{
    private readonly TcmbRateService _tcmbRateService;

    public TcmbController(TcmbRateService tcmbRateService)
    {
        _tcmbRateService = tcmbRateService;
    }

    /// <summary>
    /// TCMB günlük döviz kurlarını (15 dk önbellekli) döner.
    /// </summary>
    [HttpGet("rates")]
    public async Task<ActionResult<TcmbRatesResponseDto>> GetRates(
        [FromQuery] bool forceRefresh = false,
        CancellationToken cancellationToken = default)
    {
        var result = await _tcmbRateService.GetRatesAsync(forceRefresh, cancellationToken);
        return Ok(result);
    }
}
