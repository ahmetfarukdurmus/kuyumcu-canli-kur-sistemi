using System.ComponentModel.DataAnnotations;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace KuyumcuKur.Api.Dtos;

public sealed class BilsoftV5ErrorInfo
{
    public int StatusCode { get; set; }
    public string? Code { get; set; }
    public string? Message { get; set; }
    public string? CorrelationId { get; set; }
}

public sealed class BilsoftV5ApiResult
{
    public bool Success { get; set; }
    public int StatusCode { get; set; }
    public JsonElement? Data { get; set; }
    public JsonElement? RawRoot { get; set; }
    public BilsoftV5ErrorInfo? Error { get; set; }
}

public sealed class BilsoftV5BranchDto
{
    public string BranchId { get; set; } = string.Empty;
    public string BranchName { get; set; } = string.Empty;
    public string? TaxNo { get; set; }
    public string? CompanyName { get; set; }
}

public sealed class BilsoftV5AuthStateDto
{
    public string BaseUrl { get; set; } = string.Empty;
    public bool RequireRuntimeLogin { get; set; } = true;
    public bool IsConfigured { get; set; }
    public bool Connected { get; set; }
    public bool IsAuthenticated { get; set; }
    public bool HasAccessToken { get; set; }
    public bool HasRefreshToken { get; set; }
    public string TokenMasked { get; set; } = string.Empty;
    public string? SelectedBranchId { get; set; }
    public string? SelectedBranchName { get; set; }
    public DateTime? ExpiresAt { get; set; }
    public DateTime? TokenExpiresAtUtc { get; set; }
    public DateTime? RefreshTokenExpiresAtUtc { get; set; }
    public string StatusMessage { get; set; } = string.Empty;
    public List<BilsoftV5BranchDto> AvailableBranches { get; set; } = new();
}

public sealed class BilsoftV5LoginRequest
{
    public string? TaxNo { get; set; }
    public string? Username { get; set; }
    public string? Password { get; set; }
    public string? BranchId { get; set; }
}

public sealed class BilsoftV5AuthActionResponseDto
{
    public bool Success { get; set; }
    public bool Connected { get; set; }
    public DateTime? ExpiresAt { get; set; }
    public string? SelectedBranchId { get; set; }
    public string? SelectedBranchName { get; set; }
    public string Message { get; set; } = string.Empty;
    public List<BilsoftV5BranchDto> AvailableBranches { get; set; } = new();
}

public sealed class BilsoftV5TestResponseDto
{
    public bool Success { get; set; }
    public string Message { get; set; } = string.Empty;
    public BilsoftV5AuthStateDto Auth { get; set; } = new();

    public bool StocksSuccess { get; set; }
    public int StocksCount { get; set; }
    public List<JsonElement> StocksSample { get; set; } = new();
    public BilsoftV5ErrorInfo? StocksError { get; set; }

    public bool CurrentsSuccess { get; set; }
    public int CurrentsCount { get; set; }
    public List<JsonElement> CurrentsSample { get; set; } = new();
    public BilsoftV5ErrorInfo? CurrentsError { get; set; }
}

// ==================== POST /api/Stock/create DTOs ====================

public sealed class BilsoftV5CreateStockRequest
{
    [JsonPropertyName("name")]
    public string Name { get; set; } = string.Empty;

    [JsonPropertyName("stockBrandId")]
    public int StockBrandId { get; set; }

    [JsonPropertyName("stockTypeId")]
    public int StockTypeId { get; set; }

    [JsonPropertyName("categoryId")]
    public int CategoryId { get; set; }

    [JsonPropertyName("isActive")]
    public bool IsActive { get; set; } = true;

    [JsonPropertyName("categories")]
    public List<BilsoftV5CreateStockCategoryDto> Categories { get; set; } = new();

    [JsonPropertyName("variants")]
    public List<BilsoftV5CreateStockVariantDto> Variants { get; set; } = new();
}

public sealed class BilsoftV5CreateStockCategoryDto
{
    [JsonPropertyName("stockCategoryId")]
    public int StockCategoryId { get; set; }

    [JsonPropertyName("isActive")]
    public bool IsActive { get; set; } = true;
}

public sealed class BilsoftV5CreateStockVariantDto
{
    [JsonPropertyName("name")]
    public string Name { get; set; } = string.Empty;

    [JsonPropertyName("isActive")]
    public bool IsActive { get; set; } = true;

