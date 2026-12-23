using System.Globalization;
using System.Text.Json;
using KuyumcuKur.Api.Data;
using KuyumcuKur.Api.Dtos;
using KuyumcuKur.Api.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;

namespace KuyumcuKur.Api.Services;

/// <summary>
/// Bilsoft V5 tabanlı Tezgah POS (60 sn kur kilidi, Mod A Sarrafiye / Mod B Terazi,
/// Satis / SadeceBozum / Takas, Zararına Satış Engeli) ve Has Altın Kâr/Zarar Analiz servisi.
/// V4 BilsoftApiService'i çağırmaz; doğrudan BilsoftV5ApiService üzerinden çalışır.
/// </summary>
public sealed class BilsoftV5PosService
{
    private const string PosLockCachePrefix = "bilsoft_v5_pos_lock_";

    private static readonly Dictionary<string, decimal> MintHasGramsByCode = new(StringComparer.OrdinalIgnoreCase)
    {
        ["CEYREK_YENI"] = 1.603m, // 1.75 gr × 0.916
        ["CEYREK_ESKI"] = 1.603m,
        ["YARIM_YENI"] = 3.206m,  // 3.50 gr × 0.916
        ["YARIM_ESKI"] = 3.206m,
        ["TAM_YENI"] = 6.412m,    // 7.00 gr × 0.916
        ["TAM_ESKI"] = 6.412m,
        ["CUMHURIYET"] = 6.610m,  // 7.216 gr × 0.916
        ["RESAT"] = 6.610m,
        ["GREMSE"] = 16.030m,     // 17.50 gr × 0.916
        ["GRAM_ALTIN"] = 0.995m   // 1.00 gr × 0.995
    };

    private readonly BilsoftV5ApiService _v5;
    private readonly RateCacheService _rateCacheService;
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly IMemoryCache _memoryCache;
    private readonly ILogger<BilsoftV5PosService> _logger;

    public BilsoftV5PosService(
        BilsoftV5ApiService v5,
        RateCacheService rateCacheService,
        IServiceScopeFactory scopeFactory,
        IMemoryCache memoryCache,
        ILogger<BilsoftV5PosService> logger)
    {
        _v5 = v5;
        _rateCacheService = rateCacheService;
        _scopeFactory = scopeFactory;
        _memoryCache = memoryCache;
        _logger = logger;
    }

    public async Task<bool> HasActiveSessionAsync(CancellationToken cancellationToken = default)
    {
        var token = await _v5.EnsureAccessTokenAsync(forceRefresh: false, cancellationToken);
        return !string.IsNullOrWhiteSpace(token);
    }

    // ==================== 1. POS STOKLARI (stocks/list + variants/with-balance BİRLEŞİK) ====================

    public async Task<(bool Unauthorized, List<BilsoftV5PosStockDto> Stocks, string? ErrorMessage)> GetPosStocksAsync(
        CancellationToken cancellationToken = default)
    {
        if (!await HasActiveSessionAsync(cancellationToken))
            return (true, new List<BilsoftV5PosStockDto>(), "Bilsoft V5 oturumu açık değil.");

        var stocksTask = _v5.GetStockListAsync(new { }, cancellationToken);
        var variantsTask = _v5.GetStockVariantListWithBalanceAsync(new { }, cancellationToken);
        var selectionTask = _v5.GetStockVariantSelectionListAsync(
            new BilsoftV5StockVariantSelectionRequest
            {
                PagingOptions = new BilsoftV5PagingOptionsDto { PageNumber = 0, PageSize = 100 }
            },
            cancellationToken);
        var categoriesTask = _v5.GetStockCategoryListAsync(new { }, cancellationToken);
        await Task.WhenAll(stocksTask, variantsTask, selectionTask, categoriesTask);

        var stocksRes = stocksTask.Result;
        var variantsRes = variantsTask.Result;
        var selectionRes = selectionTask.Result;
        var categoriesRes = categoriesTask.Result;

        if (stocksRes.StatusCode == 401 || variantsRes.StatusCode == 401)
            return (true, new List<BilsoftV5PosStockDto>(), "Bilsoft V5 oturumu geçersiz (401).");

        var selectionByVariantId = new Dictionary<int, JsonElement>();
        foreach (var sv in ExtractArrayItems(selectionRes.Data ?? selectionRes.RawRoot))
        {
            var svId = ReadIntAny(sv, "stockVariantId", "variantId", "id");
            if (svId > 0) selectionByVariantId[svId] = sv;
        }

        var categoryNames = new Dictionary<int, string>();
        foreach (var c in ExtractArrayItems(categoriesRes.Data ?? categoriesRes.RawRoot))
        {
            var cid = ReadIntAny(c, "stockCategoryId", "id", "categoryId");
            var cname = ReadStringAny(c, "stockCategoryName", "categoryName", "name", "title", "ad");
            if (cid > 0 && !string.IsNullOrWhiteSpace(cname))
                categoryNames[cid] = cname;
        }

        var stockElements = ExtractArrayItems(stocksRes.Data ?? stocksRes.RawRoot);
        var variantElements = ExtractArrayItems(variantsRes.Data ?? variantsRes.RawRoot);

        var stocksById = new Dictionary<int, JsonElement>();
        foreach (var st in stockElements)
        {
            var sid = ReadIntAny(st, "stockId", "id");
            if (sid > 0) stocksById[sid] = st;
        }

        var variantsByStockId = new Dictionary<int, List<JsonElement>>();
        foreach (var v in variantElements)
        {
            var sid = ReadIntAny(v, "stockId", "parentStockId");
            if (sid > 0)
            {
                if (!variantsByStockId.TryGetValue(sid, out var list))
                {
                    list = new List<JsonElement>();
                    variantsByStockId[sid] = list;
                }
                list.Add(v);
            }
        }

        var result = new List<BilsoftV5PosStockDto>();

        if (variantElements.Count > 0)
        {
            // Varyant tabanlı birleştirme (POS barkod/satış için stockVariantId & stockSubUnitId eksiksiz gelir)
            foreach (var v in variantElements)
            {
                var stockId = ReadIntAny(v, "stockId", "parentStockId");
                var variantId = ReadIntAny(v, "stockVariantId", "variantId", "id");
                JsonElement parentStock = default;
                var hasParent = stockId > 0 && stocksById.TryGetValue(stockId, out parentStock);
                JsonElement selVariant = default;
                var hasSelection = variantId > 0 && selectionByVariantId.TryGetValue(variantId, out selVariant);

                var subUnitId = ExtractSubUnitId(v);
                if (subUnitId <= 0 && hasSelection) subUnitId = ExtractSubUnitId(selVariant);
                if (subUnitId <= 0 && hasParent) subUnitId = ExtractSubUnitId(parentStock);

                var name = ReadStringAny(v, "stockVariantName", "variantName", "stockName", "name");
                if (string.IsNullOrWhiteSpace(name) && hasSelection)
                    name = ReadStringAny(selVariant, "stockVariantName", "variantName", "stockName", "name");
                if (string.IsNullOrWhiteSpace(name) && hasParent)
                    name = ReadStringAny(parentStock, "stockName", "name", "title");
                if (string.IsNullOrWhiteSpace(name))
                    name = $"Stok #{(variantId > 0 ? variantId : stockId)}";

                var code = ExtractStockCode(v);
                if (string.IsNullOrWhiteSpace(code) && hasParent) code = ExtractStockCode(parentStock);
                if (string.IsNullOrWhiteSpace(code)) code = $"V5-{(variantId > 0 ? variantId : stockId)}";

                var barcode = ExtractBarcode(v);
                if (string.IsNullOrWhiteSpace(barcode) && hasSelection) barcode = ExtractBarcode(selVariant);
                if (string.IsNullOrWhiteSpace(barcode) && hasParent) barcode = ExtractBarcode(parentStock);

                var group = ExtractCategoryName(v, categoryNames);
                if (string.IsNullOrWhiteSpace(group) && hasParent) group = ExtractCategoryName(parentStock, categoryNames);
                if (string.IsNullOrWhiteSpace(group)) group = "Kuyumculuk";

                var unit = ReadStringAny(v, "unitName", "stockSubUnitName", "birim", "unit");
                if (string.IsNullOrWhiteSpace(unit) && hasSelection)
                    unit = ReadStringAny(selVariant, "unitName", "stockSubUnitName", "birim", "unit");
                if (string.IsNullOrWhiteSpace(unit) && hasParent)
                    unit = ReadStringAny(parentStock, "unitName", "stockSubUnitName", "birim", "unit");
                if (string.IsNullOrWhiteSpace(unit)) unit = "ADET";

                var sellPrice = ExtractPrice(v, isPurchase: false);
                if (sellPrice <= 0m && hasParent) sellPrice = ExtractPrice(parentStock, isPurchase: false);

                var buyPrice = ExtractPrice(v, isPurchase: true);
                if (buyPrice <= 0m && hasParent) buyPrice = ExtractPrice(parentStock, isPurchase: true);

                var balance = ReadDecimalAny(v, "balance", "stockBalance", "availableBalance", "totalBalance", "remainingQuantity", "quantity", "bakiye");
                var kdv = ReadDecimalAny(v, "taxPercent", "vatRate", "kdvOran", "rate");

                result.Add(new BilsoftV5PosStockDto
                {
                    Id = variantId > 0 ? variantId : stockId,
                    StockId = stockId,
                    StockVariantId = variantId,
                    StockSubUnitId = subUnitId,
                    Kod = code,
                    Ad = name,
                    Grup = group,
                    AFiyat = buyPrice,
                    SFiyat = sellPrice,
                    Birim = unit,
                    KdvOran = kdv.ToString("0.##", CultureInfo.InvariantCulture),
                    Barkod = barcode,
                    Milyem = InferMilyemFromName(name),
                    GramAgirlik = InferGramFromName(name),
                    Bakiye = balance,
                    Aciklama = !string.IsNullOrWhiteSpace(barcode) ? $"Barkod: {barcode} • Bakiye: {balance:N2}" : $"Bakiye: {balance:N2}",
                    SyncedToBilsoft = true
                });
            }
        }
        else
        {
            foreach (var st in stockElements)
            {
                var stockId = ReadIntAny(st, "stockId", "id");
                var variantId = ExtractVariantId(st);
                var subUnitId = ExtractSubUnitId(st);
                var name = ReadStringAny(st, "stockName", "name", "title") ?? $"Stok #{stockId}";
                var code = ExtractStockCode(st);
                if (string.IsNullOrWhiteSpace(code)) code = $"V5-{stockId}";
                var barcode = ExtractBarcode(st);
                var group = ExtractCategoryName(st, categoryNames);
                if (string.IsNullOrWhiteSpace(group)) group = "Kuyumculuk";
                var unit = ReadStringAny(st, "unitName", "stockSubUnitName", "birim") ?? "ADET";
                var sellPrice = ExtractPrice(st, isPurchase: false);
                var buyPrice = ExtractPrice(st, isPurchase: true);
                var balance = ReadDecimalAny(st, "balance", "stockBalance", "quantity", "bakiye");
                var kdv = ReadDecimalAny(st, "taxPercent", "vatRate", "kdvOran", "rate");

                result.Add(new BilsoftV5PosStockDto
                {
                    Id = variantId > 0 ? variantId : stockId,
                    StockId = stockId,
                    StockVariantId = variantId,
                    StockSubUnitId = subUnitId,
                    Kod = code,
                    Ad = name,
                    Grup = group,
                    AFiyat = buyPrice,
                    SFiyat = sellPrice,
                    Birim = unit,
                    KdvOran = kdv.ToString("0.##", CultureInfo.InvariantCulture),
                    Barkod = barcode,
                    Milyem = InferMilyemFromName(name),
                    GramAgirlik = InferGramFromName(name),
                    Bakiye = balance,
                    Aciklama = !string.IsNullOrWhiteSpace(barcode) ? $"Barkod: {barcode}" : string.Empty,
                    SyncedToBilsoft = true
                });
            }
        }

        return (false, result, null);
    }

    // ==================== 2. 60 SANİYE KUR KİLİDİ ====================

