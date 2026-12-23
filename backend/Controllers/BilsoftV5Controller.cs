using System.Text.Json;
using KuyumcuKur.Api.Dtos;
using KuyumcuKur.Api.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace KuyumcuKur.Api.Controllers;

/// <summary>
/// Bilsoft V5 (grandv2api.bilsoft.com) test ve okuma uçları.
/// Mevcut Bilsoft V4 (/api/bilsoft) denetleyicisinden tamamen bağımsızdır.
/// </summary>
[ApiController]
[Route("api/bilsoft-v5")]
public sealed class BilsoftV5Controller : ControllerBase
{
    private readonly BilsoftV5ApiService _v5Service;
    private readonly BilsoftV5PosService _v5PosService;

    public BilsoftV5Controller(BilsoftV5ApiService v5Service, BilsoftV5PosService v5PosService)
    {
        _v5Service = v5Service;
        _v5PosService = v5PosService;
    }

    /// <summary>
    /// Geçici hızlı bağlantı testi: 2 adımlı girişle token alır, stok (/api/Stock/list)
    /// ve cari (/api/Current/selection-list) listelerini çekip sonucu (token gizli) döner.
    /// </summary>
    [HttpGet("test")]
    public async Task<ActionResult<BilsoftV5TestResponseDto>> TestConnection(CancellationToken cancellationToken)
    {
        var result = await _v5Service.RunConnectionTestAsync(cancellationToken);
        if (!result.Success && !result.Auth.Connected && result.Auth.RequireRuntimeLogin)
            return Unauthorized(result);

        return Ok(result);
    }

    /// <summary>
    /// Mevcut Bilsoft V5 oturum durumu (token değerini gizler).
    /// </summary>
    [HttpGet("status")]
    public ActionResult<BilsoftV5AuthStateDto> GetStatus()
    {
        return Ok(_v5Service.GetAuthState());
    }

    /// <summary>
    /// Runtime Bilsoft V5 girişi (kimlik bilgilerini diske yazmadan yalnızca bellek içi oturumda doğrular; token/şifre dönmez).
    /// </summary>
    [HttpPost("auth/login")]
    public async Task<ActionResult<BilsoftV5AuthActionResponseDto>> Login(
        [FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] BilsoftV5LoginRequest? request = null,
        CancellationToken cancellationToken = default)
    {
        var result = await _v5Service.LoginRuntimeAsync(request, cancellationToken);
        if (!result.Success)
            return Unauthorized(result);

        return Ok(result);
    }

    /// <summary>
    /// Bilsoft V5 bellek içi oturumunu ve tokenları temizler.
    /// </summary>
    [HttpPost("auth/logout")]
    public async Task<ActionResult<BilsoftV5AuthActionResponseDto>> Logout(CancellationToken cancellationToken = default)
    {
        return Ok(await _v5Service.LogoutAsync(cancellationToken));
    }

    /// <summary>
    /// POST /api/Stock/create (opsiyonel autoBarcode=true ile otomatik barkod üretip ekler)
    /// </summary>
    [HttpPost("stocks")]
    public async Task<ActionResult<BilsoftV5CreateStockResultDto>> CreateStock(
        [FromBody] BilsoftV5CreateStockRequest request,
        [FromQuery] bool autoBarcode = false,
        [FromQuery] int? barcodeType = null,
        CancellationToken cancellationToken = default)
    {
        var result = await _v5Service.CreateStockAsync(request, autoBarcode, barcodeType, cancellationToken);
        if (result.Success)
            return Ok(result);

        var statusCode = result.StatusCode is >= 400 and <= 599 ? result.StatusCode : 502;
        return StatusCode(statusCode, result);
    }

    /// <summary>
    /// GET /api/Stock/form/{stockId}
    /// </summary>
    [HttpGet("stocks/{stockId:int}/form")]
    public async Task<ActionResult<BilsoftV5ApiResult>> GetStockForm(
        int stockId,
        CancellationToken cancellationToken)
    {
        return ToActionResult(await _v5Service.GetStockFormAsync(stockId, cancellationToken));
    }

    /// <summary>
    /// PUT /api/Stock/form/{stockId}
    /// </summary>
    [HttpPut("stocks/{stockId:int}/form")]
    public async Task<ActionResult<BilsoftV5ApiResult>> UpdateStockForm(
        int stockId,
        [FromBody] JsonElement payload,
        CancellationToken cancellationToken)
    {
        return ToActionResult(await _v5Service.UpdateStockFormAsync(stockId, payload, cancellationToken));
    }

    /// <summary>
    /// POST /api/Stock/list
    /// </summary>
    [HttpPost("stocks/list")]
    public async Task<ActionResult<BilsoftV5ApiResult>> GetStocks(
        [FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] JsonElement? payload = null,
        CancellationToken cancellationToken = default)
    {
        return ToActionResult(await _v5Service.GetStockListAsync(payload, cancellationToken));
    }