    [JsonPropertyName("isQuickAdd")]
    public bool IsQuickAdd { get; set; } = true;

    [JsonPropertyName("sellerItemIdentification")]
    public string SellerItemIdentification { get; set; } = string.Empty;

    [JsonPropertyName("buyerItemIdentification")]
    public string BuyerItemIdentification { get; set; } = string.Empty;

    [JsonPropertyName("customCodes")]
    public List<BilsoftV5StockVariantCustomCodeDto> CustomCodes { get; set; } = new();

    [JsonPropertyName("attributes")]
    public List<JsonElement> Attributes { get; set; } = new();

    [JsonPropertyName("subUnits")]
    public List<BilsoftV5StockSubUnitDto> SubUnits { get; set; } = new();

    [JsonPropertyName("openingBalance")]
    public JsonElement? OpeningBalance { get; set; }
}

public sealed class BilsoftV5StockVariantCustomCodeDto
{
    [JsonPropertyName("stockVariantCustomCodeValueId")]
    public int? StockVariantCustomCodeValueId { get; set; }

    [JsonPropertyName("stockVariantCustomCodeId")]
    public int? StockVariantCustomCodeId { get; set; }

    [JsonPropertyName("code")]
    public string Code { get; set; } = "Stock Code";

    [JsonPropertyName("value")]
    public string Value { get; set; } = string.Empty;
}

public sealed class BilsoftV5StockBarcodeDto
{
    [JsonPropertyName("barcodeId")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? BarcodeId { get; set; }

    [JsonPropertyName("barcode")]
    public string Barcode { get; set; } = string.Empty;

    [JsonPropertyName("barcodeType")]
    public int? BarcodeType { get; set; }

    [JsonPropertyName("isActive")]
    public bool IsActive { get; set; } = true;
}

public sealed class BilsoftV5StockSubUnitDto
{
    [JsonPropertyName("stockUnitId")]
    public int StockUnitId { get; set; }

    [JsonPropertyName("isActive")]
    public bool IsActive { get; set; } = true;

    [JsonPropertyName("barcodes")]
    public List<BilsoftV5StockBarcodeDto> Barcodes { get; set; } = new();

    [JsonPropertyName("prices")]
    public List<BilsoftV5StockPriceDto> Prices { get; set; } = new();
}

public sealed class BilsoftV5StockPriceDto
{
    [JsonPropertyName("price")]
    public decimal Price { get; set; }

    [JsonPropertyName("currencyId")]
    public int CurrencyId { get; set; }

    [JsonPropertyName("isPurchase")]
    public bool IsPurchase { get; set; }

    [JsonPropertyName("order")]
    public int Order { get; set; }

    [JsonPropertyName("description")]
    public string Description { get; set; } = string.Empty;

    [JsonPropertyName("isActive")]
    public bool IsActive { get; set; } = true;

    [JsonPropertyName("taxes")]
    public List<BilsoftV5StockPriceTaxDto> Taxes { get; set; } = new();
}

public sealed class BilsoftV5StockPriceTaxDto
{
    [JsonPropertyName("taxId")]
    public int TaxId { get; set; }

    [JsonPropertyName("rate")]
    public decimal Rate { get; set; }

    [JsonPropertyName("isIncluded")]
    public bool IsIncluded { get; set; } = true;

    [JsonPropertyName("isRateChangeable")]
    public bool IsRateChangeable { get; set; } = true;

    [JsonPropertyName("isActive")]
    public bool IsActive { get; set; } = true;
}

public sealed class BilsoftV5CreatedStockVariantDto
{
    [JsonPropertyName("stockVariantId")]
    public int StockVariantId { get; set; }

    [JsonPropertyName("name")]
    public string Name { get; set; } = string.Empty;

    [JsonPropertyName("stockSubUnitId")]
    public int StockSubUnitId { get; set; }
}

public sealed class BilsoftV5CreatedStockDataDto
{
    [JsonPropertyName("stockId")]
    public int StockId { get; set; }

    [JsonPropertyName("name")]
    public string Name { get; set; } = string.Empty;

    [JsonPropertyName("stockBrandId")]
    public int? StockBrandId { get; set; }

    [JsonPropertyName("categoryId")]
    public int? CategoryId { get; set; }

    [JsonPropertyName("categories")]
    public List<JsonElement> Categories { get; set; } = new();

    [JsonPropertyName("isActive")]
    public bool IsActive { get; set; }