    public async Task<(bool Unauthorized, PosRateLockDto? Lock)> CreatePosRateLockAsync(
        CancellationToken cancellationToken = default)
    {
        if (!await HasActiveSessionAsync(cancellationToken))
            return (true, null);

        await _rateCacheService.EnsureLoadedAsync(cancellationToken);

        var allRates = _rateCacheService.GetAllRates();
        var lockedItems = new Dictionary<string, PosLockedItemRateDto>(StringComparer.OrdinalIgnoreCase);

        foreach (var r in allRates)
        {
            lockedItems[r.Code] = new PosLockedItemRateDto
            {
                Code = r.Code,
                Name = r.Name,
                Buy = r.FinalBuy,
                Sell = r.FinalSell,
                DecimalPlaces = r.DecimalPlaces
            };
        }

        var has = _rateCacheService.GetRateByCode("HAS");
        var gram = _rateCacheService.GetRateByCode("GRAM_ALTIN");
        var ayar22 = _rateCacheService.GetRateByCode("AYAR_22");
        var ceyrek = _rateCacheService.GetRateByCode("CEYREK_YENI");

        var now = DateTime.UtcNow;
        var lockDto = new PosRateLockDto
        {
            LockId = Guid.NewGuid().ToString("N")[..12].ToUpperInvariant(),
            LockedAtUtc = now,
            ExpiresAtUtc = now.AddSeconds(60),
            DurationSeconds = 60,
            HasBuy = has?.FinalBuy ?? 6079m,
            HasSell = has?.FinalSell ?? 6133m,
            GramBuy = gram?.FinalBuy ?? 6061m,
            GramSell = gram?.FinalSell ?? 6192m,
            Ayar22Buy = ayar22?.FinalBuy ?? 5539m,
            Ayar22Sell = ayar22?.FinalSell ?? 5975m,
            CeyrekBuy = ceyrek?.FinalBuy ?? 9875m,
            CeyrekSell = ceyrek?.FinalSell ?? 10200m,
            LockedItems = lockedItems
        };

        _memoryCache.Set($"{PosLockCachePrefix}{lockDto.LockId}", lockDto, TimeSpan.FromSeconds(75));
        return (false, lockDto);
    }

    // ==================== 3. V5 TEZGAH POS CHECKOUT (SATIŞ / SADECE BOZUM / TAKAS) ====================

