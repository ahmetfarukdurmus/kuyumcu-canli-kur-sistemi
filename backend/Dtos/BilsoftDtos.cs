using System.ComponentModel.DataAnnotations;

namespace KuyumcuKur.Api.Dtos;

public sealed class BilsoftConnectionStatusDto
{
    public string BaseUrl { get; set; } = string.Empty;
    public string ApiVersion { get; set; } = "V4";
    public string ApiKullaniciAdi { get; set; } = string.Empty;
    public bool IsApiKeyVerified { get; set; }
    public bool IsLiveConnected { get; set; }
    public bool HasCompanyCredentials { get; set; }
    public string Mode { get; set; } = "LOCAL_MIRROR";
    public string StatusMessage { get; set; } = string.Empty;
    public DateTime? TokenExpiresAtUtc { get; set; }
    public int StockCount { get; set; }
    public int InvoiceCount { get; set; }
}

public sealed class BilsoftConfigureRequest
{
    public string? BaseUrl { get; set; }
    public string? VergiNumarasi { get; set; }
    public string? KullaniciAdi { get; set; }
    public string? KullaniciSifre { get; set; }
    public string? VeritabaniAd { get; set; }
    public string? DonemYil { get; set; }
    public string? SubeAd { get; set; }
}

public sealed class BilsoftStockDto
{
    public int Id { get; set; }
    public string Kod { get; set; } = string.Empty;
    public string Ad { get; set; } = string.Empty;
    public string Grup { get; set; } = string.Empty;
    public decimal AFiyat { get; set; }
    public decimal SFiyat { get; set; }
    public string Birim { get; set; } = "GR";
    public string KdvOran { get; set; } = "0";
    public string Barkod { get; set; } = string.Empty;
    public decimal Milyem { get; set; } = 0.916m;
    public decimal GramAgirlik { get; set; } = 1m;
    public string Aciklama { get; set; } = string.Empty;
    public bool SyncedToBilsoft { get; set; }
}

public sealed class BilsoftInvoiceDto
{
    public int Id { get; set; }
    public string EvrakNo { get; set; } = string.Empty;
    public string FaturaTuru { get; set; } = "SATIS";
    public string Unvan { get; set; } = string.Empty;
    public DateTime FatTarih { get; set; }
    public decimal Toplam { get; set; }
    public decimal Kdv { get; set; }
    public decimal GToplam { get; set; }
    public decimal Maliyet { get; set; }
    public string OdemeSekli { get; set; } = "Nakit";
    public string ParaBirimi { get; set; } = "TL";
    public string Aciklama { get; set; } = string.Empty;
    public bool SyncedToBilsoft { get; set; }
    public bool IsBozum { get; set; }

    // Has Altın Analiz alanları
    public decimal HasRateAtDate { get; set; }
    public decimal HasEquivalentGrams { get; set; }
    public decimal SignedTl { get; set; }
    public decimal SignedHasGrams { get; set; }
}

public sealed class HasProfitLossAnalysisDto
{
    public BilsoftConnectionStatusDto Connection { get; set; } = new();
    public decimal CurrentHasSellRate { get; set; }
    public decimal CurrentHasBuyRate { get; set; }

    public int PurchaseCount { get; set; }
    public int SalesCount { get; set; }

    public decimal TotalPurchaseTl { get; set; }
    public decimal TotalSalesTl { get; set; }
    public decimal NetTlProfit { get; set; }

    public decimal TotalPurchaseHasGrams { get; set; }
    public decimal TotalSalesHasGrams { get; set; }
    public decimal NetHasGrams { get; set; }

    public decimal NetHasValueTodayTl { get; set; }
    public decimal NominalVsRealGapTl { get; set; }

    public bool IsCapitalEroding { get; set; }
    public string HeadlineMessage { get; set; } = string.Empty;
    public string DetailMessage { get; set; } = string.Empty;

    public List<BilsoftInvoiceDto> Invoices { get; set; } = new();
}

public sealed class SeedDemoResultDto
{
    public bool Success { get; set; }
    public bool SyncedToLiveBilsoft { get; set; }
    public int StocksCreated { get; set; }
    public int InvoicesCreated { get; set; }
    public string Message { get; set; } = string.Empty;
    public List<string> Errors { get; set; } = new();
}

public sealed class PosLockedItemRateDto
{
    public string Code { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public decimal Buy { get; set; }
    public decimal Sell { get; set; }
    public int DecimalPlaces { get; set; } = 2;
}

public sealed class PosRateLockDto
{
    public string LockId { get; set; } = string.Empty;
    public DateTime LockedAtUtc { get; set; }
    public DateTime ExpiresAtUtc { get; set; }
    public int DurationSeconds { get; set; } = 60;
    public decimal HasBuy { get; set; }
    public decimal HasSell { get; set; }
    public decimal GramBuy { get; set; }
    public decimal GramSell { get; set; }
    public decimal Ayar22Buy { get; set; }
    public decimal Ayar22Sell { get; set; }
    public decimal CeyrekBuy { get; set; }
    public decimal CeyrekSell { get; set; }
    public Dictionary<string, PosLockedItemRateDto> LockedItems { get; set; } = new(StringComparer.OrdinalIgnoreCase);
}

public sealed class PosScrapGoldLineDto
{
    /// <summary>
    /// GRAM (Terazi Hurdası) veya SARRAFIYE (Adet Sarrafiye Bozumu)
    /// </summary>
    public string ScrapMode { get; set; } = "GRAM";