    [JsonPropertyName("variants")]
    public List<BilsoftV5CreatedStockVariantDto> Variants { get; set; } = new();
}

public sealed class BilsoftV5CreateStockResultDto
{
    public bool Success { get; set; }
    public int StatusCode { get; set; }
    public string? Code { get; set; }
    public string? Message { get; set; }
    public string? GeneratedBarcode { get; set; }
    public BilsoftV5CreatedStockDataDto? Data { get; set; }
    public BilsoftV5ErrorInfo? Error { get; set; }
}

// ==================== StockVariant Barkod & Selection DTOs ====================

public sealed class BilsoftV5BarcodeLookupRequest
{
    [Required]
    [JsonPropertyName("barcode")]
    public string Barcode { get; set; } = string.Empty;

    [JsonPropertyName("branchIds")]
    public List<int>? BranchIds { get; set; }
}

public sealed class BilsoftV5GetWithBarcodePayload
{
    [JsonPropertyName("branchIds")]
    public List<int> BranchIds { get; set; } = new();

    [JsonPropertyName("veri")]
    public string Veri { get; set; } = string.Empty;
}

public sealed class BilsoftV5PagingOptionsDto
{
    [JsonPropertyName("pageNumber")]
    public int PageNumber { get; set; } = 0;

    [JsonPropertyName("pageSize")]
    public int PageSize { get; set; } = 15;
}

public sealed class BilsoftV5StockVariantSelectionFilterDto
{
    [JsonPropertyName("stockVariantIsActive")]
    public bool StockVariantIsActive { get; set; } = true;
}

public sealed class BilsoftV5StockVariantSelectionRequest
{
    [JsonPropertyName("pagingOptions")]
    public BilsoftV5PagingOptionsDto PagingOptions { get; set; } = new();

    [JsonPropertyName("veri")]
    public BilsoftV5StockVariantSelectionFilterDto Veri { get; set; } = new();

    [JsonPropertyName("aranacakKelime")]
    public string AranacakKelime { get; set; } = string.Empty;

    [JsonPropertyName("desc")]
    public bool Desc { get; set; } = true;

    [JsonPropertyName("orderBy")]
    public string OrderBy { get; set; } = "StockVariantId";

    [JsonPropertyName("branchIds")]
    public List<int> BranchIds { get; set; } = new();
}

// ==================== POST /api/current/create DTOs ====================

public sealed class BilsoftV5CreateCurrentRequest
{
    [JsonPropertyName("title")]
    public string Title { get; set; } = string.Empty;

    [JsonPropertyName("currentGroupId")]
    public int CurrentGroupId { get; set; }

    [JsonPropertyName("currentGroupName")]
    public string CurrentGroupName { get; set; } = string.Empty;

    [JsonPropertyName("taxNo")]
    public string TaxNo { get; set; } = string.Empty;

    [JsonPropertyName("taxOffice")]
    public string TaxOffice { get; set; } = string.Empty;

    [JsonPropertyName("detail")]
    public BilsoftV5CurrentDetailDto Detail { get; set; } = new();

    [JsonPropertyName("addresses")]
    public List<BilsoftV5CurrentAddressDto> Addresses { get; set; } = new();

    [JsonPropertyName("contacts")]
    public List<BilsoftV5CurrentContactDto> Contacts { get; set; } = new();

    [JsonPropertyName("tagIds")]
    public List<JsonElement> TagIds { get; set; } = new();

    [JsonPropertyName("tagLinks")]
    public List<JsonElement> TagLinks { get; set; } = new();

    [JsonPropertyName("identifications")]
    public List<JsonElement> Identifications { get; set; } = new();

    [JsonPropertyName("customCodes")]
    public List<JsonElement> CustomCodes { get; set; } = new();

    [JsonPropertyName("bankAccounts")]
    public List<JsonElement> BankAccounts { get; set; } = new();

    [JsonPropertyName("salesTerms")]
    public JsonElement? SalesTerms { get; set; }
}

public sealed class BilsoftV5CurrentDetailDto
{
    [JsonPropertyName("website")]
    public string Website { get; set; } = string.Empty;

    [JsonPropertyName("phone")]
    public string Phone { get; set; } = string.Empty;

    [JsonPropertyName("mobile")]
    public string Mobile { get; set; } = string.Empty;

    [JsonPropertyName("fax")]
    public string Fax { get; set; } = string.Empty;