    public async Task<(bool Unauthorized, PosCheckoutResponseDto Response)> ExecutePosCheckoutAsync(
        BilsoftV5PosCheckoutRequest request,
        CancellationToken cancellationToken = default)
    {
        if (!await HasActiveSessionAsync(cancellationToken))
        {
            return (true, new PosCheckoutResponseDto
            {
                Success = false,
                Message = "Bilsoft V5 oturumu açık değil. Lütfen giriş yapın."
            });
        }

        await _rateCacheService.EnsureLoadedAsync(cancellationToken);

        // İşlem tipini normalize et (Satis | SadeceBozum | Takas)
        var rawTx = (request.TransactionType ?? string.Empty).Trim().ToUpperInvariant();
        string transactionType;
        if (rawTx is "SADECEBOZUM" or "SADECE_BOZUM" or "BOZUM" or "ALIS")
        {
            transactionType = "SadeceBozum";
        }
        else if (rawTx == "TAKAS")
        {
            transactionType = "Takas";
        }
        else if (rawTx == "SATIS")
        {
            transactionType = "Satis";
        }
        else
        {
            var hasAnyScrap = (request.ScrapLines ?? new List<PosScrapGoldLineDto>())
                .Any(l => string.Equals(l.ScrapMode, "SARRAFIYE", StringComparison.OrdinalIgnoreCase)
                    ? l.Quantity > 0m
                    : l.Grams > 0m);
            transactionType = hasAnyScrap ? "Takas" : "Satis";
        }

        var isSadeceBozum = transactionType == "SadeceBozum";
        var isTakas = transactionType == "Takas";
        var customerName = string.IsNullOrWhiteSpace(request.CustomerName)
            ? "Perakende Müşteri"
            : request.CustomerName.Trim();

        PosRateLockDto? activeLock = null;
        decimal hasBuy;
        decimal hasSell;

        if (!string.IsNullOrWhiteSpace(request.LockId) &&
            _memoryCache.TryGetValue<PosRateLockDto>($"{PosLockCachePrefix}{request.LockId.Trim().ToUpperInvariant()}", out var locked) &&
            locked is not null)
        {
            if (DateTime.UtcNow > locked.ExpiresAtUtc.AddSeconds(3))
            {
                return (false, new PosCheckoutResponseDto
                {
                    Success = false,
                    BlockedByLossGuard = false,
                    TransactionType = transactionType,
                    Message = "60 saniyelik kur kilidinin süresi doldu! Lütfen yeni kur kilidi alıp tekrar deneyin."
                });
            }

            activeLock = locked;
            hasBuy = locked.HasBuy;
            hasSell = locked.HasSell;
        }
        else
        {
            var liveHas = _rateCacheService.GetRateByCode("HAS");
            hasBuy = liveHas?.FinalBuy ?? 6079m;
            hasSell = liveHas?.FinalSell ?? 6133m;
        }

        (decimal Buy, decimal Sell) ResolveItemRate(string? code)
        {
            if (!string.IsNullOrWhiteSpace(code))
            {
                if (activeLock?.LockedItems is not null &&
                    activeLock.LockedItems.TryGetValue(code, out var lockedRate))
                {
                    return (lockedRate.Buy, lockedRate.Sell);
                }

                var live = _rateCacheService.GetRateByCode(code);
                if (live is not null)
                {
                    return (live.FinalBuy, live.FinalSell);
                }
            }

            return (hasBuy, hasSell);
        }

        // 1. Hurda / Sarrafiye bozum kalemlerini hesapla
        decimal scrapPureHasGrams = 0m;
        decimal scrapDeductionTl = 0m;
        decimal bozumTotalQty = 0m;
        var scrapDescParts = new List<string>();

        if (isSadeceBozum || isTakas)
        {
            foreach (var line in request.ScrapLines ?? new List<PosScrapGoldLineDto>())
            {
                var isScrapSarrafiye = string.Equals(line.ScrapMode, "SARRAFIYE", StringComparison.OrdinalIgnoreCase);
                if (isScrapSarrafiye)
                {
                    if (line.Quantity <= 0m || string.IsNullOrWhiteSpace(line.RateCode)) continue;
                    var code = line.RateCode.Trim().ToUpperInvariant();
                    var (unitVitrinBuy, _) = ResolveItemRate(code);
                    var unitHas = MintHasGramsByCode.TryGetValue(code, out var stdHas) ? stdHas : 1.603m;

                    var lineHas = Math.Round(line.Quantity * unitHas, 4);
                    var lineTl = Math.Round(line.Quantity * unitVitrinBuy, 2);
                    scrapPureHasGrams += lineHas;
                    scrapDeductionTl += lineTl;
                    bozumTotalQty += line.Quantity;
                    scrapDescParts.Add($"{line.Quantity:0.##} Adet {line.Label} ({lineTl:N2} ₺ • {lineHas:N3} gr Has)");
                }
                else
                {
                    if (line.Grams <= 0m || line.Milyem <= 0m) continue;
                    var lineHas = Math.Round(line.Grams * line.Milyem, 4);
                    var lineTl = Math.Round(lineHas * hasBuy, 2);
                    scrapPureHasGrams += lineHas;
                    scrapDeductionTl += lineTl;
                    bozumTotalQty += line.Grams;
                    scrapDescParts.Add($"{line.Grams:N2} gr {line.Label} ({line.Milyem:0.000} • {lineTl:N2} ₺ • {lineHas:N3} gr Has)");
                }
            }
        }

        scrapPureHasGrams = Math.Round(scrapPureHasGrams, 4);
        scrapDeductionTl = Math.Round(scrapDeductionTl, 2);

        var trNow = DateTime.UtcNow.AddHours(3);
        var issueDateStr = trNow.ToString("yyyy-MM-ddTHH:mm:ss", CultureInfo.InvariantCulture);

        // V5 ilişkisel verileri canlı V5 listelerinden dinamik çöz (hiçbir ID sabit gömülmez)
        var v5Ctx = await ResolveLiveV5ContextAsync(request, customerName, cancellationToken);
        if (v5Ctx.Unauthorized)
        {
            return (true, new PosCheckoutResponseDto
            {
                Success = false,
                TransactionType = transactionType,
                Message = "Bilsoft V5 oturumu geçersiz (401)."
            });
        }

        if (!string.IsNullOrWhiteSpace(v5Ctx.ErrorMessage))
        {
            return (false, new PosCheckoutResponseDto
            {
                Success = false,
                TransactionType = transactionType,
                Message = v5Ctx.ErrorMessage
            });
        }

        var isCashPayment = string.IsNullOrWhiteSpace(request.PaymentMethod) ||
                            request.PaymentMethod.Equals("NAKIT", StringComparison.OrdinalIgnoreCase);

        // ================= MOD 2: SADECE BOZUM (invoiceType: 2, statusId: 2, BZM-) =================
        if (isSadeceBozum)
        {
            if (scrapDeductionTl <= 0m || scrapPureHasGrams <= 0m)
            {
                return (false, new PosCheckoutResponseDto
                {
                    Success = false,
                    TransactionType = transactionType,
                    Message = "Sadece Bozum işlemi için en az bir geçerli hurda veya sarrafiye bozum kalemi girilmelidir."
                });
            }

            var bozumEvrakNo = $"BZM-{trNow:yyyyMMdd-HHmmss}";
            var bozumDesc = $"BOZUM (Müşteriden Alış): {string.Join(" + ", scrapDescParts)} | Kasaya Giren Has: {scrapPureHasGrams:N3} gr • Has Alış: {hasBuy:N2} ₺";

            var bozumInvoiceReq = BuildV5InvoiceRequest(
                v5Ctx,
                invoiceType: 2,
                statusId: 2,
                documentNo: bozumEvrakNo,
                issueDateStr: issueDateStr,
                description: bozumDesc,
                lineName: $"Hurda / Sarrafiye Bozum ({scrapPureHasGrams:N3} gr Has)",
                quantity: 1m,
                unitPrice: scrapDeductionTl,
                taxPercent: request.TaxPercent ?? 0m,
                variantId: v5Ctx.BozumVariantId,
                subUnitId: v5Ctx.BozumSubUnitId,
                unitName: v5Ctx.BozumUnitName,
                barcode: v5Ctx.BozumBarcode,
                includeCashPayment: isCashPayment);

            var v5Res = await _v5.CreateInvoiceAsync(bozumInvoiceReq, cancellationToken);
            if (v5Res.StatusCode == 401)
                return (true, new PosCheckoutResponseDto { Success = false, TransactionType = transactionType, Message = "Bilsoft V5 oturumu geçersiz (401)." });

            if (!v5Res.Success)
            {
                LogV5InvoiceFailure("SadeceBozum", bozumInvoiceReq, v5Res);
                return (false, new PosCheckoutResponseDto
                {
                    Success = false,
                    TransactionType = transactionType,
                    Message = $"Bilsoft V5 Bozum (ALIŞ) faturası oluşturulamadı: {v5Res.Message ?? v5Res.Error?.Message}",
                    UsedHasSellRate = hasSell,
                    UsedHasBuyRate = hasBuy,
                    ScrapTotalPureHasGrams = scrapPureHasGrams,
                    ScrapDeductionTl = scrapDeductionTl,
                    NetPayableToCustomerTl = scrapDeductionTl
                });
            }

            var finalDocNo = !string.IsNullOrWhiteSpace(v5Res.Data?.DocumentNo) ? v5Res.Data!.DocumentNo : bozumEvrakNo;
            await SaveLocalHasRateSnapshotAsync(finalDocNo, "ALIS", customerName, scrapDeductionTl, scrapDeductionTl, "Nakit", bozumDesc, hasBuy, v5Res.Data?.InvoiceId, cancellationToken);

            var bozumDto = new BilsoftInvoiceDto
            {
                Id = v5Res.Data?.InvoiceId ?? 0,
                EvrakNo = finalDocNo,
                FaturaTuru = "ALIS",
                IsBozum = true,
                Unvan = customerName,
                FatTarih = DateTime.UtcNow,
                Toplam = scrapDeductionTl,
                GToplam = scrapDeductionTl,
                Maliyet = scrapDeductionTl,
                OdemeSekli = "Peşin (Kasa)",
                ParaBirimi = "TL",
                Aciklama = bozumDesc,
                SyncedToBilsoft = true,
                HasRateAtDate = hasBuy,
                HasEquivalentGrams = hasBuy > 0m ? Math.Round(scrapDeductionTl / hasBuy, 3) : Math.Round(scrapPureHasGrams, 3),
                SignedTl = -scrapDeductionTl,
                SignedHasGrams = -(hasBuy > 0m ? Math.Round(scrapDeductionTl / hasBuy, 3) : Math.Round(scrapPureHasGrams, 3))
            };

            return (false, new PosCheckoutResponseDto
            {
                Success = true,
                TransactionType = transactionType,
                Message = $"Bozum (Alış) onaylandı ve {finalDocNo} evrak numarasıyla Bilsoft V5'e işlendi (Fatura ID: {v5Res.Data?.InvoiceId ?? 0}).",
                EvrakNo = finalDocNo,
                BozumEvrakNo = finalDocNo,
                SyncedToLiveBilsoft = true,
                UsedHasSellRate = hasSell,
                UsedHasBuyRate = hasBuy,
                ScrapTotalPureHasGrams = scrapPureHasGrams,
                ScrapDeductionTl = scrapDeductionTl,
                NetPayableToCustomerTl = scrapDeductionTl,
                CreatedInvoice = bozumDto,
                CreatedBozumInvoice = bozumDto
            });
        }

        // ================= MOD 1 (SATIŞ) & MOD 3 (TAKAS: SATIŞ + BOZUM) =================
        if (isTakas && (scrapDeductionTl <= 0m || scrapPureHasGrams <= 0m))
        {
            return (false, new PosCheckoutResponseDto
            {
                Success = false,
                TransactionType = transactionType,
                Message = "Takas (Satış + Bozum) modu için en az bir hurda veya sarrafiye bozum satırı girilmelidir."
            });
        }

        var isSarrafiyeMode = string.Equals(request.SaleMode, "SARRAFIYE", StringComparison.OrdinalIgnoreCase);
        var productName = string.IsNullOrWhiteSpace(request.ProductName)
            ? (isSarrafiyeMode ? "Sarrafiye Altın" : "Kuyumcu Satış Ürünü")
            : request.ProductName.Trim();

        decimal pureGoldSold;
        decimal productGoldCostTl;
        decimal calculatedGross;
        decimal invoiceQuantity;
        string itemDetailText;

        if (isSarrafiyeMode)
        {
            var qty = request.Quantity > 0m ? request.Quantity : 0m;
            if (qty <= 0m)
            {
                return (false, new PosCheckoutResponseDto
                {
                    Success = false,
                    TransactionType = transactionType,
                    Message = "Sarrafiye satışı için geçerli bir adet girilmelidir."
                });
            }

            var rateCode = string.IsNullOrWhiteSpace(request.RateCode) ? "CEYREK_YENI" : request.RateCode.Trim().ToUpperInvariant();
            var (_, unitVitrinSell) = ResolveItemRate(rateCode);
            var mintHasPerUnit = MintHasGramsByCode.TryGetValue(rateCode, out var stdHas)
                ? stdHas
                : Math.Round((request.Grams > 0m ? request.Grams : 1.75m) * (request.PurityMilyem > 0m ? request.PurityMilyem : 0.916m), 4);

            pureGoldSold = Math.Round(qty * mintHasPerUnit, 4);
            productGoldCostTl = Math.Round(pureGoldSold * hasSell, 2);
            calculatedGross = Math.Max(0m, Math.Round((qty * unitVitrinSell) - request.DiscountTl, 2));
            invoiceQuantity = qty;
            itemDetailText = $"{productName} ({qty:0.##} Adet × {unitVitrinSell:N2} ₺ • {pureGoldSold:N3} gr Has)";
        }
        else
        {
            var gr = request.Grams > 0m ? request.Grams : 0m;
            var milyem = request.PurityMilyem > 0m ? request.PurityMilyem : 0.916m;
            if (gr <= 0m)
            {
                return (false, new PosCheckoutResponseDto
                {
                    Success = false,
                    TransactionType = transactionType,
                    Message = "Terazili takı satışı için geçerli bir gramaj girilmelidir."
                });
            }

            pureGoldSold = Math.Round(gr * milyem, 4);
            productGoldCostTl = Math.Round(pureGoldSold * hasSell, 2);
            calculatedGross = Math.Max(0m, Math.Round(productGoldCostTl + request.LaborFeeTl - request.DiscountTl, 2));
            invoiceQuantity = gr;
            itemDetailText = $"{productName} ({gr:N2} gr • {milyem:0.000} milyem • İşçilik: {request.LaborFeeTl:N2} ₺)";
        }

        var grossSalePriceTl = request.OverrideSalePriceTl.HasValue && request.OverrideSalePriceTl.Value > 0m
            ? Math.Round(request.OverrideSalePriceTl.Value, 2)
            : calculatedGross;

        var rawNetDiff = Math.Round(grossSalePriceTl - scrapDeductionTl, 2);
        var netCollectibleTl = rawNetDiff > 0m ? rawNetDiff : 0m;
        var netPayableToCustomerTl = rawNetDiff < 0m ? Math.Abs(rawNetDiff) : 0m;

        var posCommissionRate = netCollectibleTl > 0m &&
                                request.PaymentMethod.StartsWith("KART", StringComparison.OrdinalIgnoreCase)
            ? request.PosCommissionPercent
            : 0m;
        var posCommissionTl = Math.Round(netCollectibleTl * (posCommissionRate / 100m), 2);

        var effectiveNetRevenueTl = grossSalePriceTl - posCommissionTl;
        var minimumAllowedSaleTl = Math.Round(productGoldCostTl * (1m + request.MinMarginPercent / 100m), 2);
        var netProfitTl = Math.Round(effectiveNetRevenueTl - productGoldCostTl, 2);
        var netProfitHasGrams = hasSell > 0m ? Math.Round(netProfitTl / hasSell, 3) : 0m;

        // ZARARINA SATIŞ ENGELİ (AllowBelowMargin == true ise kullanıcı açıkça onaylamıştır; engelleme!)
        if (!request.AllowBelowMargin && effectiveNetRevenueTl < minimumAllowedSaleTl)
        {
            var shortage = Math.Round(minimumAllowedSaleTl - effectiveNetRevenueTl, 2);
            return (false, new PosCheckoutResponseDto
            {
                Success = false,
                BlockedByLossGuard = true,
                TransactionType = transactionType,
                Message = $"ZARARINA SATIŞ ENGELİ: POS komisyonu düşüldükten sonraki net satış ({effectiveNetRevenueTl:N2} ₺), minimum %{request.MinMarginPercent:N1} marjlı taban fiyatın ({minimumAllowedSaleTl:N2} ₺) {shortage:N2} ₺ altında kalıyor!",
                UsedHasSellRate = hasSell,
                UsedHasBuyRate = hasBuy,
                PureGoldGramsSold = pureGoldSold,
                ProductGoldCostTl = productGoldCostTl,
                MinimumAllowedSaleTl = minimumAllowedSaleTl,
                GrossSalePriceTl = grossSalePriceTl,
                ScrapTotalPureHasGrams = scrapPureHasGrams,
                ScrapDeductionTl = scrapDeductionTl,
                PosCommissionTl = posCommissionTl,
                NetCollectibleTl = netCollectibleTl,
                NetPayableToCustomerTl = netPayableToCustomerTl,
                NetProfitTl = netProfitTl,
                NetProfitHasGrams = netProfitHasGrams
            });
        }

        // Prefix: istekte varsa onu, yoksa aktif POS ayarındaki prefix'i (veya varsayılan TZG-) kullan
        var salePrefix = await ResolveSalePrefixAsync(request.InvoicePrefix, cancellationToken);
        var saleEvrakNo = $"{salePrefix}{trNow:yyyyMMdd-HHmmss}";
        string? takasBozumEvrakNo = isTakas ? $"BZM-{trNow:yyyyMMdd-HHmmss}" : null;

        var saleDesc = isTakas
            ? $"{itemDetailText} | Takas Bağlantılı Bozum: {takasBozumEvrakNo} (-{scrapDeductionTl:N2} ₺) | Kilitli Has: {hasSell:N2} ₺"
            : $"{itemDetailText} | Kilitli Has: {hasSell:N2} ₺";

        var saleUnitPrice = invoiceQuantity > 0m ? Math.Round(grossSalePriceTl / invoiceQuantity, 2) : grossSalePriceTl;
        var saleInvoiceReq = BuildV5InvoiceRequest(
            v5Ctx,
            invoiceType: 1,
            statusId: 1,
            documentNo: saleEvrakNo,
            issueDateStr: issueDateStr,
            description: saleDesc,
            lineName: productName,
            quantity: Math.Max(0.01m, invoiceQuantity),
            unitPrice: saleUnitPrice,
            taxPercent: request.TaxPercent ?? 0m,
            variantId: v5Ctx.SaleVariantId,
            subUnitId: v5Ctx.SaleSubUnitId,
            unitName: v5Ctx.SaleUnitName,
            barcode: v5Ctx.SaleBarcode,
            includeCashPayment: isCashPayment);

        var saleRes = await _v5.CreateInvoiceAsync(saleInvoiceReq, cancellationToken);
        if (saleRes.StatusCode == 401)
            return (true, new PosCheckoutResponseDto { Success = false, TransactionType = transactionType, Message = "Bilsoft V5 oturumu geçersiz (401)." });

        if (!saleRes.Success)
        {
            LogV5InvoiceFailure(isTakas ? "Takas-Satis" : "Satis", saleInvoiceReq, saleRes);
            return (false, new PosCheckoutResponseDto
            {
                Success = false,
                TransactionType = transactionType,
                Message = $"Bilsoft V5 satış faturası oluşturulamadı: {saleRes.Message ?? saleRes.Error?.Message}",
                UsedHasSellRate = hasSell,
                UsedHasBuyRate = hasBuy,
                PureGoldGramsSold = pureGoldSold,
                ProductGoldCostTl = productGoldCostTl,
                MinimumAllowedSaleTl = minimumAllowedSaleTl,
                GrossSalePriceTl = grossSalePriceTl,
                ScrapTotalPureHasGrams = scrapPureHasGrams,
                ScrapDeductionTl = scrapDeductionTl,
                PosCommissionTl = posCommissionTl,
                NetCollectibleTl = netCollectibleTl,
                NetPayableToCustomerTl = netPayableToCustomerTl,
                NetProfitTl = netProfitTl,
                NetProfitHasGrams = netProfitHasGrams
            });
        }

        var finalSaleDocNo = !string.IsNullOrWhiteSpace(saleRes.Data?.DocumentNo) ? saleRes.Data!.DocumentNo : saleEvrakNo;
        await SaveLocalHasRateSnapshotAsync(finalSaleDocNo, "SATIS", customerName, grossSalePriceTl, productGoldCostTl, request.PaymentMethod, saleDesc, hasSell, saleRes.Data?.InvoiceId, cancellationToken);

        BilsoftInvoiceDto? createdBozumDto = null;
        string? finalBozumDocNo = null;

        if (isTakas && takasBozumEvrakNo is not null)
        {
            var bozumDesc = $"BOZUM (Takas Alışı • {finalSaleDocNo}): {string.Join(" + ", scrapDescParts)} | Kasaya Giren Has: {scrapPureHasGrams:N3} gr • Has Alış: {hasBuy:N2} ₺";
            var bozumInvoiceReq = BuildV5InvoiceRequest(
                v5Ctx,
                invoiceType: 2,
                statusId: 2,
                documentNo: takasBozumEvrakNo,
                issueDateStr: issueDateStr,
                description: bozumDesc,
                lineName: $"Takas Bozum Alışı ({scrapPureHasGrams:N3} gr Has)",
                quantity: 1m,
                unitPrice: scrapDeductionTl,
                taxPercent: 0m,
                variantId: v5Ctx.BozumVariantId,
                subUnitId: v5Ctx.BozumSubUnitId,
                unitName: v5Ctx.BozumUnitName,
                barcode: v5Ctx.BozumBarcode,
                includeCashPayment: isCashPayment);

            var bozumRes = await _v5.CreateInvoiceAsync(bozumInvoiceReq, cancellationToken);
            if (!bozumRes.Success)
            {
                LogV5InvoiceFailure("Takas-Bozum", bozumInvoiceReq, bozumRes);
                return (false, new PosCheckoutResponseDto
                {
                    Success = false,
                    TransactionType = transactionType,
                    EvrakNo = finalSaleDocNo,
                    Message = $"Satış faturası ({finalSaleDocNo}) Bilsoft V5'e işlendi ancak Takas Bozum (ALIŞ) faturası reddedildi: {bozumRes.Message ?? bozumRes.Error?.Message}",
                    UsedHasSellRate = hasSell,
                    UsedHasBuyRate = hasBuy,
                    PureGoldGramsSold = pureGoldSold,
                    ProductGoldCostTl = productGoldCostTl,
                    MinimumAllowedSaleTl = minimumAllowedSaleTl,
                    GrossSalePriceTl = grossSalePriceTl,
                    ScrapTotalPureHasGrams = scrapPureHasGrams,
                    ScrapDeductionTl = scrapDeductionTl,
                    PosCommissionTl = posCommissionTl,
                    NetCollectibleTl = netCollectibleTl,
                    NetPayableToCustomerTl = netPayableToCustomerTl,
                    NetProfitTl = netProfitTl,
                    NetProfitHasGrams = netProfitHasGrams
                });
            }

            finalBozumDocNo = !string.IsNullOrWhiteSpace(bozumRes.Data?.DocumentNo) ? bozumRes.Data!.DocumentNo : takasBozumEvrakNo;
            await SaveLocalHasRateSnapshotAsync(finalBozumDocNo, "ALIS", customerName, scrapDeductionTl, scrapDeductionTl, "Takas Mahsup", bozumDesc, hasBuy, bozumRes.Data?.InvoiceId, cancellationToken);

            var bozumHasEq = hasBuy > 0m ? Math.Round(scrapDeductionTl / hasBuy, 3) : Math.Round(scrapPureHasGrams, 3);
            createdBozumDto = new BilsoftInvoiceDto
            {
                Id = bozumRes.Data?.InvoiceId ?? 0,
                EvrakNo = finalBozumDocNo,
                FaturaTuru = "ALIS",
                IsBozum = true,
                Unvan = customerName,
                FatTarih = DateTime.UtcNow,
                Toplam = scrapDeductionTl,
                GToplam = scrapDeductionTl,
                Maliyet = scrapDeductionTl,
                OdemeSekli = "Takas Mahsup",
                ParaBirimi = "TL",
                Aciklama = bozumDesc,
                SyncedToBilsoft = true,
                HasRateAtDate = hasBuy,
                HasEquivalentGrams = bozumHasEq,
                SignedTl = -scrapDeductionTl,
                SignedHasGrams = -bozumHasEq
            };
        }

        var saleHasEq = hasSell > 0m ? Math.Round(grossSalePriceTl / hasSell, 3) : 0m;
        var createdSaleDto = new BilsoftInvoiceDto
        {
            Id = saleRes.Data?.InvoiceId ?? 0,
            EvrakNo = finalSaleDocNo,
            FaturaTuru = "SATIS",
            IsBozum = false,
            Unvan = customerName,
            FatTarih = DateTime.UtcNow,
            Toplam = grossSalePriceTl,
            GToplam = grossSalePriceTl,
            Maliyet = productGoldCostTl,
            OdemeSekli = request.PaymentMethod,
            ParaBirimi = "TL",
            Aciklama = saleDesc,
            SyncedToBilsoft = true,
            HasRateAtDate = hasSell,
            HasEquivalentGrams = saleHasEq,
            SignedTl = grossSalePriceTl,
            SignedHasGrams = saleHasEq
        };

        return (false, new PosCheckoutResponseDto
        {
            Success = true,
            TransactionType = transactionType,
            Message = isTakas
                ? $"Takas onaylandı! Satış ({finalSaleDocNo}) ve Bozum Alış ({finalBozumDocNo}) ayrı Bilsoft V5 faturaları olarak işlendi."
                : $"Satış onaylandı ve {finalSaleDocNo} evrak numarasıyla Bilsoft V5'e işlendi (Fatura ID: {saleRes.Data?.InvoiceId ?? 0}).",
            EvrakNo = finalSaleDocNo,
            BozumEvrakNo = finalBozumDocNo,
            SyncedToLiveBilsoft = true,
            UsedHasSellRate = hasSell,
            UsedHasBuyRate = hasBuy,
            PureGoldGramsSold = pureGoldSold,
            ProductGoldCostTl = productGoldCostTl,
            MinimumAllowedSaleTl = minimumAllowedSaleTl,
            GrossSalePriceTl = grossSalePriceTl,
            ScrapTotalPureHasGrams = scrapPureHasGrams,
            ScrapDeductionTl = scrapDeductionTl,
            PosCommissionTl = posCommissionTl,
            NetCollectibleTl = netCollectibleTl,
            NetPayableToCustomerTl = netPayableToCustomerTl,
            NetProfitTl = netProfitTl,
            NetProfitHasGrams = netProfitHasGrams,
            CreatedInvoice = createdSaleDto,
            CreatedBozumInvoice = createdBozumDto
        });
    }