    /// <summary>
    /// POST /api/StockCategory/list
    /// </summary>
    [HttpPost("stock-categories")]
    public async Task<ActionResult<BilsoftV5ApiResult>> GetStockCategories(
        [FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] JsonElement? payload = null,
        CancellationToken cancellationToken = default)
    {
        return ToActionResult(await _v5Service.GetStockCategoryListAsync(payload, cancellationToken));
    }

    /// <summary>
    /// POST /api/StockBrand/list
    /// </summary>
    [HttpPost("stock-brands")]
    public async Task<ActionResult<BilsoftV5ApiResult>> GetStockBrands(
        [FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] JsonElement? payload = null,
        CancellationToken cancellationToken = default)
    {
        return ToActionResult(await _v5Service.GetStockBrandListAsync(payload, cancellationToken));
    }

    /// <summary>
    /// POST /api/StockType/list
    /// </summary>
    [HttpPost("stock-types")]
    public async Task<ActionResult<BilsoftV5ApiResult>> GetStockTypes(
        [FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] JsonElement? payload = null,
        CancellationToken cancellationToken = default)
    {
        return ToActionResult(await _v5Service.GetStockTypeListAsync(payload, cancellationToken));
    }

    /// <summary>
    /// POST /api/StockUnit/list
    /// </summary>
    [HttpPost("stock-units")]
    public async Task<ActionResult<BilsoftV5ApiResult>> GetStockUnits(
        [FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] JsonElement? payload = null,
        CancellationToken cancellationToken = default)
    {
        return ToActionResult(await _v5Service.GetStockUnitListAsync(payload, cancellationToken));
    }

    /// <summary>
    /// POST /api/Currency/getall
    /// </summary>
    [HttpPost("currencies")]
    public async Task<ActionResult<BilsoftV5ApiResult>> GetCurrencies(
        [FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] JsonElement? payload = null,
        CancellationToken cancellationToken = default)
    {
        return ToActionResult(await _v5Service.GetCurrencyListAsync(payload, cancellationToken));
    }

    /// <summary>
    /// POST /api/Tax/list
    /// </summary>
    [HttpPost("taxes")]
    public async Task<ActionResult<BilsoftV5ApiResult>> GetTaxes(
        [FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] JsonElement? payload = null,
        CancellationToken cancellationToken = default)
    {
        return ToActionResult(await _v5Service.GetTaxListAsync(payload, cancellationToken));
    }

    /// <summary>
    /// POST /api/current/create
    /// </summary>
    [HttpPost("currents")]
    public async Task<ActionResult<BilsoftV5CreateCurrentResultDto>> CreateCurrent(
        [FromBody] BilsoftV5CreateCurrentRequest request,
        CancellationToken cancellationToken)
    {
        var result = await _v5Service.CreateCurrentAsync(request, cancellationToken);
        if (result.Success)
            return Ok(result);

        var statusCode = result.StatusCode is >= 400 and <= 599 ? result.StatusCode : 502;
        return StatusCode(statusCode, result);
    }

    /// <summary>
    /// POST /api/Current/selection-list
    /// </summary>
    [HttpPost("currents/selection")]
    public async Task<ActionResult<BilsoftV5ApiResult>> GetCurrentSelectionList(
        [FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] JsonElement? payload = null,
        CancellationToken cancellationToken = default)
    {
        return ToActionResult(await _v5Service.GetCurrentSelectionListAsync(payload, cancellationToken));
    }

    /// <summary>
    /// POST /api/Current/selection-list (pass-through)
    /// </summary>
    [HttpPost("currents/selection-list")]
    public async Task<ActionResult<BilsoftV5ApiResult>> GetCurrentSelectionListPassThrough(
        [FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] JsonElement? payload = null,
        CancellationToken cancellationToken = default)
    {
        object? body = payload.HasValue && payload.Value.ValueKind != JsonValueKind.Undefined && payload.Value.ValueKind != JsonValueKind.Null
            ? payload.Value
            : null;
        return ToActionResult(await _v5Service.GetCurrentSelectionListAsync(body, cancellationToken));
    }

    /// <summary>
    /// POST /api/Current/list/with-balance (pass-through)
    /// </summary>
    [HttpPost("currents/with-balance")]
    public async Task<ActionResult<BilsoftV5ApiResult>> GetCurrentListWithBalance(
        [FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] JsonElement? payload = null,
        CancellationToken cancellationToken = default)
    {
        return ToActionResult(await _v5Service.GetCurrentListWithBalanceAsync(payload, cancellationToken));
    }