    [JsonPropertyName("mail")]
    public string Mail { get; set; } = string.Empty;

    [JsonPropertyName("description")]
    public string Description { get; set; } = string.Empty;
}

public sealed class BilsoftV5CurrentAddressDto
{
    [JsonPropertyName("clientKey")]
    public string ClientKey { get; set; } = string.Empty;

    [JsonPropertyName("title")]
    public string Title { get; set; } = string.Empty;

    [JsonPropertyName("address")]
    public string Address { get; set; } = string.Empty;

    [JsonPropertyName("isDefault")]
    public bool IsDefault { get; set; }

    [JsonPropertyName("countryId")]
    public int? CountryId { get; set; }

    [JsonPropertyName("country")]
    public string Country { get; set; } = string.Empty;

    [JsonPropertyName("cityId")]
    public int? CityId { get; set; }

    [JsonPropertyName("cityName")]
    public string CityName { get; set; } = string.Empty;

    [JsonPropertyName("districtId")]
    public int? DistrictId { get; set; }

    [JsonPropertyName("district")]
    public string District { get; set; } = string.Empty;
}

public sealed class BilsoftV5CurrentContactDto
{
    [JsonPropertyName("clientKey")]
    public string ClientKey { get; set; } = string.Empty;

    [JsonPropertyName("fullName")]
    public string FullName { get; set; } = string.Empty;

    [JsonPropertyName("linkedAddressClientKeys")]
    public List<BilsoftV5LinkedAddressClientKeyDto> LinkedAddressClientKeys { get; set; } = new();

    [JsonPropertyName("contactInfos")]
    public List<JsonElement> ContactInfos { get; set; } = new();
}

public sealed class BilsoftV5LinkedAddressClientKeyDto
{
    [JsonPropertyName("isNewRecord")]
    public string IsNewRecord { get; set; } = "true";

    [JsonPropertyName("clientKeyOrId")]
    public string ClientKeyOrId { get; set; } = string.Empty;
}

public sealed class BilsoftV5CreatedCurrentDataDto
{
    [JsonPropertyName("currentId")]
    public int CurrentId { get; set; }

    [JsonPropertyName("currentCode")]
    public string CurrentCode { get; set; } = string.Empty;

    [JsonPropertyName("title")]
    public string Title { get; set; } = string.Empty;

    [JsonPropertyName("currentGroupId")]
    public int CurrentGroupId { get; set; }
}

public sealed class BilsoftV5CreateCurrentResultDto
{
    public bool Success { get; set; }
    public int StatusCode { get; set; }
    public string? Code { get; set; }
    public string? Message { get; set; }
    public BilsoftV5CreatedCurrentDataDto? Data { get; set; }
    public BilsoftV5ErrorInfo? Error { get; set; }
}

// ==================== POST /api/invoice/create DTOs ====================

public sealed class BilsoftV5CreateInvoiceRequest
{
    [JsonPropertyName("mainCurrencyId")]
    public int MainCurrencyId { get; set; }

    [JsonPropertyName("currencyId")]
    public int CurrencyId { get; set; }

    [JsonPropertyName("invoiceType")]
    public int InvoiceType { get; set; }

    [JsonPropertyName("sourceOfferOrderId")]
    public int? SourceOfferOrderId { get; set; }

    [JsonPropertyName("statusId")]
    public int StatusId { get; set; }

    [JsonPropertyName("issueDate")]
    public string IssueDate { get; set; } = string.Empty;

    [JsonPropertyName("shipmentDate")]
    public string ShipmentDate { get; set; } = string.Empty;

    [JsonPropertyName("documentNo")]
    public string DocumentNo { get; set; } = string.Empty;

    [JsonPropertyName("multiplier")]
    public decimal Multiplier { get; set; } = 1m;

    [JsonPropertyName("currentId")]
    public int CurrentId { get; set; }

    [JsonPropertyName("description")]
    public string Description { get; set; } = string.Empty;

    [JsonPropertyName("precision")]
    public int Precision { get; set; } = 2;

    [JsonPropertyName("isExportRegistered")]
    public bool IsExportRegistered { get; set; } = false;

    [JsonPropertyName("stoppage")]
    public BilsoftV5InvoiceStoppageDto Stoppage { get; set; } = new();

    [JsonPropertyName("payments")]
    public List<BilsoftV5InvoicePaymentDto> Payments { get; set; } = new();