    // ==================== 4. V5 FATURALAR (invoiceType 1 + 2) & HAS KÂR/ZARAR ANALİZİ ====================

    public async Task<(bool Unauthorized, List<BilsoftInvoiceDto> Invoices)> GetInvoicesAsync(
        CancellationToken cancellationToken = default)
    {
        if (!await HasActiveSessionAsync(cancellationToken))
            return (true, new List<BilsoftInvoiceDto>());

        var salesTask = FetchV5InvoicesByTypeAsync(invoiceType: 1, cancellationToken);
        var purchasesTask = FetchV5InvoicesByTypeAsync(invoiceType: 2, cancellationToken);
        await Task.WhenAll(salesTask, purchasesTask);

        if (salesTask.Result.Unauthorized || purchasesTask.Result.Unauthorized)
            return (true, new List<BilsoftInvoiceDto>());

        var combined = new List<BilsoftInvoiceDto>();
        combined.AddRange(salesTask.Result.Items);
        combined.AddRange(purchasesTask.Result.Items);

        // Tekrarlayan invoiceId / evrakNo varsa tekilleştir
        var deduped = combined
            .GroupBy(i => i.Id > 0 ? $"ID:{i.Id}" : $"DOC:{i.EvrakNo}:{i.FaturaTuru}", StringComparer.OrdinalIgnoreCase)
            .Select(g => g.First())
            .ToList();

        await EnrichInvoicesWithHasRatesAsync(deduped, cancellationToken);

        var sorted = deduped
            .OrderByDescending(i => i.FatTarih)
            .ThenByDescending(i => i.Id)
            .ToList();

        return (false, sorted);
    }

    public async Task<(bool Unauthorized, HasProfitLossAnalysisDto? Analysis)> GetHasAnalysisAsync(
        CancellationToken cancellationToken = default)
    {
        if (!await HasActiveSessionAsync(cancellationToken))
            return (true, null);

        await _rateCacheService.EnsureLoadedAsync(cancellationToken);
        var (unauth, invoices) = await GetInvoicesAsync(cancellationToken);
        if (unauth) return (true, null);

        var auth = _v5.GetAuthState();
        var liveHas = _rateCacheService.GetRateByCode("HAS");
        var currentHasSell = liveHas?.FinalSell > 0m ? liveHas.FinalSell : 6133.00m;
        var currentHasBuy = liveHas?.FinalBuy > 0m ? liveHas.FinalBuy : 6079.00m;

        var purchases = invoices.Where(i => i.FaturaTuru.Equals("ALIS", StringComparison.OrdinalIgnoreCase)).ToList();
        var sales = invoices.Where(i => !i.FaturaTuru.Equals("ALIS", StringComparison.OrdinalIgnoreCase)).ToList();

        var totalPurchaseTl = purchases.Sum(i => i.GToplam);
        var totalSalesTl = sales.Sum(i => i.GToplam);
        var netTlProfit = Math.Round(totalSalesTl - totalPurchaseTl, 2);

        var totalPurchaseHas = Math.Round(purchases.Sum(i => i.HasEquivalentGrams), 3);
        var totalSalesHas = Math.Round(sales.Sum(i => i.HasEquivalentGrams), 3);
        var netHasGrams = Math.Round(totalSalesHas - totalPurchaseHas, 3);

        var netHasValueTodayTl = Math.Round(netHasGrams * currentHasSell, 2);
        var nominalVsRealGapTl = Math.Round(netTlProfit - netHasValueTodayTl, 2);
        var isEroding = netHasGrams < 0m;

        var trCulture = CultureInfo.GetCultureInfo("tr-TR");
        string headline;
        string detail;

        if (invoices.Count == 0)
        {
            headline = "Henüz analiz edilecek Bilsoft V5 alış veya satış faturası bulunmuyor.";
            detail = "Tezgah POS veya Bilsoft V5 ekranından satış ya da bozum faturası kestiğinizde Has Altın kâr/zarar analizi burada otomatik oluşur.";
        }
        else if (netTlProfit > 0m && netHasGrams < 0m)
        {
            headline = $"TL'de +{netTlProfit.ToString("N0", trCulture)} ₺ kârdasınız ama kur artışı nedeniyle sermayeniz has bazında {netHasGrams.ToString("N2", trCulture)} gr eridi!";
            detail = $"Nominal TL bilançosu kâr gösterse de, sattığınız altını bugünkü Has Altın kuru ({currentHasSell.ToString("N2", trCulture)} ₺/gr) ile yerine koymak için {Math.Abs(netHasValueTodayTl).ToString("N0", trCulture)} ₺ ek sermaye gerekiyor.";
        }
        else if (netHasGrams >= 0m)
        {
            headline = $"Gerçek sermayeniz has altın bazında +{netHasGrams.ToString("N2", trCulture)} gr büyüdü (TL Kârı: {(netTlProfit >= 0 ? "+" : "")}{netTlProfit.ToString("N0", trCulture)} ₺).";
            detail = $"Alış/bozum ve satış faturalarınızın işlem tarihlerindeki Has Altın karşılıklarına göre bugünkü güncel değerle +{netHasValueTodayTl.ToString("N0", trCulture)} ₺ reel altın sermaye artışı sağladınız.";
        }
        else
        {
            headline = $"Hem TL ({netTlProfit.ToString("N0", trCulture)} ₺) hem Has Altın ({netHasGrams.ToString("N2", trCulture)} gr) bazında açık görünüyor.";
            detail = "Alış ve bozum tutarlarınız mevcut satış faturalarınızın üzerinde; kalan fiziksel stoklar satıldıkça has dengesi pozitife dönecektir.";
        }

        var conn = new BilsoftConnectionStatusDto
        {
            BaseUrl = auth.BaseUrl,
            ApiVersion = "V5",
            ApiKullaniciAdi = auth.SelectedBranchId is not null ? $"Şube #{auth.SelectedBranchId}" : "Bilsoft V5",
            IsApiKeyVerified = auth.Connected,
            IsLiveConnected = auth.Connected,
            HasCompanyCredentials = auth.Connected,
            Mode = auth.Connected ? "BILSOFT_V5_LIVE" : "DISCONNECTED",
            StatusMessage = auth.StatusMessage,
            TokenExpiresAtUtc = auth.ExpiresAt,
            InvoiceCount = invoices.Count
        };

        return (false, new HasProfitLossAnalysisDto
        {
            Connection = conn,
            CurrentHasSellRate = currentHasSell,
            CurrentHasBuyRate = currentHasBuy,
            PurchaseCount = purchases.Count,
            SalesCount = sales.Count,
            TotalPurchaseTl = Math.Round(totalPurchaseTl, 2),
            TotalSalesTl = Math.Round(totalSalesTl, 2),
            NetTlProfit = netTlProfit,
            TotalPurchaseHasGrams = totalPurchaseHas,
            TotalSalesHasGrams = totalSalesHas,
            NetHasGrams = netHasGrams,
            NetHasValueTodayTl = netHasValueTodayTl,
            NominalVsRealGapTl = nominalVsRealGapTl,
            IsCapitalEroding = isEroding,
            HeadlineMessage = headline,
            DetailMessage = detail,
            Invoices = invoices
        });
    }

    // ==================== PRIVATE HELPERS ====================

