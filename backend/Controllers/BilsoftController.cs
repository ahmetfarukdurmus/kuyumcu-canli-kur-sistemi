using KuyumcuKur.Api.Dtos;
using KuyumcuKur.Api.Services;
using Microsoft.AspNetCore.Mvc;

namespace KuyumcuKur.Api.Controllers;

[ApiController]
[Route("api/bilsoft")]
public sealed class BilsoftController : ControllerBase
{
    private readonly BilsoftApiService _bilsoftService;

    public BilsoftController(BilsoftApiService bilsoftService)
    {
        _bilsoftService = bilsoftService;
    }

    /// <summary>
    /// Bilsoft V4 bağlantı durumu ve API anahtarı doğrulama özeti.
    /// </summary>
    [HttpGet("status")]
    public async Task<ActionResult<BilsoftConnectionStatusDto>> GetStatus(CancellationToken cancellationToken)
    {
        return Ok(await _bilsoftService.GetStatusAsync(cancellationToken));
    }

    /// <summary>
    /// Çalışma anında Bilsoft firma giriş bilgilerini (VKN / Kullanıcı / Şifre) güncelleyip canlı V4 token alır.
    /// </summary>
    [HttpPost("configure")]
    public async Task<ActionResult<BilsoftConnectionStatusDto>> Configure(
        [FromBody] BilsoftConfigureRequest request,
        CancellationToken cancellationToken)
    {
        return Ok(await _bilsoftService.ConfigureCompanyCredentialsAsync(request, cancellationToken));
    }

    /// <summary>
    /// Bilsoft'tan kuyumcu stok kartlarını çeker.
    /// </summary>
    [HttpGet("stocks")]
    public async Task<ActionResult<List<BilsoftStockDto>>> GetStocks(CancellationToken cancellationToken)
    {
        return Ok(await _bilsoftService.GetStocksAsync(cancellationToken));
    }

    /// <summary>
    /// Bilsoft'tan alış/satış faturalarını işlem tarihindeki Has Altın karşılıklarıyla çeker.
    /// </summary>
    [HttpGet("invoices")]
    public async Task<ActionResult<List<BilsoftInvoiceDto>>> GetInvoices(CancellationToken cancellationToken)
    {
        return Ok(await _bilsoftService.GetInvoicesAsync(cancellationToken));
    }

    /// <summary>
    /// Tek tıkla Bilsoft'a 6 kuyumcu stoğu ve geçmiş tarihli örnek alış/satış faturaları gönderir.
    /// </summary>
    [HttpPost("seed-demo")]
    public async Task<ActionResult<SeedDemoResultDto>> SeedDemo(CancellationToken cancellationToken)
    {
        return Ok(await _bilsoftService.SeedDemoDataAsync(cancellationToken));
    }

    /// <summary>
    /// Fark Modülü 1: Has Altın Bazlı Gerçek Kâr / Zarar Analizi.
    /// </summary>
    [HttpGet("has-analysis")]
    public async Task<ActionResult<HasProfitLossAnalysisDto>> GetHasAnalysis(CancellationToken cancellationToken)
    {
        return Ok(await _bilsoftService.GetHasProfitLossAnalysisAsync(cancellationToken));
    }

    /// <summary>
    /// Fark Modülü 2: Tezgah pazarlığı için canlı kuru 60 saniye kilitler.
    /// </summary>
    [HttpPost("pos/lock-rate")]
    public async Task<ActionResult<PosRateLockDto>> LockPosRate(CancellationToken cancellationToken)
    {
        return Ok(await _bilsoftService.CreatePosRateLockAsync(cancellationToken));
    }

    /// <summary>
    /// Fark Modülü 2: Kilitli kur ile satış + hurda altın takas + Zararına Satış Engeli + Bilsoft fatura kesimi.
    /// </summary>
    [HttpPost("pos/checkout")]
    public async Task<ActionResult<PosCheckoutResponseDto>> CheckoutPos(
        [FromBody] PosCheckoutRequest request,
        CancellationToken cancellationToken)
    {
        var result = await _bilsoftService.ExecutePosCheckoutAsync(request, cancellationToken);
        if (!result.Success)
        {
            return BadRequest(result);
        }

        return Ok(result);
    }
}