    [JsonPropertyName("currents")]
    public List<BilsoftV5InvoiceCurrentSnapshotDto> Currents { get; set; } = new();

    [JsonPropertyName("lines")]
    public List<BilsoftV5InvoiceLineDto> Lines { get; set; } = new();

    [JsonPropertyName("additionalInformation")]
    public List<JsonElement> AdditionalInformation { get; set; } = new();

    [JsonPropertyName("allowances")]
    public List<JsonElement> Allowances { get; set; } = new();

    [JsonPropertyName("eInvoices")]
    public List<JsonElement> EInvoices { get; set; } = new();

    [JsonPropertyName("returnReferences")]
    public List<JsonElement> ReturnReferences { get; set; } = new();

    [JsonPropertyName("deliveryAddress")]
    public BilsoftV5InvoiceDeliveryAddressDto? DeliveryAddress { get; set; }

    [JsonPropertyName("sgkInformation")]
    public BilsoftV5InvoiceSgkInformationDto? SgkInformation { get; set; }

    [JsonPropertyName("kamuInformation")]
    public BilsoftV5InvoiceKamuInformationDto? KamuInformation { get; set; }
}

public sealed class BilsoftV5InvoiceStoppageDto
{
    [JsonPropertyName("meadowPercent")]
    public decimal MeadowPercent { get; set; } = 0m;

    [JsonPropertyName("pastureDevelopmentFundPercent")]
    public decimal PastureDevelopmentFundPercent { get; set; } = 0m;

    [JsonPropertyName("stockExchangePercent")]
    public decimal StockExchangePercent { get; set; } = 0m;

    [JsonPropertyName("sgkPercent")]
    public decimal SgkPercent { get; set; } = 0m;
}

public sealed class BilsoftV5InvoicePaymentDto
{
    [JsonPropertyName("id")]
    public int? Id { get; set; }

    [JsonPropertyName("paymentTypeId")]
    public int PaymentTypeId { get; set; }

    [JsonPropertyName("amount")]
    public decimal Amount { get; set; }

    [JsonPropertyName("safeId")]
    public int? SafeId { get; set; }

    [JsonPropertyName("safeName")]
    public string? SafeName { get; set; }

    [JsonPropertyName("bankAccountId")]
    public int? BankAccountId { get; set; }

    [JsonPropertyName("bankAccountName")]
    public string? BankAccountName { get; set; }

    [JsonPropertyName("dueDate")]
    public string DueDate { get; set; } = string.Empty;

    [JsonPropertyName("description")]
    public string Description { get; set; } = string.Empty;
}

public sealed class BilsoftV5InvoiceCurrentSnapshotDto
{
    [JsonPropertyName("id")]
    public int? Id { get; set; }

    [JsonPropertyName("title")]
    public string Title { get; set; } = string.Empty;

    [JsonPropertyName("code")]
    public string Code { get; set; } = string.Empty;

    [JsonPropertyName("taxNo")]
    public string TaxNo { get; set; } = string.Empty;

    [JsonPropertyName("taxOffice")]
    public string TaxOffice { get; set; } = string.Empty;

    [JsonPropertyName("taxOfficeId")]
    public int? TaxOfficeId { get; set; }

    [JsonPropertyName("groupName")]
    public string GroupName { get; set; } = string.Empty;

    [JsonPropertyName("authorised")]
    public string Authorised { get; set; } = string.Empty;

    [JsonPropertyName("identifications")]
    public List<JsonElement> Identifications { get; set; } = new();

    [JsonPropertyName("addresses")]
    public List<BilsoftV5InvoiceCurrentAddressDto> Addresses { get; set; } = new();

    [JsonPropertyName("details")]
    public List<BilsoftV5InvoiceCurrentDetailDto> Details { get; set; } = new();
}

public sealed class BilsoftV5InvoiceCurrentAddressDto
{
    [JsonPropertyName("id")]
    public int? Id { get; set; }

    [JsonPropertyName("title")]
    public string Title { get; set; } = string.Empty;

    [JsonPropertyName("address")]
    public string Address { get; set; } = string.Empty;

    [JsonPropertyName("buildingNo")]
    public string BuildingNo { get; set; } = string.Empty;

    [JsonPropertyName("cityName")]
    public string CityName { get; set; } = string.Empty;

    [JsonPropertyName("cityId")]
    public int? CityId { get; set; }

    [JsonPropertyName("citySubdivisionName")]
    public string CitySubdivisionName { get; set; } = string.Empty;