    private async Task<(bool Unauthorized, List<BilsoftInvoiceDto> Items)> FetchV5InvoicesByTypeAsync(
        int invoiceType,
        CancellationToken cancellationToken)
    {
        var res = await _v5.GetInvoiceListByTypeAsync(new { invoiceType }, cancellationToken);
        if (res.StatusCode == 401)
            return (true, new List<BilsoftInvoiceDto>());

        var rawItems = ExtractArrayItems(res.Data ?? res.RawRoot);

        // Eğer V5 sunucusu pagingOptions + veri zarfı bekliyorsa ikincil sorgu dene
        if (!res.Success || rawItems.Count == 0)
        {
            var pagedRes = await _v5.GetInvoiceListByTypeAsync(new
            {
                pagingOptions = new { pageNumber = 0, pageSize = 100 },
                veri = new { invoiceType }
            }, cancellationToken);

            if (pagedRes.StatusCode == 401)
                return (true, new List<BilsoftInvoiceDto>());

            if (pagedRes.Success)
            {
                var pagedItems = ExtractArrayItems(pagedRes.Data ?? pagedRes.RawRoot);
                if (pagedItems.Count > 0) rawItems = pagedItems;
            }
        }

        var list = new List<BilsoftInvoiceDto>();
        foreach (var el in rawItems)
        {
            var id = ReadIntAny(el, "invoiceId", "id");
            var docNo = ReadStringAny(el, "documentNo", "evrakNo", "invoiceNo", "belgeNo") ?? $"V5-{id}";
            var itemType = ReadIntAny(el, "invoiceType", "type");
            if (itemType <= 0) itemType = invoiceType;

            var isPurchase = itemType == 2 || docNo.StartsWith("BZM-", StringComparison.OrdinalIgnoreCase);
            var isBozum = itemType == 2 || docNo.StartsWith("BZM-", StringComparison.OrdinalIgnoreCase);

            var grandTotal = ReadDecimalAny(el, "grandTotal", "generalTotal", "totalAmount", "netTotal", "gtoplam", "gToplam", "total", "amount", "payableAmount");
            var subTotal = ReadDecimalAny(el, "subTotal", "lineExtensionAmount", "toplam", "total");
            if (grandTotal <= 0m && subTotal > 0m) grandTotal = subTotal;
            if (subTotal <= 0m && grandTotal > 0m) subTotal = grandTotal;

            var taxTotal = ReadDecimalAny(el, "taxTotal", "totalTax", "kdv", "vatTotal");
            var title = ReadStringAny(el, "currentTitle", "currentName", "title", "unvan", "customerName") ?? "Bilsoft V5 Cari";
            var desc = ReadStringAny(el, "description", "aciklama", "note") ?? string.Empty;
            var dateStr = ReadStringAny(el, "issueDate", "invoiceDate", "date", "fatTarih", "createdDate") ?? string.Empty;
            var payment = ReadStringAny(el, "paymentTypeName", "paymentType", "odemeSekli") ?? "Peşin";
            var currency = ReadStringAny(el, "currencyCode", "currency", "paraBirimi") ?? "TRY";

            list.Add(new BilsoftInvoiceDto
            {
                Id = id,
                EvrakNo = docNo,
                FaturaTuru = isPurchase ? "ALIS" : "SATIS",
                IsBozum = isBozum,
                Unvan = title,
                FatTarih = ParseV5Date(dateStr),
                Toplam = subTotal,
                Kdv = taxTotal,
                GToplam = grandTotal,
                Maliyet = ReadDecimalAny(el, "cost", "maliyet"),
                OdemeSekli = payment,
                ParaBirimi = currency,
                Aciklama = desc,
                SyncedToBilsoft = true
            });
        }

        return (false, list);
    }

    private async Task EnrichInvoicesWithHasRatesAsync(List<BilsoftInvoiceDto> invoices, CancellationToken cancellationToken)
    {
        if (invoices.Count == 0) return;

        using var scope = _scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        var hasItemId = await db.MarketItems
            .AsNoTracking()
            .Where(m => m.Code == "HAS")
            .Select(m => m.Id)
            .FirstOrDefaultAsync(cancellationToken);

        var hasHistory = hasItemId == 0
            ? new List<PriceHistory>()
            : await db.PriceHistories
                .AsNoTracking()
                .Where(h => h.ItemId == hasItemId)
                .OrderBy(h => h.RecordedAt)
                .ToListAsync(cancellationToken);

        // POS'tan kesilen faturaların işlem anındaki kilitli Has kurunu evrakNo ile eşleştir
        var localHasRates = await db.BilsoftInvoices
            .AsNoTracking()
            .Where(i => i.HasRateAtDate.HasValue && i.HasRateAtDate.Value > 0m)
            .Select(i => new { i.EvrakNo, Rate = i.HasRateAtDate!.Value })
            .ToListAsync(cancellationToken);

        var localRateMap = new Dictionary<string, decimal>(StringComparer.OrdinalIgnoreCase);
        foreach (var item in localHasRates)
        {
            if (!string.IsNullOrWhiteSpace(item.EvrakNo) && !localRateMap.ContainsKey(item.EvrakNo))
                localRateMap[item.EvrakNo] = item.Rate;
        }

        var liveHas = _rateCacheService.GetRateByCode("HAS");
        var fallbackHasSell = liveHas?.FinalSell > 0m ? liveHas.FinalSell : 6133.00m;
        var fallbackHasBuy = liveHas?.FinalBuy > 0m ? liveHas.FinalBuy : 6079.00m;

        foreach (var inv in invoices)
        {
            if (inv.EvrakNo.StartsWith("BZM-", StringComparison.OrdinalIgnoreCase))
                inv.IsBozum = true;

            if (inv.HasRateAtDate <= 0m &&
                !string.IsNullOrWhiteSpace(inv.EvrakNo) &&
                localRateMap.TryGetValue(inv.EvrakNo, out var savedRate))
            {
                inv.HasRateAtDate = savedRate;
            }

            if (inv.HasRateAtDate <= 0m)
            {
                if (hasHistory.Count > 0)
                {
                    var nearest = hasHistory.MinBy(p => Math.Abs((p.RecordedAt - inv.FatTarih).TotalMinutes));
                    if (inv.IsBozum)
                    {
                        inv.HasRateAtDate = nearest is not null && nearest.FinalBuy > 0m ? nearest.FinalBuy : fallbackHasBuy;
                    }
                    else
                    {
                        inv.HasRateAtDate = nearest is not null && nearest.FinalSell > 0m ? nearest.FinalSell : fallbackHasSell;
                    }
                }
                else
                {
                    inv.HasRateAtDate = inv.IsBozum ? fallbackHasBuy : fallbackHasSell;
                }
            }

            var hasGrams = inv.HasRateAtDate > 0m
                ? Math.Round(inv.GToplam / inv.HasRateAtDate, 3)
                : 0m;
            var isPurchase = inv.FaturaTuru.Equals("ALIS", StringComparison.OrdinalIgnoreCase);

            inv.HasEquivalentGrams = hasGrams;
            inv.SignedTl = isPurchase ? -inv.GToplam : inv.GToplam;
            inv.SignedHasGrams = isPurchase ? -hasGrams : hasGrams;
        }
    }

    private sealed class ResolvedV5CheckoutContext
    {
        public bool Unauthorized { get; set; }
        public string? ErrorMessage { get; set; }
        public int? BranchId { get; set; }
        public int CurrentId { get; set; }
        public BilsoftV5InvoiceCurrentSnapshotDto CurrentSnapshot { get; set; } = new();
        public int? SafeId { get; set; }
        public string SafeName { get; set; } = string.Empty;
        public int CurrencyId { get; set; }
        public int TaxId { get; set; }
        public string TaxName { get; set; } = "KDV";
        public int? TaxTypeId { get; set; }
        public int SaleVariantId { get; set; }
        public int SaleSubUnitId { get; set; }
        public string SaleUnitName { get; set; } = "ADET";
        public string SaleBarcode { get; set; } = string.Empty;
        public int BozumVariantId { get; set; }
        public int BozumSubUnitId { get; set; }
        public string BozumUnitName { get; set; } = "ADET";
        public string BozumBarcode { get; set; } = string.Empty;
    }