    public string Label { get; set; } = "22 Ayar Hurda";

    /// <summary>
    /// SARRAFIYE modunda kullanılan vitrin kur kodu (örn: CEYREK_ESKI, YARIM_ESKI, TAM_ESKI)
    /// </summary>
    public string? RateCode { get; set; }

    [Range(0, 100000)]
    public decimal Quantity { get; set; } = 1m;

    [Range(0, 100000)]
    public decimal Grams { get; set; }

    /// <summary>
    /// 22 Ayar = 0.916, 18 Ayar = 0.750, 14 Ayar = 0.585, 8 Ayar = 0.333, 24 Ayar = 0.995
    /// </summary>
    [Range(0.1, 1.0)]
    public decimal Milyem { get; set; } = 0.916m;
}

public sealed class PosCheckoutRequest
{
    public string? LockId { get; set; }

    /// <summary>
    /// İşlem türü: Satis | SadeceBozum | Takas
    /// </summary>
    public string TransactionType { get; set; } = "Satis";

    /// <summary>
    /// SARRAFIYE (Mod A: Adet + Vitrin Canlı Satış Kuru) veya GRAM (Mod B: Terazi Gram + Milyem + İşçilik)
    /// </summary>
    public string SaleMode { get; set; } = "GRAM";

    /// <summary>
    /// Mod A için canlı piyasa kur kodu (CEYREK_YENI, YARIM_YENI, TAM_YENI, CUMHURIYET, GREMSE, GRAM_ALTIN)
    /// </summary>
    public string? RateCode { get; set; }

    [Range(0, 100000)]
    public decimal Quantity { get; set; } = 1m;

    [Required]
    [MaxLength(160)]
    public string CustomerName { get; set; } = "Perakende Müşteri";

    [MaxLength(160)]
    public string ProductName { get; set; } = string.Empty;

    public string? ProductCode { get; set; }

    [Range(0, 100000)]
    public decimal Grams { get; set; }

    [Range(0, 1.0)]
    public decimal PurityMilyem { get; set; } = 0.916m;

    [Range(0, 10000000)]
    public decimal LaborFeeTl { get; set; }

    [Range(0, 10000000)]
    public decimal DiscountTl { get; set; }

    /// <summary>
    /// Satıcının müşteriye verdiği nihai ürün satış fiyatı (hurda düşülmeden önce).
    /// 0 veya null verilirse sistem seçilen moda göre otomatik hesaplar.
    /// </summary>
    public decimal? OverrideSalePriceTl { get; set; }

    /// <summary>
    /// Minimum kâr marjı (%) — bu eşiğin altına düşülürse Zararına Satış Engeli devreye girer.
    /// </summary>
    [Range(0, 50)]
    public decimal MinMarginPercent { get; set; } = 2.0m;

    /// <summary>
    /// NAKIT, HAVALE, KART_TEK, KART_TAKSIT
    /// </summary>
    [Required]
    public string PaymentMethod { get; set; } = "NAKIT";

    [Range(0, 25)]
    public decimal PosCommissionPercent { get; set; }

    public List<PosScrapGoldLineDto> ScrapLines { get; set; } = new();
}

public sealed class PosCheckoutResponseDto
{
    public bool Success { get; set; }
    public bool BlockedByLossGuard { get; set; }
    public string Message { get; set; } = string.Empty;
    public string TransactionType { get; set; } = "Satis";

    public string EvrakNo { get; set; } = string.Empty;
    public string? BozumEvrakNo { get; set; }
    public bool SyncedToLiveBilsoft { get; set; }
    public decimal UsedHasSellRate { get; set; }
    public decimal UsedHasBuyRate { get; set; }

    public decimal PureGoldGramsSold { get; set; }
    public decimal ProductGoldCostTl { get; set; }
    public decimal MinimumAllowedSaleTl { get; set; }
    public decimal GrossSalePriceTl { get; set; }

    public decimal ScrapTotalPureHasGrams { get; set; }
    public decimal ScrapDeductionTl { get; set; }

    public decimal PosCommissionTl { get; set; }
    public decimal NetCollectibleTl { get; set; }
    public decimal NetPayableToCustomerTl { get; set; }
    public decimal NetProfitTl { get; set; }
    public decimal NetProfitHasGrams { get; set; }

    public BilsoftInvoiceDto? CreatedInvoice { get; set; }
    public BilsoftInvoiceDto? CreatedBozumInvoice { get; set; }
}