    [JsonPropertyName("country")]
    public string Country { get; set; } = string.Empty;

    [JsonPropertyName("countryId")]
    public int? CountryId { get; set; }

    [JsonPropertyName("department")]
    public string Department { get; set; } = string.Empty;

    [JsonPropertyName("district")]
    public string District { get; set; } = string.Empty;

    [JsonPropertyName("districtId")]
    public int? DistrictId { get; set; }

    [JsonPropertyName("isDelivery")]
    public bool IsDelivery { get; set; }

    [JsonPropertyName("postalZone")]
    public string PostalZone { get; set; } = string.Empty;

    [JsonPropertyName("postbox")]
    public string Postbox { get; set; } = string.Empty;

    [JsonPropertyName("region")]
    public string Region { get; set; } = string.Empty;

    [JsonPropertyName("streetName")]
    public string StreetName { get; set; } = string.Empty;

    [JsonPropertyName("contacts")]
    public List<BilsoftV5InvoiceCurrentContactDto> Contacts { get; set; } = new();
}

public sealed class BilsoftV5InvoiceCurrentContactDto
{
    [JsonPropertyName("id")]
    public int? Id { get; set; }

    [JsonPropertyName("fullName")]
    public string FullName { get; set; } = string.Empty;

    [JsonPropertyName("contactInfos")]
    public List<JsonElement> ContactInfos { get; set; } = new();
}

public sealed class BilsoftV5InvoiceCurrentDetailDto
{
    [JsonPropertyName("id")]
    public int? Id { get; set; }

    [JsonPropertyName("website")]
    public string Website { get; set; } = string.Empty;

    [JsonPropertyName("phone")]
    public string Phone { get; set; } = string.Empty;

    [JsonPropertyName("mobile")]
    public string Mobile { get; set; } = string.Empty;

    [JsonPropertyName("fax")]
    public string Fax { get; set; } = string.Empty;

    [JsonPropertyName("mail")]
    public string Mail { get; set; } = string.Empty;

    [JsonPropertyName("description")]
    public string Description { get; set; } = string.Empty;
}

public sealed class BilsoftV5InvoiceLineDto
{
    [JsonPropertyName("id")]
    public int? Id { get; set; }

    [JsonPropertyName("name")]
    public string Name { get; set; } = string.Empty;

    [JsonPropertyName("barcode")]
    public string Barcode { get; set; } = string.Empty;

    [JsonPropertyName("sellerItemIdentification")]
    public string SellerItemIdentification { get; set; } = string.Empty;

    [JsonPropertyName("buyerItemIdentification")]
    public string BuyerItemIdentification { get; set; } = string.Empty;

    [JsonPropertyName("description")]
    public string Description { get; set; } = string.Empty;

    [JsonPropertyName("note")]
    public string Note { get; set; } = string.Empty;

    [JsonPropertyName("quantity")]
    public decimal Quantity { get; set; }

    [JsonPropertyName("unitPrice")]
    public decimal UnitPrice { get; set; }

    [JsonPropertyName("multiplier")]
    public decimal Multiplier { get; set; } = 1m;

    [JsonPropertyName("stockSubUnitId")]
    public int? StockSubUnitId { get; set; }

    [JsonPropertyName("stockSubUnitName")]
    public string StockSubUnitName { get; set; } = string.Empty;

    [JsonPropertyName("stockSubUnitUblCode")]
    public string StockSubUnitUblCode { get; set; } = string.Empty;

    [JsonPropertyName("unitName")]
    public string UnitName { get; set; } = string.Empty;

    [JsonPropertyName("currencyId")]
    public int? CurrencyId { get; set; }

    [JsonPropertyName("taxes")]
    public List<BilsoftV5InvoiceLineTaxDto> Taxes { get; set; } = new();

    [JsonPropertyName("allowances")]
    public List<JsonElement> Allowances { get; set; } = new();

    [JsonPropertyName("variants")]
    public List<JsonElement> Variants { get; set; } = new();

    [JsonPropertyName("stockTransaction")]
    public BilsoftV5InvoiceStockTransactionDto? StockTransaction { get; set; }

    [JsonPropertyName("lineEInvoices")]
    public List<JsonElement> LineEInvoices { get; set; } = new();

    [JsonPropertyName("medicineMedicalDevices")]
    public List<JsonElement> MedicineMedicalDevices { get; set; } = new();
}

public sealed class BilsoftV5InvoiceLineTaxDto
{
    [JsonPropertyName("id")]
    public int? Id { get; set; }