    private async Task<ResolvedV5CheckoutContext> ResolveLiveV5ContextAsync(
        BilsoftV5PosCheckoutRequest request,
        string customerName,
        CancellationToken cancellationToken)
    {
        var curTask = _v5.GetCurrentSelectionListAsync(new { }, cancellationToken);
        var safeTask = _v5.GetSafeListWithBalanceAsync(null, cancellationToken);
        var currListTask = _v5.GetCurrencyListAsync(new { }, cancellationToken);
        var taxTask = _v5.GetTaxListAsync(new { }, cancellationToken);
        var varTask = _v5.GetStockVariantListWithBalanceAsync(new { }, cancellationToken);
        var selTask = _v5.GetStockVariantSelectionListAsync(
            new BilsoftV5StockVariantSelectionRequest
            {
                PagingOptions = new BilsoftV5PagingOptionsDto { PageNumber = 0, PageSize = 100 }
            },
            cancellationToken);
        await Task.WhenAll(curTask, safeTask, currListTask, taxTask, varTask, selTask);

        if (curTask.Result.StatusCode == 401 || safeTask.Result.StatusCode == 401 ||
            currListTask.Result.StatusCode == 401 || taxTask.Result.StatusCode == 401)
        {
            return new ResolvedV5CheckoutContext { Unauthorized = true };
        }

        var ctx = new ResolvedV5CheckoutContext();
        var auth = _v5.GetAuthState();
        if (int.TryParse(auth.SelectedBranchId, out var activeBranchId) && activeBranchId > 0)
            ctx.BranchId = activeBranchId;

        // 1. Cari (currentId + temiz currents[] snapshot — 0/geçersiz FK alanı gönderme)
        var currents = ExtractArrayItems(curTask.Result.Data ?? curTask.Result.RawRoot);
        JsonElement? matchedCurrent = null;
        if (request.CurrentId is > 0)
        {
            matchedCurrent = currents.FirstOrDefault(c => ReadIntAny(c, "currentId", "id") == request.CurrentId.Value);
        }

        var isGenericCustomerName = string.IsNullOrWhiteSpace(customerName) ||
            customerName.Equals("Perakende Müşteri", StringComparison.OrdinalIgnoreCase);

        if ((!matchedCurrent.HasValue || matchedCurrent.Value.ValueKind == JsonValueKind.Undefined) && !isGenericCustomerName)
        {
            matchedCurrent = currents.FirstOrDefault(c =>
                (ReadStringAny(c, "title", "name", "unvan") ?? string.Empty)
                    .Contains(customerName, StringComparison.OrdinalIgnoreCase));
        }
        if ((!matchedCurrent.HasValue || matchedCurrent.Value.ValueKind == JsonValueKind.Undefined) && currents.Count > 0)
        {
            // "Perakende Müşteri" gibi serbest metinde önce gerçek Peşin / Perakende / Genel carisini seç
            matchedCurrent = currents.FirstOrDefault(c =>
            {
                var title = ReadStringAny(c, "title", "name", "unvan") ?? string.Empty;
                return title.Contains("Peşin", StringComparison.OrdinalIgnoreCase) ||
                       title.Contains("Pesin", StringComparison.OrdinalIgnoreCase) ||
                       title.Contains("Perakende", StringComparison.OrdinalIgnoreCase) ||
                       title.Contains("Genel", StringComparison.OrdinalIgnoreCase) ||
                       title.Contains("Muhtelif", StringComparison.OrdinalIgnoreCase);
            });
        }
        if ((!matchedCurrent.HasValue || matchedCurrent.Value.ValueKind == JsonValueKind.Undefined) && currents.Count > 0)
        {
            matchedCurrent = currents[0];
        }

        var resolvedCurrentId = request.CurrentId is > 0
            ? request.CurrentId.Value
            : (matchedCurrent.HasValue ? ReadIntAny(matchedCurrent.Value, "currentId", "id") : 0);

        if (resolvedCurrentId <= 0)
        {
            return new ResolvedV5CheckoutContext
            {
                ErrorMessage = "Bilsoft V5 hesabında geçerli bir cari bulunamadı. Önce Stok, Rapor & Ayarlar sekmesinden bir cari oluşturun."
            };
        }

        ctx.CurrentId = resolvedCurrentId;
        if (matchedCurrent.HasValue && matchedCurrent.Value.ValueKind == JsonValueKind.Object)
        {
            var c = matchedCurrent.Value;
            ctx.CurrentSnapshot = new BilsoftV5InvoiceCurrentSnapshotDto
            {
                Id = resolvedCurrentId,
                Title = ReadStringAny(c, "title", "name", "unvan") ?? customerName,
                Code = ReadStringAny(c, "code", "currentCode") ?? string.Empty,
                TaxNo = ReadStringAny(c, "taxNo", "vergiNo") ?? string.Empty,
                TaxOffice = ReadStringAny(c, "taxOffice") ?? string.Empty,
                TaxOfficeId = ReadPositiveNullableIntAny(c, "taxOfficeId"),
                GroupName = ReadStringAny(c, "groupName", "currentGroupName") ?? string.Empty,
                Authorised = ReadStringAny(c, "authorised") ?? string.Empty,
                Identifications = new List<JsonElement>(),
                Addresses = new List<BilsoftV5InvoiceCurrentAddressDto>(),
                Details = new List<BilsoftV5InvoiceCurrentDetailDto>()
            };
        }
        else
        {
            ctx.CurrentSnapshot = new BilsoftV5InvoiceCurrentSnapshotDto
            {
                Id = resolvedCurrentId,
                Title = customerName
            };
        }

        // 2. Kasa (safeId + safeName)
        var safes = ExtractArrayItems(safeTask.Result.Data ?? safeTask.Result.RawRoot);
        JsonElement? matchedSafe = null;
        if (request.SafeId is > 0)
        {
            matchedSafe = safes.FirstOrDefault(s => ReadIntAny(s, "safeId", "id") == request.SafeId.Value);
        }
        if ((!matchedSafe.HasValue || matchedSafe.Value.ValueKind == JsonValueKind.Undefined) && safes.Count > 0)
        {
            matchedSafe = safes[0];
        }
        ctx.SafeId = request.SafeId is > 0
            ? request.SafeId.Value
            : (matchedSafe.HasValue ? ReadPositiveNullableIntAny(matchedSafe.Value, "safeId", "id") : null);
        ctx.SafeName = matchedSafe.HasValue
            ? (ReadStringAny(matchedSafe.Value, "name", "safeName", "title") ?? string.Empty)
            : string.Empty;

        // 3. Para Birimi (mainCurrencyId / currencyId)
        var currencies = ExtractArrayItems(currListTask.Result.Data ?? currListTask.Result.RawRoot);
        JsonElement? matchedCurrency = null;
        if (request.CurrencyId is > 0)
        {
            matchedCurrency = currencies.FirstOrDefault(c => ReadIntAny(c, "currencyId", "id") == request.CurrencyId.Value);
        }
        if (!matchedCurrency.HasValue || matchedCurrency.Value.ValueKind == JsonValueKind.Undefined)
        {
            matchedCurrency = currencies.FirstOrDefault(c =>
            {
                var code = ReadStringAny(c, "currencyCode", "code", "kod") ?? string.Empty;
                return code.Equals("TRY", StringComparison.OrdinalIgnoreCase) ||
                       code.Equals("TL", StringComparison.OrdinalIgnoreCase);
            });
        }
        if ((!matchedCurrency.HasValue || matchedCurrency.Value.ValueKind == JsonValueKind.Undefined) && currencies.Count > 0)
        {
            matchedCurrency = currencies[0];
        }

        ctx.CurrencyId = request.CurrencyId is > 0
            ? request.CurrencyId.Value
            : (matchedCurrency.HasValue ? ReadIntAny(matchedCurrency.Value, "currencyId", "id") : 0);

        if (ctx.CurrencyId <= 0)
        {
            return new ResolvedV5CheckoutContext
            {
                ErrorMessage = "Bilsoft V5 para birimi (currencyId) listesi okunamadı."
            };
        }

        // 4. Vergi (taxId, taxName, taxTypeId — 0 yerine null)
        var taxes = ExtractArrayItems(taxTask.Result.Data ?? taxTask.Result.RawRoot);
        JsonElement? matchedTax = null;
        if (request.TaxId is > 0)
        {
            matchedTax = taxes.FirstOrDefault(t => ReadIntAny(t, "taxId", "id") == request.TaxId.Value);
        }
        if ((!matchedTax.HasValue || matchedTax.Value.ValueKind == JsonValueKind.Undefined) && taxes.Count > 0)
        {
            matchedTax = taxes.FirstOrDefault(t =>
                (ReadStringAny(t, "taxName", "name", "ad") ?? string.Empty)
                    .Contains("KDV", StringComparison.OrdinalIgnoreCase));
            if (!matchedTax.HasValue || matchedTax.Value.ValueKind == JsonValueKind.Undefined)
                matchedTax = taxes[0];
        }

        ctx.TaxId = request.TaxId is > 0
            ? request.TaxId.Value
            : (matchedTax.HasValue ? ReadIntAny(matchedTax.Value, "taxId", "id") : 0);
        ctx.TaxName = matchedTax.HasValue
            ? (ReadStringAny(matchedTax.Value, "taxName", "name", "ad") ?? "KDV")
            : "KDV";
        ctx.TaxTypeId = request.TaxTypeId is > 0
            ? request.TaxTypeId
            : (matchedTax.HasValue ? ExtractTaxTypeId(matchedTax.Value) : null);

        // 5. Gerçek Varyant & Alt Birim (stockVariantId + stockSubUnitId birlikte çözülür)
        var variants = ExtractArrayItems(varTask.Result.Data ?? varTask.Result.RawRoot);
        var selectionVariants = ExtractArrayItems(selTask.Result.Data ?? selTask.Result.RawRoot);
        var selectionByVariantId = new Dictionary<int, JsonElement>();
        foreach (var sv in selectionVariants)
        {
            var svId = ReadIntAny(sv, "stockVariantId", "variantId", "id");
            if (svId > 0) selectionByVariantId[svId] = sv;
        }
        if (variants.Count == 0 && selectionVariants.Count > 0)
        {
            variants = selectionVariants;
        }

        JsonElement? saleVariant = null;
        if (request.StockVariantId is > 0)
        {
            saleVariant = variants.FirstOrDefault(v => ReadIntAny(v, "stockVariantId", "variantId", "id") == request.StockVariantId.Value);
        }
        if ((!saleVariant.HasValue || saleVariant.Value.ValueKind == JsonValueKind.Undefined) && request.StockId is > 0)
        {
            saleVariant = variants.FirstOrDefault(v => ReadIntAny(v, "stockId", "parentStockId") == request.StockId.Value);
        }
        if ((!saleVariant.HasValue || saleVariant.Value.ValueKind == JsonValueKind.Undefined) && !string.IsNullOrWhiteSpace(request.ProductCode))
        {
            saleVariant = variants.FirstOrDefault(v =>
                ExtractStockCode(v).Equals(request.ProductCode, StringComparison.OrdinalIgnoreCase));
        }
        if ((!saleVariant.HasValue || saleVariant.Value.ValueKind == JsonValueKind.Undefined) && !string.IsNullOrWhiteSpace(request.ProductName))
        {
            saleVariant = variants.FirstOrDefault(v =>
                (ReadStringAny(v, "stockVariantName", "variantName", "stockName", "name") ?? string.Empty)
                    .Contains(request.ProductName, StringComparison.OrdinalIgnoreCase));
        }
        if ((!saleVariant.HasValue || saleVariant.Value.ValueKind == JsonValueKind.Undefined) && variants.Count > 0)
        {
            saleVariant = variants[0];
        }

        var (resolvedSaleVariantId, resolvedSaleSubUnitId, resolvedSaleUnitName, resolvedSaleBarcode) =
            await ResolveRealVariantAndSubUnitAsync(
                saleVariant,
                request.StockVariantId,
                request.StockSubUnitId,
                request.StockId,
                selectionByVariantId,
                cancellationToken);

        ctx.SaleVariantId = resolvedSaleVariantId;
        ctx.SaleSubUnitId = resolvedSaleSubUnitId;
        ctx.SaleUnitName = resolvedSaleUnitName;
        ctx.SaleBarcode = resolvedSaleBarcode;

        // Bozum için hurda/bozum/has varyantı varsa onu, yoksa ilk uygun varyantı gerçek stockSubUnitId ile çöz
        JsonElement? bozumVariant = null;
        if (variants.Count > 0)
        {
            bozumVariant = variants.FirstOrDefault(v =>
            {
                var n = ReadStringAny(v, "stockVariantName", "variantName", "stockName", "name") ?? string.Empty;
                return n.Contains("Hurda", StringComparison.OrdinalIgnoreCase) ||
                       n.Contains("Bozum", StringComparison.OrdinalIgnoreCase) ||
                       n.Contains("Has", StringComparison.OrdinalIgnoreCase);
            });
            if (!bozumVariant.HasValue || bozumVariant.Value.ValueKind == JsonValueKind.Undefined)
                bozumVariant = variants[0];
        }

        if (bozumVariant.HasValue && bozumVariant.Value.ValueKind == JsonValueKind.Object)
        {
            var bozumVid = ReadIntAny(bozumVariant.Value, "stockVariantId", "variantId", "id");
            if (bozumVid > 0 && bozumVid == ctx.SaleVariantId && ctx.SaleSubUnitId > 0)
            {
                ctx.BozumVariantId = ctx.SaleVariantId;
                ctx.BozumSubUnitId = ctx.SaleSubUnitId;
                ctx.BozumUnitName = ctx.SaleUnitName;
                ctx.BozumBarcode = ctx.SaleBarcode;
            }
            else
            {
                var (bVarId, bSubId, bUnit, bBarcode) = await ResolveRealVariantAndSubUnitAsync(
                    bozumVariant,
                    null,
                    null,
                    null,
                    selectionByVariantId,
                    cancellationToken);
                ctx.BozumVariantId = bVarId > 0 ? bVarId : ctx.SaleVariantId;
                ctx.BozumSubUnitId = bSubId > 0 ? bSubId : ctx.SaleSubUnitId;
                ctx.BozumUnitName = bUnit;
                ctx.BozumBarcode = bBarcode;
            }
        }
        else
        {
            ctx.BozumVariantId = ctx.SaleVariantId;
            ctx.BozumSubUnitId = ctx.SaleSubUnitId;
            ctx.BozumUnitName = ctx.SaleUnitName;
            ctx.BozumBarcode = ctx.SaleBarcode;
        }

        return ctx;
    }

