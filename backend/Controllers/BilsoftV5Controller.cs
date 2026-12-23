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

    public BilsoftV5Controller(BilsoftV5ApiService v5Service)
    {
        _v5Service = v5Service;
    }

    /// <summary>
    /// Geçici hızlı bağlantı testi: 2 adımlı girişle token alır, stok (/api/Stock/list)
    /// ve cari (/api/Current/selection-list) listelerini çekip sonucu (token gizli) döner.
    /// </summary>
    [HttpGet("test")]
    public async Task<ActionResult<BilsoftV5TestResponseDto>> TestConnection(CancellationToken cancellationToken)
    {
        var result = await _v5Service.RunConnectionTestAsync(cancellationToken);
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
        [FromBody] JsonElement? payload,
        CancellationToken cancellationToken)
    {
        return ToActionResult(await _v5Service.GetStockListAsync(payload, cancellationToken));
    }

    /// <summary>
    /// POST /api/StockCategory/list
    /// </summary>
    [HttpPost("stock-categories")]
    public async Task<ActionResult<BilsoftV5ApiResult>> GetStockCategories(
        [FromBody] JsonElement? payload,
        CancellationToken cancellationToken)
    {
        return ToActionResult(await _v5Service.GetStockCategoryListAsync(payload, cancellationToken));
    }

    /// <summary>
    /// POST /api/StockBrand/list
    /// </summary>
    [HttpPost("stock-brands")]
    public async Task<ActionResult<BilsoftV5ApiResult>> GetStockBrands(
        [FromBody] JsonElement? payload,
        CancellationToken cancellationToken)
    {
        return ToActionResult(await _v5Service.GetStockBrandListAsync(payload, cancellationToken));
    }

    /// <summary>
    /// POST /api/StockType/list
    /// </summary>
    [HttpPost("stock-types")]
    public async Task<ActionResult<BilsoftV5ApiResult>> GetStockTypes(
        [FromBody] JsonElement? payload,
        CancellationToken cancellationToken)
    {
        return ToActionResult(await _v5Service.GetStockTypeListAsync(payload, cancellationToken));
    }

    /// <summary>
    /// POST /api/StockUnit/list
    /// </summary>
    [HttpPost("stock-units")]
    public async Task<ActionResult<BilsoftV5ApiResult>> GetStockUnits(
        [FromBody] JsonElement? payload,
        CancellationToken cancellationToken)
    {
        return ToActionResult(await _v5Service.GetStockUnitListAsync(payload, cancellationToken));
    }

    /// <summary>
    /// POST /api/Currency/getall
    /// </summary>
    [HttpPost("currencies")]
    public async Task<ActionResult<BilsoftV5ApiResult>> GetCurrencies(
        [FromBody] JsonElement? payload,
        CancellationToken cancellationToken)
    {
        return ToActionResult(await _v5Service.GetCurrencyListAsync(payload, cancellationToken));
    }

    /// <summary>
    /// POST /api/Tax/list
    /// </summary>
    [HttpPost("taxes")]
    public async Task<ActionResult<BilsoftV5ApiResult>> GetTaxes(
        [FromBody] JsonElement? payload,
        CancellationToken cancellationToken)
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
        [FromBody] JsonElement? payload,
        CancellationToken cancellationToken)
    {
        return ToActionResult(await _v5Service.GetInvoiceListByTypeAsync(payload, cancellationToken));
    }

    /// <summary>
    /// POST /api/Invoice/getdocumentno
    /// </summary>
    [HttpPost("invoices/document-no")]
    public async Task<ActionResult<BilsoftV5ApiResult>> GetInvoiceDocumentNo(
        [FromBody] JsonElement? payload,
        CancellationToken cancellationToken)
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
        [FromBody] BilsoftV5StockVariantSelectionRequest? request,
        CancellationToken cancellationToken)
    {
        return ToActionResult(await _v5Service.GetStockVariantSelectionListAsync(request, cancellationToken));
    }

    /// <summary>
    /// POST /api/StockVariant/list-with-balance
    /// </summary>
    [HttpPost("variants/with-balance")]
    public async Task<ActionResult<BilsoftV5ApiResult>> GetVariantListWithBalance(
        [FromBody] JsonElement? payload,
        CancellationToken cancellationToken)
    {
        return ToActionResult(await _v5Service.GetStockVariantListWithBalanceAsync(payload, cancellationToken));
    }

    /// <summary>
    /// POST /api/ExchangeRate/getlastrate
    /// </summary>
    [HttpPost("exchange-rates/last")]
    public async Task<ActionResult<BilsoftV5ApiResult>> GetLastExchangeRate(
        [FromBody] JsonElement? payload,
        CancellationToken cancellationToken)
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

    private ActionResult<BilsoftV5ApiResult> ToActionResult(BilsoftV5ApiResult result)
    {
        if (result.Success)
            return Ok(result);

        var statusCode = result.StatusCode is >= 400 and <= 599 ? result.StatusCode : 502;
        return StatusCode(statusCode, result);
    }
}