    [JsonPropertyName("taxId")]
    public int TaxId { get; set; }

    [JsonPropertyName("taxName")]
    public string TaxName { get; set; } = string.Empty;

    [JsonPropertyName("taxPercent")]
    public decimal TaxPercent { get; set; }

    [JsonPropertyName("isIncluded")]
    public bool IsIncluded { get; set; }

    [JsonPropertyName("taxTypeId")]
    public int? TaxTypeId { get; set; }
}

public sealed class BilsoftV5InvoiceStockTransactionDto
{
    [JsonPropertyName("id")]
    public int? Id { get; set; }

    [JsonPropertyName("stockVariantId")]
    public int StockVariantId { get; set; }

    [JsonPropertyName("stockSubUnitId")]
    public int StockSubUnitId { get; set; }

    [JsonPropertyName("stockLots")]
    public List<JsonElement> StockLots { get; set; } = new();

    [JsonPropertyName("stockShelves")]
    public List<JsonElement> StockShelves { get; set; } = new();
}

public sealed class BilsoftV5InvoiceDeliveryAddressDto
{
    [JsonPropertyName("invoiceId")]
    public int? InvoiceId { get; set; }

    [JsonPropertyName("currentId")]
    public int? CurrentId { get; set; }

    [JsonPropertyName("branchId")]
    public int? BranchId { get; set; }

    [JsonPropertyName("subeId")]
    public int? SubeId { get; set; }

    [JsonPropertyName("id")]
    public int? Id { get; set; }

    [JsonPropertyName("title")]
    public string Title { get; set; } = string.Empty;

    [JsonPropertyName("address")]
    public string Address { get; set; } = string.Empty;

    [JsonPropertyName("country")]
    public string Country { get; set; } = string.Empty;

    [JsonPropertyName("countryId")]
    public int? CountryId { get; set; }

    [JsonPropertyName("cityName")]
    public string CityName { get; set; } = string.Empty;

    [JsonPropertyName("cityId")]
    public int? CityId { get; set; }

    [JsonPropertyName("district")]
    public string District { get; set; } = string.Empty;

    [JsonPropertyName("districtId")]
    public int? DistrictId { get; set; }

    [JsonPropertyName("citySubdivisionName")]
    public string CitySubdivisionName { get; set; } = string.Empty;

    [JsonPropertyName("streetName")]
    public string StreetName { get; set; } = string.Empty;

    [JsonPropertyName("buildingNo")]
    public string BuildingNo { get; set; } = string.Empty;

    [JsonPropertyName("department")]
    public string Department { get; set; } = string.Empty;

    [JsonPropertyName("region")]
    public string Region { get; set; } = string.Empty;

    [JsonPropertyName("postalZone")]
    public string PostalZone { get; set; } = string.Empty;

    [JsonPropertyName("postbox")]
    public string Postbox { get; set; } = string.Empty;

    [JsonPropertyName("authorised")]
    public string Authorised { get; set; } = string.Empty;

    [JsonPropertyName("phone")]
    public string Phone { get; set; } = string.Empty;

    [JsonPropertyName("mobile")]
    public string Mobile { get; set; } = string.Empty;

    [JsonPropertyName("mail")]
    public string Mail { get; set; } = string.Empty;

    [JsonPropertyName("isDelivery")]
    public bool IsDelivery { get; set; } = true;

    [JsonPropertyName("isDefault")]
    public bool IsDefault { get; set; } = false;
}

public sealed class BilsoftV5InvoiceSgkInformationDto
{
    [JsonPropertyName("id")]
    public int? Id { get; set; }

    [JsonPropertyName("taxPayerCode")]
    public string TaxPayerCode { get; set; } = string.Empty;

    [JsonPropertyName("taxPayerName")]
    public string TaxPayerName { get; set; } = string.Empty;

    [JsonPropertyName("fileNo")]
    public string FileNo { get; set; } = string.Empty;

    [JsonPropertyName("periodStartDate")]
    public string? PeriodStartDate { get; set; }

    [JsonPropertyName("periodEndDate")]
    public string? PeriodEndDate { get; set; }
}

public sealed class BilsoftV5InvoiceKamuInformationDto
{
    [JsonPropertyName("id")]
    public int? Id { get; set; }

    [JsonPropertyName("iban")]
    public string Iban { get; set; } = string.Empty;