    /// <summary>
    /// Varyantın gerçek stockVariantId ve stockSubUnitId değerlerini
    /// variants/with-balance -> variants/selection-list -> variants/by-barcode -> Stock/form/{stockId} sırasıyla çözer.
    /// </summary>
    private async Task<(int VariantId, int SubUnitId, string UnitName, string Barcode)> ResolveRealVariantAndSubUnitAsync(
        JsonElement? matchedVariant,
        int? requestedVariantId,
        int? requestedSubUnitId,
        int? requestedStockId,
        Dictionary<int, JsonElement> selectionByVariantId,
        CancellationToken cancellationToken)
    {
        var hasVariantObj = matchedVariant.HasValue && matchedVariant.Value.ValueKind == JsonValueKind.Object;
        var variantId = hasVariantObj
            ? ReadIntAny(matchedVariant!.Value, "stockVariantId", "variantId", "id")
            : (requestedVariantId is > 0 ? requestedVariantId.Value : 0);

        var stockId = hasVariantObj
            ? ReadIntAny(matchedVariant!.Value, "stockId", "parentStockId")
            : 0;
        if (stockId <= 0 && requestedStockId is > 0)
            stockId = requestedStockId.Value;

        var subUnitId = requestedSubUnitId is > 0 ? requestedSubUnitId.Value : 0;
        var unitName = hasVariantObj
            ? (ReadStringAny(matchedVariant!.Value, "unitName", "stockSubUnitName", "birim") ?? string.Empty)
            : string.Empty;
        var barcode = hasVariantObj ? ExtractBarcode(matchedVariant!.Value) : string.Empty;

        if (subUnitId <= 0 && hasVariantObj)
            subUnitId = ExtractSubUnitId(matchedVariant!.Value);

        if (variantId > 0 && selectionByVariantId.TryGetValue(variantId, out var selEl))
        {
            if (subUnitId <= 0) subUnitId = ExtractSubUnitId(selEl);
            if (stockId <= 0) stockId = ReadIntAny(selEl, "stockId", "parentStockId");
            if (string.IsNullOrWhiteSpace(barcode)) barcode = ExtractBarcode(selEl);
            if (string.IsNullOrWhiteSpace(unitName))
                unitName = ReadStringAny(selEl, "unitName", "stockSubUnitName", "birim") ?? string.Empty;
        }

        // 1. Barkod varsa /api/StockVariant/getwithbarcode üzerinden gerçek stockVariantId & stockSubUnitId çöz
        if (subUnitId <= 0 && !string.IsNullOrWhiteSpace(barcode))
        {
            try
            {
                var byBarcodeRes = await _v5.GetStockVariantWithBarcodeAsync(
                    new BilsoftV5BarcodeLookupRequest { Barcode = barcode },
                    cancellationToken);

                var bRoot = byBarcodeRes.Data ?? byBarcodeRes.RawRoot;
                if (byBarcodeRes.Success && bRoot.HasValue)
                {
                    var bItem = bRoot.Value.ValueKind == JsonValueKind.Array && bRoot.Value.GetArrayLength() > 0
                        ? bRoot.Value[0]
                        : bRoot.Value;

                    var bVid = ReadIntAny(bItem, "stockVariantId", "variantId", "id");
                    if (bVid > 0) variantId = bVid;
                    var bSub = ExtractSubUnitId(bItem);
                    if (bSub > 0) subUnitId = bSub;
                    if (stockId <= 0) stockId = ReadIntAny(bItem, "stockId", "parentStockId");
                    if (string.IsNullOrWhiteSpace(unitName))
                        unitName = ReadStringAny(bItem, "unitName", "stockSubUnitName", "birim") ?? string.Empty;
                }
            }
            catch (Exception ex)
            {
                _logger.LogDebug(ex, "Could not resolve stockSubUnitId via getwithbarcode.");
            }
        }

        // 2. Hâlâ stockSubUnitId yoksa /api/Stock/form/{stockId} üzerinden gerçek varyant + alt birim ID'sini oku
        if (subUnitId <= 0 && stockId > 0)
        {
            try
            {
                var formRes = await _v5.GetStockFormAsync(stockId, cancellationToken);
                var fRoot = formRes.Data ?? formRes.RawRoot;
                if (formRes.Success && fRoot.HasValue && fRoot.Value.ValueKind == JsonValueKind.Object)
                {
                    if (TryGetProp(fRoot.Value, "variants", out var fVars) && fVars.ValueKind == JsonValueKind.Array && fVars.GetArrayLength() > 0)
                    {
                        JsonElement chosenVar = fVars[0];
                        if (variantId > 0)
                        {
                            foreach (var fv in fVars.EnumerateArray())
                            {
                                if (ReadIntAny(fv, "stockVariantId", "variantId", "id") == variantId)
                                {
                                    chosenVar = fv;
                                    break;
                                }
                            }
                        }

                        var fVid = ReadIntAny(chosenVar, "stockVariantId", "variantId", "id");
                        if (fVid > 0) variantId = fVid;
                        var fSub = ExtractSubUnitId(chosenVar);
                        if (fSub > 0) subUnitId = fSub;
                        if (string.IsNullOrWhiteSpace(barcode)) barcode = ExtractBarcode(chosenVar);
                        if (string.IsNullOrWhiteSpace(unitName))
                            unitName = ReadStringAny(chosenVar, "unitName", "stockSubUnitName", "birim") ?? string.Empty;
                    }
                    else
                    {
                        var fSub = ExtractSubUnitId(fRoot.Value);
                        if (fSub > 0) subUnitId = fSub;
                    }
                }
            }
            catch (Exception ex)
            {
                _logger.LogDebug(ex, "Could not resolve stockSubUnitId via Stock/form/{StockId}.", stockId);
            }
        }

        return (
            variantId,
            subUnitId,
            string.IsNullOrWhiteSpace(unitName) ? "ADET" : unitName,
            barcode);
    }

    private void LogV5InvoiceFailure(
        string phase,
        BilsoftV5CreateInvoiceRequest req,
        BilsoftV5CreateInvoiceResultDto res)
    {
        var firstLine = req.Lines.FirstOrDefault();
        var firstTax = firstLine?.Taxes.FirstOrDefault();
        var firstPayment = req.Payments.FirstOrDefault();

        _logger.LogWarning(
            "Bilsoft V5 invoice create rejected. Phase={Phase}, InvoiceType={InvoiceType}, StatusId={StatusId}, DocumentNo={DocumentNo}, CurrentId={CurrentId}, SafeId={SafeId}, MainCurrencyId={MainCurrencyId}, CurrencyId={CurrencyId}, StockVariantId={StockVariantId}, StockSubUnitId={StockSubUnitId}, TaxId={TaxId}, TaxTypeId={TaxTypeId}, CurrentsCount={CurrentsCount}, DeliveryAddressCurrentId={DeliveryAddressCurrentId}, HttpStatus={HttpStatus}, V5Code={V5Code}, V5Message={V5Message}, CorrelationId={CorrelationId}",
            phase,
            req.InvoiceType,
            req.StatusId,
            req.DocumentNo,
            req.CurrentId,
            firstPayment?.SafeId,
            req.MainCurrencyId,
            req.CurrencyId,
            firstLine?.StockTransaction?.StockVariantId,
            firstLine?.StockSubUnitId ?? firstLine?.StockTransaction?.StockSubUnitId,
            firstTax?.TaxId,
            firstTax?.TaxTypeId,
            req.Currents?.Count ?? 0,
            req.DeliveryAddress?.CurrentId,
            res.StatusCode,
            res.Code ?? res.Error?.Code ?? "-",
            res.Message ?? res.Error?.Message ?? "-",
            res.Error?.CorrelationId ?? "-");
    }

    private static BilsoftV5CreateInvoiceRequest BuildV5InvoiceRequest(
        ResolvedV5CheckoutContext ctx,
        int invoiceType,
        int statusId,
        string documentNo,
        string issueDateStr,
        string description,
        string lineName,
        decimal quantity,
        decimal unitPrice,
        decimal taxPercent,
        int variantId,
        int subUnitId,
        string unitName,
        string barcode,
        bool includeCashPayment)
    {
        var lineTotal = Math.Round(quantity * unitPrice * (1m + (taxPercent / 100m)), 2);

        var payments = new List<BilsoftV5InvoicePaymentDto>();
        if (includeCashPayment && ctx.SafeId.HasValue && ctx.SafeId.Value > 0 && lineTotal > 0m)
        {
            payments.Add(new BilsoftV5InvoicePaymentDto
            {
                Id = null,
                PaymentTypeId = 1, // Doğrulanan V5 peşin kasa ödeme tipi
                Amount = lineTotal,
                SafeId = ctx.SafeId.Value,
                SafeName = ctx.SafeName,
                BankAccountId = null,
                BankAccountName = null,
                DueDate = issueDateStr,
                Description = invoiceType == 2 ? "Peşin bozum ödemesi" : "Peşin tahsilat"
            });
        }

        var lineTaxes = new List<BilsoftV5InvoiceLineTaxDto>();
        if (ctx.TaxId > 0)
        {
            lineTaxes.Add(new BilsoftV5InvoiceLineTaxDto
            {
                Id = null,
                TaxId = ctx.TaxId,
                TaxName = ctx.TaxName,
                TaxPercent = taxPercent,
                IsIncluded = false,
                TaxTypeId = ctx.TaxTypeId
            });
        }

        return new BilsoftV5CreateInvoiceRequest
        {
            MainCurrencyId = ctx.CurrencyId,
            CurrencyId = ctx.CurrencyId,
            InvoiceType = invoiceType,
            SourceOfferOrderId = null,
            StatusId = statusId,
            IssueDate = issueDateStr,
            ShipmentDate = issueDateStr,
            DocumentNo = documentNo,
            Multiplier = 1m,
            CurrentId = ctx.CurrentId,
            Description = description,
            Precision = 2,
            IsExportRegistered = false,
            Stoppage = new BilsoftV5InvoiceStoppageDto(),
            Payments = payments,
            Currents = new List<BilsoftV5InvoiceCurrentSnapshotDto> { ctx.CurrentSnapshot },
            Lines = new List<BilsoftV5InvoiceLineDto>
            {
                new()
                {
                    Id = null,
                    Name = lineName,
                    Barcode = barcode,
                    Quantity = quantity,
                    UnitPrice = unitPrice,
                    Multiplier = 1m,
                    StockSubUnitId = subUnitId > 0 ? subUnitId : null,
                    StockSubUnitName = unitName,
                    StockSubUnitUblCode = "C62",
                    UnitName = unitName,
                    CurrencyId = ctx.CurrencyId,
                    Taxes = lineTaxes,
                    StockTransaction = (variantId > 0 && subUnitId > 0)
                        ? new BilsoftV5InvoiceStockTransactionDto
                        {
                            Id = null,
                            StockVariantId = variantId,
                            StockSubUnitId = subUnitId
                        }
                        : null
                }
            },
            DeliveryAddress = new BilsoftV5InvoiceDeliveryAddressDto
            {
                InvoiceId = null,
                CurrentId = ctx.CurrentId,
                BranchId = ctx.BranchId,
                SubeId = ctx.BranchId,
                Id = null,
                Title = ctx.CurrentSnapshot.Title,
                IsDelivery = true,
                IsDefault = false
            }
        };
    }

    private async Task<string> ResolveSalePrefixAsync(string? requestedPrefix, CancellationToken cancellationToken)
    {
        if (!string.IsNullOrWhiteSpace(requestedPrefix))
            return requestedPrefix.Trim().ToUpperInvariant();

        try
        {
            using var scope = _scopeFactory.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var activePrefix = await db.PosSettingProfiles
                .AsNoTracking()
                .Where(p => p.IsActive && !string.IsNullOrWhiteSpace(p.InvoicePrefix))
                .OrderByDescending(p => p.IsDefault)
                .ThenBy(p => p.Id)
                .Select(p => p.InvoicePrefix)
                .FirstOrDefaultAsync(cancellationToken);

            if (!string.IsNullOrWhiteSpace(activePrefix))
                return activePrefix.Trim().ToUpperInvariant();
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "Could not resolve POS profile prefix; falling back to TZG-.");
        }