    /// <summary>
    /// POST /api/Safe/list/with-balance (pass-through)
    /// </summary>
    [HttpPost("safes/with-balance")]
    public async Task<ActionResult<BilsoftV5ApiResult>> GetSafeListWithBalance(
        [FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] JsonElement? payload = null,
        CancellationToken cancellationToken = default)
    {
        return ToActionResult(await _v5Service.GetSafeListWithBalanceAsync(payload, cancellationToken));
    }

    /// <summary>
    /// POST /api/BankAccount/list/with-balance (pass-through)
    /// </summary>
    [HttpPost("bank-accounts/with-balance")]
    public async Task<ActionResult<BilsoftV5ApiResult>> GetBankAccountListWithBalance(
        [FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] JsonElement? payload = null,
        CancellationToken cancellationToken = default)
    {
        return ToActionResult(await _v5Service.GetBankAccountListWithBalanceAsync(payload, cancellationToken));
    }

    /// <summary>
    /// POST /api/invoice/create
    /// </summary>
    [HttpPost("invoices")]
    public async Task<ActionResult<BilsoftV5CreateInvoiceResultDto>> CreateInvoice(
        [FromBody] BilsoftV5CreateInvoiceRequest request,
        CancellationToken cancellationToken)
    {
        var result = await _v5Service.CreateInvoiceAsync(request, cancellationToken);
        if (result.Success)
            return Ok(result);

        var statusCode = result.StatusCode is >= 400 and <= 599 ? result.StatusCode : 502;
        return StatusCode(statusCode, result);
    }

    /// <summary>
    /// POST /api/Invoice/list/by-type
    /// </summary>
    [HttpPost("invoices/by-type")]
    public async Task<ActionResult<BilsoftV5ApiResult>> GetInvoiceListByType(
        [FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] JsonElement? payload = null,
        CancellationToken cancellationToken = default)
    {
        return ToActionResult(await _v5Service.GetInvoiceListByTypeAsync(payload, cancellationToken));
    }

    /// <summary>
    /// POST /api/Invoice/getdocumentno
    /// </summary>
    [HttpPost("invoices/document-no")]
    public async Task<ActionResult<BilsoftV5ApiResult>> GetInvoiceDocumentNo(
        [FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] JsonElement? payload = null,
        CancellationToken cancellationToken = default)
    {
        return ToActionResult(await _v5Service.GetInvoiceDocumentNoAsync(payload, cancellationToken));
    }

    /// <summary>
    /// GET /api/StockVariantBarcode/GenerateBarcode
    /// </summary>
    [HttpGet("barcodes/generate")]
    public async Task<ActionResult<BilsoftV5ApiResult>> GenerateBarcode(CancellationToken cancellationToken)
    {
        var qs = Request.QueryString.HasValue ? Request.QueryString.Value : null;
        return ToActionResult(await _v5Service.GenerateStockVariantBarcodeAsync(qs, cancellationToken));
    }

    /// <summary>
    /// POST /api/StockVariant/getwithbarcode (dışarıdan { "barcode": "..." } göndermek yeterlidir)
    /// </summary>
    [HttpPost("variants/by-barcode")]
    public async Task<ActionResult<BilsoftV5ApiResult>> GetVariantWithBarcode(
        [FromBody] BilsoftV5BarcodeLookupRequest request,
        CancellationToken cancellationToken)
    {
        return ToActionResult(await _v5Service.GetStockVariantWithBarcodeAsync(request, cancellationToken));
    }

    /// <summary>
    /// POST /api/StockVariant/selection-list (branchIds boşsa aktif şubeyi otomatik doldurur)
    /// </summary>
    [HttpPost("variants/selection-list")]
    public async Task<ActionResult<BilsoftV5ApiResult>> GetVariantSelectionList(
        [FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] BilsoftV5StockVariantSelectionRequest? request = null,
        CancellationToken cancellationToken = default)
    {
        return ToActionResult(await _v5Service.GetStockVariantSelectionListAsync(request, cancellationToken));
    }

    /// <summary>
    /// POST /api/StockVariant/list-with-balance
    /// </summary>
    [HttpPost("variants/with-balance")]
    public async Task<ActionResult<BilsoftV5ApiResult>> GetVariantListWithBalance(
        [FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] JsonElement? payload = null,
        CancellationToken cancellationToken = default)
    {
        return ToActionResult(await _v5Service.GetStockVariantListWithBalanceAsync(payload, cancellationToken));
    }

    /// <summary>
    /// POST /api/ExchangeRate/getlastrate
    /// </summary>
    [HttpPost("exchange-rates/last")]
    public async Task<ActionResult<BilsoftV5ApiResult>> GetLastExchangeRate(
        [FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] JsonElement? payload = null,
        CancellationToken cancellationToken = default)
    {
        return ToActionResult(await _v5Service.GetLastExchangeRateAsync(payload, cancellationToken));
    }