    [JsonPropertyName("payerTaxNo")]
    public string PayerTaxNo { get; set; } = string.Empty;
}

public sealed class BilsoftV5CreatedInvoiceDataDto
{
    [JsonPropertyName("invoiceId")]
    public int InvoiceId { get; set; }

    [JsonPropertyName("documentNo")]
    public string DocumentNo { get; set; } = string.Empty;

    [JsonPropertyName("invoiceType")]
    public int InvoiceType { get; set; }

    [JsonPropertyName("receiptNo")]
    public int ReceiptNo { get; set; }

    [JsonPropertyName("warnings")]
    public List<JsonElement> Warnings { get; set; } = new();

    [JsonPropertyName("smsApproval")]
    public JsonElement? SmsApproval { get; set; }
}

public sealed class BilsoftV5CreateInvoiceResultDto
{
    public bool Success { get; set; }
    public int StatusCode { get; set; }
    public string? Code { get; set; }
    public string? Message { get; set; }
    public BilsoftV5CreatedInvoiceDataDto? Data { get; set; }
    public BilsoftV5ErrorInfo? Error { get; set; }
}

// ==================== V5 POS & HAS ANALIZ DTOs ====================

public sealed class BilsoftV5PosStockDto
{
    public int Id { get; set; }
    public int StockId { get; set; }
    public int StockVariantId { get; set; }
    public int StockSubUnitId { get; set; }
    public string Kod { get; set; } = string.Empty;
    public string Ad { get; set; } = string.Empty;
    public string Grup { get; set; } = string.Empty;
    public decimal AFiyat { get; set; }
    public decimal SFiyat { get; set; }
    public string Birim { get; set; } = "ADET";
    public string KdvOran { get; set; } = "0";
    public string Barkod { get; set; } = string.Empty;
    public decimal Milyem { get; set; } = 0.916m;
    public decimal GramAgirlik { get; set; } = 1m;
    public decimal Bakiye { get; set; }
    public string Aciklama { get; set; } = string.Empty;
    public bool SyncedToBilsoft { get; set; } = true;
}

public sealed class BilsoftV5PosCheckoutRequest
{
    public string? LockId { get; set; }

    /// <summary>
    /// Satis | SadeceBozum | Takas
    /// </summary>
    public string TransactionType { get; set; } = "Satis";

    /// <summary>
    /// SARRAFIYE (Mod A) | GRAM (Mod B)
    /// </summary>
    public string SaleMode { get; set; } = "GRAM";

    public string? RateCode { get; set; }

    [Range(0, 100000)]
    public decimal Quantity { get; set; } = 1m;

    [Required]
    [MaxLength(160)]
    public string CustomerName { get; set; } = "Perakende Müşteri";

    [MaxLength(160)]
    public string ProductName { get; set; } = string.Empty;

    public string? ProductCode { get; set; }

    // Opsiyonel V5 ilişkisel ID'ler (boş bırakılırsa aktif V5 listelerinden dinamik çözülür)
    public int? CurrentId { get; set; }
    public int? SafeId { get; set; }
    public int? StockId { get; set; }
    public int? StockVariantId { get; set; }
    public int? StockSubUnitId { get; set; }
    public int? CurrencyId { get; set; }
    public int? TaxId { get; set; }
    public int? TaxTypeId { get; set; }
    public decimal? TaxPercent { get; set; }
    public string? InvoicePrefix { get; set; }

    [Range(0, 100000)]
    public decimal Grams { get; set; }

    [Range(0, 1.0)]
    public decimal PurityMilyem { get; set; } = 0.916m;

    [Range(0, 10000000)]
    public decimal LaborFeeTl { get; set; }

    [Range(0, 10000000)]
    public decimal DiscountTl { get; set; }

    public decimal? OverrideSalePriceTl { get; set; }

    [Range(0, 50)]
    public decimal MinMarginPercent { get; set; } = 2.0m;

    /// <summary>
    /// Kullanıcı arayüzden "Eşik altı / zararına satışı yine de onayla" seçeneğini işaretlediğinde true gelir.
    /// </summary>
    public bool AllowBelowMargin { get; set; } = false;

    [Required]
    public string PaymentMethod { get; set; } = "NAKIT";

    [Range(0, 25)]
    public decimal PosCommissionPercent { get; set; }

    public List<PosScrapGoldLineDto> ScrapLines { get; set; } = new();
}