        return "TZG-";
    }

    private async Task SaveLocalHasRateSnapshotAsync(
        string evrakNo,
        string faturaTuru,
        string unvan,
        decimal gToplam,
        decimal maliyet,
        string odemeSekli,
        string aciklama,
        decimal hasRateAtDate,
        int? externalId,
        CancellationToken cancellationToken)
    {
        try
        {
            using var scope = _scopeFactory.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var exists = await db.BilsoftInvoices.AnyAsync(i => i.EvrakNo == evrakNo, cancellationToken);
            if (exists) return;

            db.BilsoftInvoices.Add(new BilsoftInvoiceRecord
            {
                ExternalId = externalId,
                EvrakNo = evrakNo,
                FaturaTuru = faturaTuru,
                Unvan = unvan,
                FatTarih = DateTime.UtcNow,
                Toplam = gToplam,
                Kdv = 0m,
                GToplam = gToplam,
                Maliyet = maliyet,
                OdemeSekli = odemeSekli,
                ParaBirimi = "TL",
                Aciklama = aciklama.Length > 580 ? aciklama[..580] : aciklama,
                HasRateAtDate = hasRateAtDate,
                SyncedToBilsoft = true
            });
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "Could not save local Has rate metadata for {EvrakNo}.", evrakNo);
        }
    }

    // ==================== JSON PARSING HELPERS ====================

    private static List<JsonElement> ExtractArrayItems(JsonElement? element)
    {
        var list = new List<JsonElement>();
        if (!element.HasValue) return list;
        var el = element.Value;

        if (el.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in el.EnumerateArray()) list.Add(item.Clone());
            return list;
        }

        if (el.ValueKind == JsonValueKind.Object)
        {
            foreach (var key in new[] { "items", "list", "data", "records", "results", "rows" })
            {
                if (TryGetProp(el, key, out var child) && child.ValueKind == JsonValueKind.Array)
                {
                    foreach (var item in child.EnumerateArray()) list.Add(item.Clone());
                    return list;
                }
            }
        }

        return list;
    }

    private static bool TryGetProp(JsonElement obj, string name, out JsonElement val)
    {
        if (obj.ValueKind == JsonValueKind.Object)
        {
            if (obj.TryGetProperty(name, out val)) return true;
            foreach (var p in obj.EnumerateObject())
            {
                if (string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase))
                {
                    val = p.Value;
                    return true;
                }
            }
        }
        val = default;
        return false;
    }

    private static string? ReadStringAny(JsonElement el, params string[] keys)
    {
        foreach (var k in keys)
        {
            if (TryGetProp(el, k, out var p))
            {
                if (p.ValueKind == JsonValueKind.String)
                {
                    var s = p.GetString()?.Trim();
                    if (!string.IsNullOrWhiteSpace(s)) return s;
                }
                else if (p.ValueKind == JsonValueKind.Number)
                {
                    return p.GetRawText();
                }
            }
        }
        return null;
    }

    private static int ReadIntAny(JsonElement el, params string[] keys) =>
        ReadNullableIntAny(el, keys) ?? 0;

    private static int? ReadNullableIntAny(JsonElement el, params string[] keys)
    {
        foreach (var k in keys)
        {
            if (TryGetProp(el, k, out var p))
            {
                if (p.ValueKind == JsonValueKind.Number && p.TryGetInt32(out var n)) return n;
                if (p.ValueKind == JsonValueKind.String && int.TryParse(p.GetString(), out var pn)) return pn;
            }
        }
        return null;
    }

    private static decimal ReadDecimalAny(JsonElement el, params string[] keys)
    {
        foreach (var k in keys)
        {
            if (TryGetProp(el, k, out var p))
            {
                if (p.ValueKind == JsonValueKind.Number && p.TryGetDecimal(out var d)) return d;
                if (p.ValueKind == JsonValueKind.String)
                {
                    var raw = p.GetString()?.Trim();
                    if (string.IsNullOrWhiteSpace(raw)) continue;

                    // Hem "1250.50" hem Türkçe "1.250,50" / "1250,50" formatlarını destekle
                    if (raw.Contains(',') && !raw.Contains('.'))
                    {
                        if (decimal.TryParse(raw, NumberStyles.Any, CultureInfo.GetCultureInfo("tr-TR"), out var trd))
                            return trd;
                    }
                    else if (raw.Contains('.') && raw.Contains(','))
                    {
                        var lastComma = raw.LastIndexOf(',');
                        var lastDot = raw.LastIndexOf('.');
                        var culture = lastComma > lastDot
                            ? CultureInfo.GetCultureInfo("tr-TR")
                            : CultureInfo.InvariantCulture;
                        if (decimal.TryParse(raw, NumberStyles.Any, culture, out var mixed))
                            return mixed;
                    }

                    if (decimal.TryParse(raw, NumberStyles.Any, CultureInfo.InvariantCulture, out var pd))
                        return pd;
                }
            }
        }
        return 0m;
    }

    private static int ExtractVariantId(JsonElement el)
    {
        var direct = ReadIntAny(el, "stockVariantId", "variantId");
        if (direct > 0) return direct;
        if (TryGetProp(el, "variants", out var arr) && arr.ValueKind == JsonValueKind.Array && arr.GetArrayLength() > 0)
            return ReadIntAny(arr[0], "stockVariantId", "variantId", "id");
        return 0;
    }

    private static int? ReadPositiveNullableIntAny(JsonElement el, params string[] keys)
    {
        var val = ReadNullableIntAny(el, keys);
        return val is > 0 ? val : null;
    }

    private static int? ExtractTaxTypeId(JsonElement taxEl)
    {
        var direct = ReadPositiveNullableIntAny(taxEl, "taxTypeId", "typeId");
        if (direct.HasValue) return direct;
        if (TryGetProp(taxEl, "taxType", out var tt) && tt.ValueKind == JsonValueKind.Object)
            return ReadPositiveNullableIntAny(tt, "taxTypeId", "id");
        return null;
    }

    private static int ExtractSubUnitId(JsonElement el)
    {
        var direct = ReadIntAny(el, "stockSubUnitId", "subUnitId", "defaultSubUnitId", "mainSubUnitId");
        if (direct > 0) return direct;

        foreach (var singleKey in new[] { "stockSubUnit", "defaultSubUnit", "mainSubUnit", "subUnit" })
        {
            if (TryGetProp(el, singleKey, out var obj) && obj.ValueKind == JsonValueKind.Object)
            {
                var sid = ReadIntAny(obj, "stockSubUnitId", "subUnitId", "id");
                if (sid > 0) return sid;
            }
        }

        foreach (var arrKey in new[] { "subUnits", "stockSubUnits" })
        {
            if (TryGetProp(el, arrKey, out var subs) && subs.ValueKind == JsonValueKind.Array)
            {
                foreach (var s in subs.EnumerateArray())
                {
                    var sid = ReadIntAny(s, "stockSubUnitId", "subUnitId", "id");
                    if (sid > 0) return sid;
                }
            }
        }

        if (TryGetProp(el, "variants", out var vars) && vars.ValueKind == JsonValueKind.Array)
        {
            foreach (var v in vars.EnumerateArray())
            {
                var sid = ExtractSubUnitId(v);
                if (sid > 0) return sid;
            }
        }

        return 0;
    }

    private static string ExtractBarcode(JsonElement el)
    {
        var direct = ReadStringAny(el, "barcode", "barcodeNo", "barkod", "firstBarcode");
        if (!string.IsNullOrWhiteSpace(direct)) return direct;
        if (TryGetProp(el, "barcodes", out var bArr) && bArr.ValueKind == JsonValueKind.Array && bArr.GetArrayLength() > 0)
        {
            var b = bArr[0];
            if (b.ValueKind == JsonValueKind.String) return b.GetString()?.Trim() ?? string.Empty;
            var val = ReadStringAny(b, "barcode", "barcodeNo", "value");
            if (!string.IsNullOrWhiteSpace(val)) return val;
        }
        if (TryGetProp(el, "subUnits", out var subs) && subs.ValueKind == JsonValueKind.Array && subs.GetArrayLength() > 0)
            return ExtractBarcode(subs[0]);
        if (TryGetProp(el, "variants", out var vars) && vars.ValueKind == JsonValueKind.Array && vars.GetArrayLength() > 0)
            return ExtractBarcode(vars[0]);
        return string.Empty;
    }

    private static string ExtractStockCode(JsonElement el)
    {
        var direct = ReadStringAny(el, "stockCode", "code", "kod", "customCode");
        if (!string.IsNullOrWhiteSpace(direct)) return direct;
        if (TryGetProp(el, "customCodes", out var cc) && cc.ValueKind == JsonValueKind.Array && cc.GetArrayLength() > 0)
        {
            var val = ReadStringAny(cc[0], "value", "code");
            if (!string.IsNullOrWhiteSpace(val)) return val;
        }
        return string.Empty;
    }

    private static string ExtractCategoryName(JsonElement el, Dictionary<int, string> map)
    {
        var direct = ReadStringAny(el, "categoryName", "stockCategoryName", "kategoriAdi", "groupName");
        if (!string.IsNullOrWhiteSpace(direct)) return direct;
        var cid = ReadIntAny(el, "categoryId", "stockCategoryId");
        if (cid > 0 && map.TryGetValue(cid, out var name)) return name;
        if (TryGetProp(el, "categories", out var cats) && cats.ValueKind == JsonValueKind.Array && cats.GetArrayLength() > 0)
        {
            var cName = ReadStringAny(cats[0], "name", "categoryName", "stockCategoryName");
            if (!string.IsNullOrWhiteSpace(cName)) return cName;
            var firstId = ReadIntAny(cats[0], "stockCategoryId", "categoryId", "id");
            if (firstId > 0 && map.TryGetValue(firstId, out var mapped)) return mapped;
        }
        return string.Empty;
    }

    private static decimal ExtractPrice(JsonElement el, bool isPurchase)
    {
        var direct = isPurchase
            ? ReadDecimalAny(el,
                "purchasePrice", "buyingPrice", "buyPrice", "purchaseUnitPrice",
                "firstPurchasePrice", "defaultPurchasePrice", "costPrice",
                "alisFiyat", "alisFiyati", "aFiyat")
            : ReadDecimalAny(el,
                "sellPrice", "sellingPrice", "salePrice", "salesPrice", "saleUnitPrice",
                "firstSalePrice", "defaultSalePrice",
                "satisFiyat", "satisFiyati", "sFiyat", "unitPrice", "price");
        if (direct > 0m) return direct;

        foreach (var arrKey in new[] { "prices", "stockPrices", "variantPrices", "subUnitPrices" })
        {
            if (TryGetProp(el, arrKey, out var prices) && prices.ValueKind == JsonValueKind.Array)
            {
                foreach (var p in prices.EnumerateArray())
                {
                    var matched = false;
                    if (TryGetProp(p, "isPurchase", out var ip) && ip.ValueKind is JsonValueKind.True or JsonValueKind.False)
                    {
                        matched = ip.GetBoolean() == isPurchase;
                    }
                    else if (TryGetProp(p, "isSale", out var isSale) && isSale.ValueKind is JsonValueKind.True or JsonValueKind.False)
                    {
                        matched = isSale.GetBoolean() == !isPurchase;
                    }
                    else
                    {
                        var pType = ReadStringAny(p, "priceType", "type", "priceTypeName") ?? string.Empty;
                        if (!string.IsNullOrWhiteSpace(pType))
                        {
                            var looksPurchase = pType.Contains("purchase", StringComparison.OrdinalIgnoreCase)
                                                || pType.Contains("buy", StringComparison.OrdinalIgnoreCase)
                                                || pType.Contains("alis", StringComparison.OrdinalIgnoreCase)
                                                || pType.Contains("alış", StringComparison.OrdinalIgnoreCase);
                            var looksSale = pType.Contains("sale", StringComparison.OrdinalIgnoreCase)
                                            || pType.Contains("sell", StringComparison.OrdinalIgnoreCase)
                                            || pType.Contains("satis", StringComparison.OrdinalIgnoreCase)
                                            || pType.Contains("satış", StringComparison.OrdinalIgnoreCase);
                            matched = isPurchase ? looksPurchase : looksSale;
                        }
                    }

                    if (matched)
                    {
                        var val = ReadDecimalAny(p, "price", "unitPrice", "amount", "value", "fiyat", "priceWithTax", "netPrice");
                        if (val > 0m) return val;
                    }
                }
            }
        }

        foreach (var singleKey in new[] { "stockSubUnit", "defaultSubUnit", "mainSubUnit", "stockVariant" })
        {
            if (TryGetProp(el, singleKey, out var nestedObj) && nestedObj.ValueKind == JsonValueKind.Object)
            {
                var nestedPrice = ExtractPrice(nestedObj, isPurchase);
                if (nestedPrice > 0m) return nestedPrice;
            }
        }

        if (TryGetProp(el, "subUnits", out var subs) && subs.ValueKind == JsonValueKind.Array)
        {
            foreach (var sub in subs.EnumerateArray())
            {
                var subPrice = ExtractPrice(sub, isPurchase);
                if (subPrice > 0m) return subPrice;
            }
        }

        if (TryGetProp(el, "variants", out var vars) && vars.ValueKind == JsonValueKind.Array)
        {
            foreach (var v in vars.EnumerateArray())
            {
                var varPrice = ExtractPrice(v, isPurchase);
                if (varPrice > 0m) return varPrice;
            }
        }

        return 0m;
    }

    private static DateTime ParseV5Date(string raw)
    {
        if (DateTime.TryParse(raw, CultureInfo.InvariantCulture, DateTimeStyles.AssumeLocal, out var dt))
            return dt.ToUniversalTime();
        if (DateTime.TryParse(raw, CultureInfo.GetCultureInfo("tr-TR"), DateTimeStyles.AssumeLocal, out var trDt))
            return trDt.ToUniversalTime();
        return DateTime.UtcNow;
    }

    private static decimal InferMilyemFromName(string name)
    {
        if (name.Contains("24", StringComparison.OrdinalIgnoreCase) || name.Contains("Has", StringComparison.OrdinalIgnoreCase)) return 0.995m;
        if (name.Contains("22", StringComparison.OrdinalIgnoreCase) || name.Contains("Çeyrek", StringComparison.OrdinalIgnoreCase) || name.Contains("Ata", StringComparison.OrdinalIgnoreCase)) return 0.916m;
        if (name.Contains("18", StringComparison.OrdinalIgnoreCase)) return 0.750m;
        if (name.Contains("14", StringComparison.OrdinalIgnoreCase)) return 0.585m;
        if (name.Contains("8 Ayar", StringComparison.OrdinalIgnoreCase)) return 0.333m;
        return 0.916m;
    }

    private static decimal InferGramFromName(string name)
    {
        if (name.Contains("Çeyrek", StringComparison.OrdinalIgnoreCase)) return 1.75m;
        if (name.Contains("Yarım", StringComparison.OrdinalIgnoreCase)) return 3.50m;
        if (name.Contains("Gremse", StringComparison.OrdinalIgnoreCase)) return 17.50m;
        if (name.Contains("Cumhuriyet", StringComparison.OrdinalIgnoreCase) || name.Contains("Ata", StringComparison.OrdinalIgnoreCase)) return 7.216m;
        if (name.Contains("Tam", StringComparison.OrdinalIgnoreCase)) return 7.00m;
        return 1m;
    }
}