    /// <summary>
    /// POST /api/ExchangeRate/getlastratesbatch (pass-through)
    /// </summary>
    [HttpPost("exchange-rates/latest-batch")]
    public async Task<ActionResult<BilsoftV5ApiResult>> GetLastExchangeRatesBatch(
        [FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] JsonElement? payload = null,
        CancellationToken cancellationToken = default)
    {
        return ToActionResult(await _v5Service.GetLastExchangeRatesBatchAsync(payload, cancellationToken));
    }

    /// <summary>
    /// GET /api/HizliSatisAyar/getbysube
    /// </summary>
    [HttpGet("pos/settings")]
    public async Task<ActionResult<BilsoftV5ApiResult>> GetPosSettings(CancellationToken cancellationToken)
    {
        var qs = Request.QueryString.HasValue ? Request.QueryString.Value : null;
        return ToActionResult(await _v5Service.GetPosSettingsByBranchAsync(qs, cancellationToken));
    }

    /// <summary>
    /// POST /api/EndOfDayReport/GetEndOfDayReport (pass-through)
    /// </summary>
    [HttpPost("reports/end-of-day")]
    public async Task<ActionResult<BilsoftV5ApiResult>> GetEndOfDayReport(
        [FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] JsonElement? payload = null,
        CancellationToken cancellationToken = default)
    {
        return ToActionResult(await _v5Service.GetEndOfDayReportAsync(payload, cancellationToken));
    }

    // ==================== V5 POS & HAS ANALIZ UÇLARI ====================

    /// <summary>
    /// V5 stocks/list + variants/with-balance birleşik POS stok listesi.
    /// </summary>
    [HttpGet("pos/stocks")]
    public async Task<ActionResult<List<BilsoftV5PosStockDto>>> GetPosStocks(CancellationToken cancellationToken)
    {
        var (unauth, stocks, err) = await _v5PosService.GetPosStocksAsync(cancellationToken);
        if (unauth) return Unauthorized(new { message = err ?? "Bilsoft V5 oturumu açık değil." });
        return Ok(stocks);
    }

    /// <summary>
    /// Canlı kurlardan 60 saniyelik Tezgah POS kur kilidi üretir.
    /// </summary>
    [HttpPost("pos/lock-rate")]
    public async Task<ActionResult<PosRateLockDto>> LockPosRate(CancellationToken cancellationToken)
    {
        var (unauth, rateLock) = await _v5PosService.CreatePosRateLockAsync(cancellationToken);
        if (unauth || rateLock is null) return Unauthorized(new { message = "Bilsoft V5 oturumu açık değil." });
        return Ok(rateLock);
    }

    /// <summary>
    /// V5 Tezgah POS işlemi: Satis (invoiceType 1/1), SadeceBozum (invoiceType 2/2, BZM-) veya Takas (2 ayrı V5 faturası).
    /// </summary>
    [HttpPost("pos/checkout")]
    public async Task<ActionResult<PosCheckoutResponseDto>> CheckoutPos(
        [FromBody] BilsoftV5PosCheckoutRequest request,
        CancellationToken cancellationToken)
    {
        var (unauth, result) = await _v5PosService.ExecutePosCheckoutAsync(request, cancellationToken);
        if (unauth) return Unauthorized(result);
        if (!result.Success) return BadRequest(result);
        return Ok(result);
    }

    /// <summary>
    /// V5 Satış (1) + Alış/Bozum (2) faturalarını Has Altın karşılıklarıyla döner.
    /// </summary>
    [HttpGet("invoices")]
    public async Task<ActionResult<List<BilsoftInvoiceDto>>> GetV5Invoices(CancellationToken cancellationToken)
    {
        var (unauth, invoices) = await _v5PosService.GetInvoicesAsync(cancellationToken);
        if (unauth) return Unauthorized(new { message = "Bilsoft V5 oturumu açık değil." });
        return Ok(invoices);
    }

    /// <summary>
    /// V5 faturaları üzerinden Has Altın Bazlı Gerçek Kâr / Zarar Analizi.
    /// </summary>
    [HttpGet("has-analysis")]
    public async Task<ActionResult<HasProfitLossAnalysisDto>> GetV5HasAnalysis(CancellationToken cancellationToken)
    {
        var (unauth, analysis) = await _v5PosService.GetHasAnalysisAsync(cancellationToken);
        if (unauth || analysis is null) return Unauthorized(new { message = "Bilsoft V5 oturumu açık değil." });
        return Ok(analysis);
    }

    private ActionResult<BilsoftV5ApiResult> ToActionResult(BilsoftV5ApiResult result)
    {
        if (result.Success)
            return Ok(result);

        var statusCode = result.StatusCode is >= 400 and <= 599 ? result.StatusCode : 502;
        return StatusCode(statusCode, result);
    }
}
