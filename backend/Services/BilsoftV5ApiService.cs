using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using KuyumcuKur.Api.Dtos;
using Microsoft.Extensions.Options;

namespace KuyumcuKur.Api.Services;

/// <summary>
/// Bilsoft V5 REST API (https://grandv2api.bilsoft.com) istemcisi.
/// Mevcut Bilsoft V4 (BilsoftApiService) entegrasyonundan tamamen bağımsız çalışır.
/// - 2 Adımlı Giriş: POST /api/Auth/GirisYapDonemGetir -> POST /api/Auth/GirisYap
/// - Otomatik Token Yenileme: POST /api/Auth/RefreshToken (dolmuşsa baştan giriş)
/// - Yapılandırılmış hata loglama (401/403/429/503: code, message, correlationId)
/// </summary>
public sealed class BilsoftV5ApiService
{
    private static readonly TimeSpan RefreshThreshold = TimeSpan.FromMinutes(2);
    private static readonly JsonSerializerOptions SerializerOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    private readonly IHttpClientFactory _httpClientFactory;
    private readonly ILogger<BilsoftV5ApiService> _logger;
    private readonly BilsoftV5Options _options;
    private readonly SemaphoreSlim _authLock = new(1, 1);

    private string? _accessToken;
    private string? _refreshToken;
    private DateTime _accessTokenExpiresAtUtc = DateTime.MinValue;
    private DateTime _refreshTokenExpiresAtUtc = DateTime.MinValue;
    private string? _selectedBranchId;
    private string? _selectedBranchName;
    private List<BilsoftV5BranchDto> _availableBranches = new();
    private string _lastStatusMessage = "Bilsoft V5 oturumu henüz başlatılmadı.";

    // Yalnızca bellek içi (diske yazılmaz) runtime giriş bilgileri
    private bool _hasRuntimeLogin;
    private string? _runtimeTaxNo;
    private string? _runtimeUsername;
    private string? _runtimePassword;
    private string? _runtimeBranchId;

    public BilsoftV5ApiService(
        IHttpClientFactory httpClientFactory,
        IOptions<BilsoftV5Options> options,
        ILogger<BilsoftV5ApiService> logger)
    {
        _httpClientFactory = httpClientFactory;
        _logger = logger;

        var opt = options.Value;
        _options = new BilsoftV5Options
        {
            BaseUrl = string.IsNullOrWhiteSpace(opt.BaseUrl)
                ? "https://grandv2api.bilsoft.com"
                : opt.BaseUrl.Trim().TrimEnd('/'),
            TaxNo = opt.TaxNo?.Trim() ?? string.Empty,
            Username = opt.Username?.Trim() ?? string.Empty,
            Password = opt.Password?.Trim() ?? string.Empty,
            BranchId = opt.BranchId?.Trim() ?? string.Empty,
            RequireRuntimeLogin = opt.RequireRuntimeLogin
        };
    }

    private string EffectiveUsername => _options.RequireRuntimeLogin
        ? (_runtimeUsername ?? string.Empty)
        : (!string.IsNullOrWhiteSpace(_runtimeUsername) ? _runtimeUsername : _options.Username);

    private string EffectivePassword => _options.RequireRuntimeLogin
        ? (_runtimePassword ?? string.Empty)
        : (!string.IsNullOrWhiteSpace(_runtimePassword) ? _runtimePassword : _options.Password);

    private string EffectiveTaxNo => _options.RequireRuntimeLogin
        ? (_runtimeTaxNo ?? string.Empty)
        : (!string.IsNullOrWhiteSpace(_runtimeTaxNo) ? _runtimeTaxNo : _options.TaxNo);

    private string EffectiveBranchId => !string.IsNullOrWhiteSpace(_runtimeBranchId) ? _runtimeBranchId : _options.BranchId;

    public bool IsConfigured =>
        !string.IsNullOrWhiteSpace(EffectiveUsername) &&
        !string.IsNullOrWhiteSpace(EffectivePassword);

    public BilsoftV5AuthStateDto GetAuthState()
    {
        var hasToken = !string.IsNullOrWhiteSpace(_accessToken);
        var isAuthenticated = hasToken &&
                              DateTime.UtcNow < _accessTokenExpiresAtUtc &&
                              (!_options.RequireRuntimeLogin || _hasRuntimeLogin);
        DateTime? expiresAt = hasToken && _accessTokenExpiresAtUtc != DateTime.MinValue
            ? _accessTokenExpiresAtUtc
            : null;

        return new BilsoftV5AuthStateDto
        {
            BaseUrl = _options.BaseUrl,
            RequireRuntimeLogin = _options.RequireRuntimeLogin,
            IsConfigured = IsConfigured,
            Connected = isAuthenticated,
            IsAuthenticated = isAuthenticated,
            HasAccessToken = hasToken,
            HasRefreshToken = !string.IsNullOrWhiteSpace(_refreshToken),
            TokenMasked = hasToken ? "***HIDDEN***" : string.Empty,
            SelectedBranchId = _selectedBranchId ?? (string.IsNullOrWhiteSpace(EffectiveBranchId) ? null : EffectiveBranchId),
            SelectedBranchName = _selectedBranchName,
            ExpiresAt = expiresAt,
            TokenExpiresAtUtc = expiresAt,
            RefreshTokenExpiresAtUtc = !string.IsNullOrWhiteSpace(_refreshToken) && _refreshTokenExpiresAtUtc != DateTime.MinValue
                ? _refreshTokenExpiresAtUtc
                : null,
            StatusMessage = _lastStatusMessage,
            AvailableBranches = _availableBranches.ToList()
        };
    }

    // ==================== 1. AUTH (2-STEP LOGIN + REFRESH + RUNTIME LOGIN/LOGOUT) ====================

    /// <summary>
    /// Diske hiçbir kimlik bilgisi yazmadan yalnızca bellek içi oturumda doğrulayıp token yeniler.
    /// RequireRuntimeLogin=true iken kullanıcı adı ve şifre bu istekten gelmelidir (user-secrets otomatik kullanılmaz).
    /// </summary>
    public async Task<BilsoftV5AuthActionResponseDto> LoginRuntimeAsync(
        BilsoftV5LoginRequest? request,
        CancellationToken cancellationToken = default)
    {
        await _authLock.WaitAsync(cancellationToken);
        try
        {
            var prevTaxNo = _runtimeTaxNo;
            var prevUsername = _runtimeUsername;
            var prevPassword = _runtimePassword;
            var prevBranchId = _runtimeBranchId;
            var prevHasRuntimeLogin = _hasRuntimeLogin;

            if (_options.RequireRuntimeLogin)
            {
                _runtimeTaxNo = request?.TaxNo?.Trim();
                _runtimeUsername = request?.Username?.Trim();
                _runtimePassword = request?.Password?.Trim();
                _runtimeBranchId = request?.BranchId?.Trim();
            }
            else if (request is not null)
            {
                if (!string.IsNullOrWhiteSpace(request.TaxNo)) _runtimeTaxNo = request.TaxNo.Trim();
                if (!string.IsNullOrWhiteSpace(request.Username)) _runtimeUsername = request.Username.Trim();
                if (!string.IsNullOrWhiteSpace(request.Password)) _runtimePassword = request.Password.Trim();
                if (!string.IsNullOrWhiteSpace(request.BranchId)) _runtimeBranchId = request.BranchId.Trim();
            }

            if (!IsConfigured)
            {
                _runtimeTaxNo = prevTaxNo;
                _runtimeUsername = prevUsername;
                _runtimePassword = prevPassword;
                _runtimeBranchId = prevBranchId;
                _hasRuntimeLogin = prevHasRuntimeLogin;
                _lastStatusMessage = _options.RequireRuntimeLogin
                    ? "Bilsoft V5 girişi için kullanıcı adı ve parola zorunludur."
                    : "Giriş için kullanıcı adı ve şifre girin veya user-secrets üzerinden tanımlayın.";

                return new BilsoftV5AuthActionResponseDto
                {
                    Success = false,
                    Connected = false,
                    ExpiresAt = null,
                    Message = _lastStatusMessage
                };
            }

            ClearTokensInternal();
            var ok = await LoginInternalAsync(cancellationToken);

            if (ok)
            {
                _hasRuntimeLogin = true;
            }
            else
            {
                _hasRuntimeLogin = false;
                _runtimeTaxNo = null;
                _runtimeUsername = null;
                _runtimePassword = null;
                _runtimeBranchId = null;
            }

            var connected = ok && !string.IsNullOrWhiteSpace(_accessToken) && DateTime.UtcNow < _accessTokenExpiresAtUtc;
            return new BilsoftV5AuthActionResponseDto
            {
                Success = ok,
                Connected = connected,
                ExpiresAt = connected && _accessTokenExpiresAtUtc != DateTime.MinValue ? _accessTokenExpiresAtUtc : null,
                SelectedBranchId = connected ? _selectedBranchId : null,
                SelectedBranchName = connected ? _selectedBranchName : null,
                Message = _lastStatusMessage,
                AvailableBranches = connected ? _availableBranches.ToList() : new List<BilsoftV5BranchDto>()
            };
        }
        finally
        {
            _authLock.Release();
        }
    }

    /// <summary>
    /// Bellek içi Bilsoft V5 oturum tokenlarını ve runtime kimlik bilgilerini tamamen temizler.
    /// </summary>
    public async Task<BilsoftV5AuthActionResponseDto> LogoutAsync(CancellationToken cancellationToken = default)
    {
        await _authLock.WaitAsync(cancellationToken);
        try
        {
            ClearTokensInternal();
            _hasRuntimeLogin = false;
            _runtimeTaxNo = null;
            _runtimeUsername = null;
            _runtimePassword = null;
            _runtimeBranchId = null;
            _selectedBranchId = null;
            _selectedBranchName = null;
            _availableBranches = new List<BilsoftV5BranchDto>();
            _lastStatusMessage = "Bilsoft V5 oturumu kapatıldı.";

            _logger.LogInformation("Bilsoft V5 in-memory session logged out.");

            return new BilsoftV5AuthActionResponseDto
            {
                Success = true,
                Connected = false,
                ExpiresAt = null,
                Message = _lastStatusMessage
            };
        }
        finally
        {
            _authLock.Release();
        }
    }

    public async Task<string?> EnsureAccessTokenAsync(bool forceRefresh = false, CancellationToken cancellationToken = default)
    {
        if (_options.RequireRuntimeLogin && !_hasRuntimeLogin)
        {
            _lastStatusMessage = "Bilsoft V5 erişimi için önce oturum açmalısınız.";
            return null;
        }

        if (!IsConfigured)
        {
            _lastStatusMessage = "BilsoftV5 kimlik bilgileri (Username/Password) tanımlı değil.";
            _logger.LogWarning("Bilsoft V5 auth skipped because BilsoftV5 credentials are missing.");
            return null;
        }

        if (!forceRefresh &&
            !string.IsNullOrWhiteSpace(_accessToken) &&
            DateTime.UtcNow.Add(RefreshThreshold) < _accessTokenExpiresAtUtc)
        {
            return _accessToken;
        }

        await _authLock.WaitAsync(cancellationToken);
        try
        {
            if (!forceRefresh &&
                !string.IsNullOrWhiteSpace(_accessToken) &&
                DateTime.UtcNow.Add(RefreshThreshold) < _accessTokenExpiresAtUtc)
            {
                return _accessToken;
            }

            // RefreshToken mevcutsa ve süresi dolmadıysa önce RefreshToken dene
            var canTryRefresh = !string.IsNullOrWhiteSpace(_refreshToken) &&
                                (_refreshTokenExpiresAtUtc == DateTime.MinValue ||
                                 DateTime.UtcNow.AddSeconds(30) < _refreshTokenExpiresAtUtc);

            if (canTryRefresh)
            {
                var refreshed = await TryRefreshTokenInternalAsync(cancellationToken);
                if (refreshed && !string.IsNullOrWhiteSpace(_accessToken))
                {
                    return _accessToken;
                }

                _logger.LogInformation("Bilsoft V5 RefreshToken yenilenemedi veya süresi doldu; 2 adımlı tam girişe dönülüyor.");
                ClearTokensInternal();
            }

            // RefreshToken yoksa veya geçersizse baştan 2 adımlı giriş yap
            var loggedIn = await LoginInternalAsync(cancellationToken);
            return loggedIn ? _accessToken : null;
        }
        finally
        {
            _authLock.Release();
        }
    }

    /// <summary>
    /// 2 Adımlı Bilsoft V5 Girişi:
    /// 1) POST /api/Auth/GirisYapDonemGetir (kullaniciAd_EPosta, sifre) -> şubeleri al
    /// 2) BranchId boşsa ilk şubeyi seç, doluysa yapılandırmadaki BranchId'yi kullan
    /// 3) POST /api/Auth/GirisYap (vergino, kullaniciAd_EPosta, sifre, subeId) -> data.token & data.refreshToken al
    /// </summary>
    private async Task<bool> LoginInternalAsync(CancellationToken cancellationToken)
    {
        try
        {
            var client = _httpClientFactory.CreateClient("BilsoftV5Api");

            // Adım 1: GirisYapDonemGetir
            const string donemPath = "/api/Auth/GirisYapDonemGetir";
            var donemPayload = new
            {
                kullaniciAd_EPosta = EffectiveUsername,
                sifre = EffectivePassword
            };

            using var donemContent = CreateJsonContent(donemPayload);
            using var donemResp = await client.PostAsync($"{_options.BaseUrl}{donemPath}", donemContent, cancellationToken);
            var donemBody = await donemResp.Content.ReadAsStringAsync(cancellationToken);

            if (!donemResp.IsSuccessStatusCode || IsEnvelopeFailure(donemBody))
            {
                var err = ExtractErrorInfo(donemResp, donemBody);
                LogApiError(donemPath, err);
                _lastStatusMessage = $"Bilsoft V5 GirisYapDonemGetir başarısız (HTTP {err.StatusCode}): {err.Message ?? "Bilinmeyen hata"}";
                return false;
            }

            var branches = ExtractBranches(donemBody);
            _availableBranches = branches;

            // BranchId seçimi: yapılandırmada/oturumda doluysa onu kullan, boşsa ilk şubeyi seç
            string? selectedBranchId = null;
            string? selectedBranchName = null;
            string? branchTaxNo = null;

            if (!string.IsNullOrWhiteSpace(EffectiveBranchId))
            {
                selectedBranchId = EffectiveBranchId;
                var matched = branches.FirstOrDefault(b =>
                    string.Equals(b.BranchId, selectedBranchId, StringComparison.OrdinalIgnoreCase));
                selectedBranchName = matched?.BranchName;
                branchTaxNo = matched?.TaxNo;
            }
            else if (branches.Count > 0)
            {
                selectedBranchId = branches[0].BranchId;
                selectedBranchName = branches[0].BranchName;
                branchTaxNo = branches[0].TaxNo;
            }

            if (string.IsNullOrWhiteSpace(selectedBranchId))
            {
                _lastStatusMessage = "Bilsoft V5 GirisYapDonemGetir yanıtında seçilebilecek şube (subeId) bulunamadı ve BilsoftV5:BranchId boş.";
                _logger.LogWarning("Bilsoft V5 login aborted: no branch returned by {Path} and BilsoftV5:BranchId is empty.", donemPath);
                return false;
            }

            var effectiveTaxNo = !string.IsNullOrWhiteSpace(EffectiveTaxNo)
                ? EffectiveTaxNo
                : (branchTaxNo ?? string.Empty);

            if (string.IsNullOrWhiteSpace(effectiveTaxNo))
            {
                _lastStatusMessage = "BilsoftV5:TaxNo (vergino) yapılandırılmamış ve dönem yanıtından okunamadı.";
                _logger.LogWarning("Bilsoft V5 login aborted: TaxNo (vergino) is empty.");
                return false;
            }

            // Adım 2: GirisYap
            const string loginPath = "/api/Auth/GirisYap";
            var loginPayload = new
            {
                vergino = effectiveTaxNo,
                kullaniciAd_EPosta = EffectiveUsername,
                sifre = EffectivePassword,
                subeId = ParseBranchIdValue(selectedBranchId)
            };

            using var loginContent = CreateJsonContent(loginPayload);
            using var loginResp = await client.PostAsync($"{_options.BaseUrl}{loginPath}", loginContent, cancellationToken);
            var loginBody = await loginResp.Content.ReadAsStringAsync(cancellationToken);

            if (!loginResp.IsSuccessStatusCode || IsEnvelopeFailure(loginBody))
            {
                var err = ExtractErrorInfo(loginResp, loginBody);
                LogApiError(loginPath, err);
                _lastStatusMessage = $"Bilsoft V5 GirisYap başarısız (HTTP {err.StatusCode}): {err.Message ?? "Bilinmeyen hata"}";
                return false;
            }

            if (!TryExtractAuthTokens(loginBody, out var token, out var refreshToken, out var tokenExpUtc, out var refreshExpUtc) ||
                string.IsNullOrWhiteSpace(token))
            {
                var err = ExtractErrorInfo(loginResp, loginBody);
                LogApiError(loginPath, err);
                _lastStatusMessage = "Bilsoft V5 GirisYap başarılı döndü ancak data.token alanı ayrıştırılamadı.";
                return false;
            }

            _accessToken = token;
            _refreshToken = refreshToken;
            _accessTokenExpiresAtUtc = tokenExpUtc ?? TryReadJwtExpirationUtc(token) ?? DateTime.UtcNow.AddMinutes(30);
            _refreshTokenExpiresAtUtc = refreshExpUtc ?? DateTime.UtcNow.AddDays(7);
            _selectedBranchId = selectedBranchId;
            _selectedBranchName = selectedBranchName;
            _lastStatusMessage = $"Bilsoft V5 canlı oturum açıldı (Şube ID: {selectedBranchId}{(string.IsNullOrWhiteSpace(selectedBranchName) ? "" : $" - {selectedBranchName}")}).";

            _logger.LogInformation(
                "Bilsoft V5 login succeeded. BranchId={BranchId}, TokenExpiresAtUtc={ExpiresAtUtc}, HasRefreshToken={HasRefresh}",
                selectedBranchId,
                _accessTokenExpiresAtUtc,
                !string.IsNullOrWhiteSpace(_refreshToken));

            return true;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Bilsoft V5 2-step login threw an unexpected exception.");
            _lastStatusMessage = $"Bilsoft V5 giriş hatası: {ex.Message}";
            return false;
        }
    }

    private async Task<bool> TryRefreshTokenInternalAsync(CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(_refreshToken))
            return false;

        const string refreshPath = "/api/Auth/RefreshToken";
        try
        {
            var client = _httpClientFactory.CreateClient("BilsoftV5Api");
            if (!string.IsNullOrWhiteSpace(_accessToken))
            {
                client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", _accessToken);
            }

            var payload = new
            {
                refreshToken = _refreshToken,
                token = _accessToken
            };

            using var content = CreateJsonContent(payload);
            using var resp = await client.PostAsync($"{_options.BaseUrl}{refreshPath}", content, cancellationToken);
            var body = await resp.Content.ReadAsStringAsync(cancellationToken);

            if (!resp.IsSuccessStatusCode || IsEnvelopeFailure(body))
            {
                var err = ExtractErrorInfo(resp, body);
                LogApiError(refreshPath, err);
                return false;
            }

            if (!TryExtractAuthTokens(body, out var newToken, out var newRefreshToken, out var tokenExpUtc, out var refreshExpUtc) ||
                string.IsNullOrWhiteSpace(newToken))
            {
                var err = ExtractErrorInfo(resp, body);
                LogApiError(refreshPath, err);
                return false;
            }

            _accessToken = newToken;
            if (!string.IsNullOrWhiteSpace(newRefreshToken))
            {
                _refreshToken = newRefreshToken;
            }

            _accessTokenExpiresAtUtc = tokenExpUtc ?? TryReadJwtExpirationUtc(newToken) ?? DateTime.UtcNow.AddMinutes(30);
            if (refreshExpUtc.HasValue)
            {
                _refreshTokenExpiresAtUtc = refreshExpUtc.Value;
            }

            _lastStatusMessage = $"Bilsoft V5 token yenilendi (Şube ID: {_selectedBranchId}).";
            _logger.LogInformation("Bilsoft V5 access token refreshed successfully. ExpiresAtUtc={ExpiresAtUtc}", _accessTokenExpiresAtUtc);
            return true;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Bilsoft V5 RefreshToken request threw an exception.");
            return false;
        }
    }

    private void ClearTokensInternal()
    {
        _accessToken = null;
        _refreshToken = null;
        _accessTokenExpiresAtUtc = DateTime.MinValue;
        _refreshTokenExpiresAtUtc = DateTime.MinValue;
    }

    // ==================== 2. READ / READY ENDPOINTS ====================

    /// <summary>
    /// POST /api/Stock/list
    /// </summary>
    public Task<BilsoftV5ApiResult> GetStockListAsync(object? filterPayload = null, CancellationToken cancellationToken = default) =>
        SendAuthorizedAsync(HttpMethod.Post, "/api/Stock/list", filterPayload ?? new { }, cancellationToken);

    /// <summary>
    /// POST /api/Current/selection-list
    /// </summary>
    public Task<BilsoftV5ApiResult> GetCurrentSelectionListAsync(object? filterPayload = null, CancellationToken cancellationToken = default) =>
        SendAuthorizedAsync(HttpMethod.Post, "/api/Current/selection-list", filterPayload ?? new { }, cancellationToken);

    /// <summary>
    /// POST /api/Invoice/list/by-type
    /// </summary>
    public Task<BilsoftV5ApiResult> GetInvoiceListByTypeAsync(object? filterPayload = null, CancellationToken cancellationToken = default) =>
        SendAuthorizedAsync(HttpMethod.Post, "/api/Invoice/list/by-type", filterPayload ?? new { }, cancellationToken);

    /// <summary>
    /// POST /api/Invoice/getdocumentno
    /// </summary>
    public Task<BilsoftV5ApiResult> GetInvoiceDocumentNoAsync(object? requestPayload = null, CancellationToken cancellationToken = default) =>
        SendAuthorizedAsync(HttpMethod.Post, "/api/Invoice/getdocumentno", requestPayload ?? new { }, cancellationToken);

    /// <summary>
    /// GET /api/StockVariantBarcode/GenerateBarcode
    /// </summary>
    public Task<BilsoftV5ApiResult> GenerateStockVariantBarcodeAsync(string? queryString = null, CancellationToken cancellationToken = default)
    {
        var path = "/api/StockVariantBarcode/GenerateBarcode";
        if (!string.IsNullOrWhiteSpace(queryString))
        {
            var trimmed = queryString.Trim();
            path = trimmed.StartsWith('?') ? $"{path}{trimmed}" : $"{path}?{trimmed}";
        }

        return SendAuthorizedAsync(HttpMethod.Get, path, null, cancellationToken);
    }

    /// <summary>
    /// GET /api/StockVariantBarcode/GenerateBarcode (opsiyonel barcodeType parametresi ile)
    /// </summary>
    public Task<BilsoftV5ApiResult> GenerateStockVariantBarcodeAsync(int? barcodeType, CancellationToken cancellationToken = default)
    {
        var qs = barcodeType.HasValue ? $"barcodeType={barcodeType.Value}" : null;
        return GenerateStockVariantBarcodeAsync(qs, cancellationToken);
    }

    /// <summary>
    /// POST /api/StockVariant/getwithbarcode
    /// branchIds boşsa aktif oturumun selectedBranchId değerini (BilsoftV5:BranchId fallback) kullanır.
    /// </summary>
    public async Task<BilsoftV5ApiResult> GetStockVariantWithBarcodeAsync(
        BilsoftV5BarcodeLookupRequest request,
        CancellationToken cancellationToken = default)
    {
        if (_options.RequireRuntimeLogin && !_hasRuntimeLogin)
        {
            return new BilsoftV5ApiResult
            {
                Success = false,
                StatusCode = (int)HttpStatusCode.Unauthorized,
                Error = new BilsoftV5ErrorInfo
                {
                    StatusCode = (int)HttpStatusCode.Unauthorized,
                    Code = "RUNTIME_LOGIN_REQUIRED",
                    Message = "Bilsoft V5 erişimi için önce oturum açmalısınız."
                }
            };
        }

        if (request is null || string.IsNullOrWhiteSpace(request.Barcode))
        {
            return new BilsoftV5ApiResult
            {
                Success = false,
                StatusCode = (int)HttpStatusCode.BadRequest,
                Error = new BilsoftV5ErrorInfo
                {
                    StatusCode = (int)HttpStatusCode.BadRequest,
                    Code = "BARCODE_REQUIRED",
                    Message = "Barkod alanı zorunludur."
                }
            };
        }

        var branchIds = await ResolveBranchIdsAsync(request.BranchIds, cancellationToken);
        if (branchIds.Count == 0)
        {
            return new BilsoftV5ApiResult
            {
                Success = false,
                StatusCode = (int)HttpStatusCode.BadRequest,
                Error = new BilsoftV5ErrorInfo
                {
                    StatusCode = (int)HttpStatusCode.BadRequest,
                    Code = "BRANCH_ID_UNAVAILABLE",
                    Message = "Aktif şube ID (selectedBranchId / BilsoftV5:BranchId) çözümlenemedi."
                }
            };
        }

        var payload = new BilsoftV5GetWithBarcodePayload
        {
            BranchIds = branchIds,
            Veri = request.Barcode.Trim()
        };

        return await SendAuthorizedAsync(HttpMethod.Post, "/api/StockVariant/getwithbarcode", payload, cancellationToken);
    }

    /// <summary>
    /// POST /api/StockVariant/selection-list
    /// branchIds boşsa aktif oturumun şube ID'sini otomatik doldurur.
    /// </summary>
    public async Task<BilsoftV5ApiResult> GetStockVariantSelectionListAsync(
        BilsoftV5StockVariantSelectionRequest? request = null,
        CancellationToken cancellationToken = default)
    {
        var req = request ?? new BilsoftV5StockVariantSelectionRequest();
        var branchIds = await ResolveBranchIdsAsync(req.BranchIds, cancellationToken);

        var payload = new BilsoftV5StockVariantSelectionRequest
        {
            PagingOptions = req.PagingOptions ?? new BilsoftV5PagingOptionsDto(),
            Veri = req.Veri ?? new BilsoftV5StockVariantSelectionFilterDto(),
            AranacakKelime = req.AranacakKelime ?? string.Empty,
            Desc = req.Desc,
            OrderBy = string.IsNullOrWhiteSpace(req.OrderBy) ? "StockVariantId" : req.OrderBy.Trim(),
            BranchIds = branchIds
        };

        return await SendAuthorizedAsync(HttpMethod.Post, "/api/StockVariant/selection-list", payload, cancellationToken);
    }

    private async Task<List<int>> ResolveBranchIdsAsync(
        List<int>? requestedBranchIds,
        CancellationToken cancellationToken)
    {
        if (requestedBranchIds is { Count: > 0 })
        {
            var valid = requestedBranchIds.Where(id => id > 0).Distinct().ToList();
            if (valid.Count > 0)
                return valid;
        }

        // Önce yapılandırılmış (BilsoftV5Options:BranchId / runtime) şube ID'sini dene
        if (int.TryParse(EffectiveBranchId, out var configuredBranchId) && configuredBranchId > 0)
        {
            return new List<int> { configuredBranchId };
        }

        if (string.IsNullOrWhiteSpace(_selectedBranchId))
        {
            await EnsureAccessTokenAsync(forceRefresh: false, cancellationToken);
        }

        if (int.TryParse(_selectedBranchId, out var sessionBranchId) && sessionBranchId > 0)
        {
            return new List<int> { sessionBranchId };
        }

        return new List<int>();
    }

    /// <summary>
    /// POST /api/StockVariant/list-with-balance
    /// </summary>
    public Task<BilsoftV5ApiResult> GetStockVariantListWithBalanceAsync(object? filterPayload = null, CancellationToken cancellationToken = default) =>
        SendAuthorizedAsync(HttpMethod.Post, "/api/StockVariant/list-with-balance", filterPayload ?? new { }, cancellationToken);

    /// <summary>
    /// POST /api/ExchangeRate/getlastrate
    /// </summary>
    public Task<BilsoftV5ApiResult> GetLastExchangeRateAsync(object? requestPayload = null, CancellationToken cancellationToken = default) =>
        SendAuthorizedAsync(HttpMethod.Post, "/api/ExchangeRate/getlastrate", requestPayload ?? new { }, cancellationToken);

    /// <summary>
    /// POST /api/Current/list/with-balance
    /// </summary>
    public Task<BilsoftV5ApiResult> GetCurrentListWithBalanceAsync(JsonElement? payload = null, CancellationToken cancellationToken = default) =>
        SendAuthorizedAsync(HttpMethod.Post, "/api/Current/list/with-balance", NormalizePassThroughPayload(payload), cancellationToken);

    /// <summary>
    /// POST /api/Safe/list/with-balance
    /// </summary>
    public Task<BilsoftV5ApiResult> GetSafeListWithBalanceAsync(JsonElement? payload = null, CancellationToken cancellationToken = default) =>
        SendAuthorizedAsync(HttpMethod.Post, "/api/Safe/list/with-balance", NormalizePassThroughPayload(payload), cancellationToken);

    /// <summary>
    /// POST /api/BankAccount/list/with-balance
    /// </summary>
    public Task<BilsoftV5ApiResult> GetBankAccountListWithBalanceAsync(JsonElement? payload = null, CancellationToken cancellationToken = default) =>
        SendAuthorizedAsync(HttpMethod.Post, "/api/BankAccount/list/with-balance", NormalizePassThroughPayload(payload), cancellationToken);

    /// <summary>
    /// POST /api/ExchangeRate/getlastratesbatch
    /// </summary>
    public Task<BilsoftV5ApiResult> GetLastExchangeRatesBatchAsync(JsonElement? payload = null, CancellationToken cancellationToken = default) =>
        SendAuthorizedAsync(HttpMethod.Post, "/api/ExchangeRate/getlastratesbatch", NormalizePassThroughPayload(payload), cancellationToken);

    /// <summary>
    /// GET /api/HizliSatisAyar/getbysube
    /// </summary>
    public Task<BilsoftV5ApiResult> GetPosSettingsByBranchAsync(string? queryString = null, CancellationToken cancellationToken = default)
    {
        var path = "/api/HizliSatisAyar/getbysube";
        if (!string.IsNullOrWhiteSpace(queryString))
        {
            var trimmed = queryString.Trim();
            path = trimmed.StartsWith('?') ? $"{path}{trimmed}" : $"{path}?{trimmed}";
        }

        return SendAuthorizedAsync(HttpMethod.Get, path, null, cancellationToken);
    }

    /// <summary>
    /// POST /api/EndOfDayReport/GetEndOfDayReport
    /// </summary>
    public Task<BilsoftV5ApiResult> GetEndOfDayReportAsync(JsonElement? payload = null, CancellationToken cancellationToken = default) =>
        SendAuthorizedAsync(HttpMethod.Post, "/api/EndOfDayReport/GetEndOfDayReport", NormalizePassThroughPayload(payload), cancellationToken);

    private static object NormalizePassThroughPayload(JsonElement? payload) =>
        payload.HasValue && payload.Value.ValueKind != JsonValueKind.Undefined && payload.Value.ValueKind != JsonValueKind.Null
            ? payload.Value
            : new { };

    /// <summary>
    /// GET /api/Stock/form/{stockId}
    /// </summary>
    public Task<BilsoftV5ApiResult> GetStockFormAsync(int stockId, CancellationToken cancellationToken = default) =>
        SendAuthorizedAsync(HttpMethod.Get, $"/api/Stock/form/{stockId}", null, cancellationToken);

    /// <summary>
    /// PUT /api/Stock/form/{stockId}
    /// </summary>
    public Task<BilsoftV5ApiResult> UpdateStockFormAsync(
        int stockId,
        JsonElement payload,
        CancellationToken cancellationToken = default) =>
        SendAuthorizedAsync(HttpMethod.Put, $"/api/Stock/form/{stockId}", payload, cancellationToken);

    // ==================== 2B. STOK YARDIMCI SEÇİM LİSTELERİ ====================

    /// <summary>
    /// POST /api/StockCategory/list
    /// </summary>
    public Task<BilsoftV5ApiResult> GetStockCategoryListAsync(object? filterPayload = null, CancellationToken cancellationToken = default) =>
        SendAuthorizedAsync(HttpMethod.Post, "/api/StockCategory/list", filterPayload ?? new { }, cancellationToken);

    /// <summary>
    /// POST /api/StockBrand/list
    /// </summary>
    public Task<BilsoftV5ApiResult> GetStockBrandListAsync(object? filterPayload = null, CancellationToken cancellationToken = default) =>
        SendAuthorizedAsync(HttpMethod.Post, "/api/StockBrand/list", filterPayload ?? new { }, cancellationToken);

    /// <summary>
    /// POST /api/StockType/list
    /// </summary>
    public Task<BilsoftV5ApiResult> GetStockTypeListAsync(object? filterPayload = null, CancellationToken cancellationToken = default) =>
        SendAuthorizedAsync(HttpMethod.Post, "/api/StockType/list", filterPayload ?? new { }, cancellationToken);

    /// <summary>
    /// POST /api/StockUnit/list
    /// </summary>
    public Task<BilsoftV5ApiResult> GetStockUnitListAsync(object? filterPayload = null, CancellationToken cancellationToken = default) =>
        SendAuthorizedAsync(HttpMethod.Post, "/api/StockUnit/list", filterPayload ?? new { }, cancellationToken);

    /// <summary>
    /// POST /api/Currency/getall
    /// </summary>
    public Task<BilsoftV5ApiResult> GetCurrencyListAsync(object? filterPayload = null, CancellationToken cancellationToken = default) =>
        SendAuthorizedAsync(HttpMethod.Post, "/api/Currency/getall", filterPayload ?? new { }, cancellationToken);

    /// <summary>
    /// POST /api/Tax/list
    /// </summary>
    public Task<BilsoftV5ApiResult> GetTaxListAsync(object? filterPayload = null, CancellationToken cancellationToken = default) =>
        SendAuthorizedAsync(HttpMethod.Post, "/api/Tax/list", filterPayload ?? new { }, cancellationToken);

    // ==================== 3. CREATE ENDPOINTS ====================

    /// <summary>
    /// POST /api/Stock/create (opsiyonel autoBarcode ile otomatik barkod üretip ilk varyantın ilk alt birimine ekler)
    /// </summary>
    public async Task<BilsoftV5CreateStockResultDto> CreateStockAsync(
        BilsoftV5CreateStockRequest request,
        bool autoBarcode = false,
        int? barcodeType = null,
        CancellationToken cancellationToken = default)
    {
        string? generatedBarcode = null;

        if (autoBarcode &&
            request.Variants is { Count: > 0 } &&
            request.Variants[0].SubUnits is { Count: > 0 })
        {
            var firstSubUnit = request.Variants[0].SubUnits[0];
            firstSubUnit.Barcodes ??= new List<BilsoftV5StockBarcodeDto>();

            if (firstSubUnit.Barcodes.Count == 0)
            {
                var barcodeRes = await GenerateStockVariantBarcodeAsync(barcodeType, cancellationToken);
                if (!barcodeRes.Success)
                {
                    return new BilsoftV5CreateStockResultDto
                    {
                        Success = false,
                        StatusCode = barcodeRes.StatusCode,
                        Code = barcodeRes.Error?.Code ?? "BARCODE_GENERATION_FAILED",
                        Message = barcodeRes.Error?.Message ?? "Otomatik barkod üretilemedi.",
                        Error = barcodeRes.Error
                    };
                }

                generatedBarcode = ExtractGeneratedBarcode(barcodeRes.Data, barcodeRes.RawRoot, out var responseBarcodeType);
                if (string.IsNullOrWhiteSpace(generatedBarcode))
                {
                    return new BilsoftV5CreateStockResultDto
                    {
                        Success = false,
                        StatusCode = barcodeRes.StatusCode,
                        Code = "BARCODE_PARSE_FAILED",
                        Message = "GenerateBarcode yanıtından barkod değeri okunamadı."
                    };
                }

                firstSubUnit.Barcodes.Add(new BilsoftV5StockBarcodeDto
                {
                    BarcodeId = null,
                    Barcode = generatedBarcode,
                    BarcodeType = barcodeType ?? responseBarcodeType,
                    IsActive = true
                });
            }
        }

        var apiResult = await SendAuthorizedAsync(HttpMethod.Post, "/api/Stock/create", request, cancellationToken);

        string? responseCode = null;
        string? responseMessage = null;
        if (apiResult.RawRoot.HasValue && apiResult.RawRoot.Value.ValueKind == JsonValueKind.Object)
        {
            responseCode = ReadStringAny(apiResult.RawRoot.Value, "code");
            responseMessage = ReadStringAny(apiResult.RawRoot.Value, "message");
        }

        if (!apiResult.Success)
        {
            return new BilsoftV5CreateStockResultDto
            {
                Success = false,
                StatusCode = apiResult.StatusCode,
                Code = apiResult.Error?.Code ?? responseCode,
                Message = apiResult.Error?.Message ?? responseMessage ?? "Bilsoft V5 stok oluşturma başarısız.",
                GeneratedBarcode = generatedBarcode,
                Error = apiResult.Error
            };
        }

        BilsoftV5CreatedStockDataDto? createdData = null;
        if (apiResult.Data.HasValue && apiResult.Data.Value.ValueKind == JsonValueKind.Object)
        {
            try
            {
                createdData = JsonSerializer.Deserialize<BilsoftV5CreatedStockDataDto>(
                    apiResult.Data.Value.GetRawText(),
                    SerializerOptions);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Bilsoft V5 /api/Stock/create data payload could not be mapped to BilsoftV5CreatedStockDataDto.");
            }
        }

        return new BilsoftV5CreateStockResultDto
        {
            Success = true,
            StatusCode = apiResult.StatusCode,
            Code = responseCode ?? "StockAdded",
            Message = responseMessage ?? "Stok kartı oluşturuldu.",
            GeneratedBarcode = generatedBarcode,
            Data = createdData
        };
    }

    private static string? ExtractGeneratedBarcode(JsonElement? data, JsonElement? rawRoot, out int? barcodeType)
    {
        barcodeType = null;

        if (data.HasValue)
        {
            var fromData = ReadBarcodeFromElement(data.Value, allowCodeFallback: true, out barcodeType);
            if (!string.IsNullOrWhiteSpace(fromData))
                return fromData;
        }

        if (rawRoot.HasValue)
        {
            var fromRoot = ReadBarcodeFromElement(rawRoot.Value, allowCodeFallback: false, out var rootBarcodeType);
            barcodeType ??= rootBarcodeType;
            if (!string.IsNullOrWhiteSpace(fromRoot))
                return fromRoot;
        }

        return null;
    }

    private static string? ReadBarcodeFromElement(JsonElement el, bool allowCodeFallback, out int? barcodeType)
    {
        barcodeType = null;

        if (el.ValueKind == JsonValueKind.String)
        {
            var s = el.GetString()?.Trim();
            return string.IsNullOrWhiteSpace(s) ? null : s;
        }

        if (el.ValueKind == JsonValueKind.Number)
        {
            return el.GetRawText();
        }

        if (el.ValueKind == JsonValueKind.Object)
        {
            if (TryGetPropertyIgnoreCase(el, "barcodeType", out var btEl) &&
                btEl.ValueKind == JsonValueKind.Number &&
                btEl.TryGetInt32(out var bt))
            {
                barcodeType = bt;
            }

            var val = allowCodeFallback
                ? ReadStringAny(el, "barcode", "barcodeNo", "value", "code")
                : ReadStringAny(el, "barcode", "barcodeNo", "value");

            return string.IsNullOrWhiteSpace(val) ? null : val.Trim();
        }

        return null;
    }

    /// <summary>
    /// POST /api/current/create
    /// </summary>
    public async Task<BilsoftV5CreateCurrentResultDto> CreateCurrentAsync(
        BilsoftV5CreateCurrentRequest request,
        CancellationToken cancellationToken = default)
    {
        var apiResult = await SendAuthorizedAsync(HttpMethod.Post, "/api/current/create", request, cancellationToken);

        string? responseCode = null;
        string? responseMessage = null;
        if (apiResult.RawRoot.HasValue && apiResult.RawRoot.Value.ValueKind == JsonValueKind.Object)
        {
            responseCode = ReadStringAny(apiResult.RawRoot.Value, "code");
            responseMessage = ReadStringAny(apiResult.RawRoot.Value, "message");
        }

        if (!apiResult.Success)
        {
            return new BilsoftV5CreateCurrentResultDto
            {
                Success = false,
                StatusCode = apiResult.StatusCode,
                Code = apiResult.Error?.Code ?? responseCode,
                Message = apiResult.Error?.Message ?? responseMessage ?? "Bilsoft V5 cari oluşturma başarısız.",
                Error = apiResult.Error
            };
        }

        BilsoftV5CreatedCurrentDataDto? createdData = null;
        if (apiResult.Data.HasValue && apiResult.Data.Value.ValueKind == JsonValueKind.Object)
        {
            try
            {
                createdData = JsonSerializer.Deserialize<BilsoftV5CreatedCurrentDataDto>(
                    apiResult.Data.Value.GetRawText(),
                    SerializerOptions);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Bilsoft V5 /api/current/create data payload could not be mapped to BilsoftV5CreatedCurrentDataDto.");
            }
        }

        return new BilsoftV5CreateCurrentResultDto
        {
            Success = true,
            StatusCode = apiResult.StatusCode,
            Code = responseCode ?? "CurrentAdded",
            Message = responseMessage ?? "Cari kartı oluşturuldu.",
            Data = createdData
        };
    }

    /// <summary>
    /// POST /api/invoice/create
    /// </summary>
    public async Task<BilsoftV5CreateInvoiceResultDto> CreateInvoiceAsync(
        BilsoftV5CreateInvoiceRequest request,
        CancellationToken cancellationToken = default)
    {
        var apiResult = await SendAuthorizedAsync(HttpMethod.Post, "/api/invoice/create", request, cancellationToken);

        string? responseCode = null;
        string? responseMessage = null;
        if (apiResult.RawRoot.HasValue && apiResult.RawRoot.Value.ValueKind == JsonValueKind.Object)
        {
            responseCode = ReadStringAny(apiResult.RawRoot.Value, "code");
            responseMessage = ReadStringAny(apiResult.RawRoot.Value, "message");
        }

        if (!apiResult.Success)
        {
            return new BilsoftV5CreateInvoiceResultDto
            {
                Success = false,
                StatusCode = apiResult.StatusCode,
                Code = apiResult.Error?.Code ?? responseCode,
                Message = apiResult.Error?.Message ?? responseMessage ?? "Bilsoft V5 fatura oluşturma başarısız.",
                Error = apiResult.Error
            };
        }

        BilsoftV5CreatedInvoiceDataDto? createdData = null;
        if (apiResult.Data.HasValue && apiResult.Data.Value.ValueKind == JsonValueKind.Object)
        {
            try
            {
                createdData = JsonSerializer.Deserialize<BilsoftV5CreatedInvoiceDataDto>(
                    apiResult.Data.Value.GetRawText(),
                    SerializerOptions);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Bilsoft V5 /api/invoice/create data payload could not be mapped to BilsoftV5CreatedInvoiceDataDto.");
            }
        }

        return new BilsoftV5CreateInvoiceResultDto
        {
            Success = true,
            StatusCode = apiResult.StatusCode,
            Code = responseCode,
            Message = responseMessage ?? "Fatura oluşturuldu.",
            Data = createdData
        };
    }

    // TODO: Diğer Bilsoft V5 create uçları canlı şemaları doğrulandıktan sonra eklenecek:
    // - TODO: CreateStockVariantAsync -> POST /api/StockVariant/create

    // ==================== 4. QUICK CONNECTION TEST ====================

    /// <summary>
    /// V5 bağlantısını doğrular: giriş yapıp token alır, stok ve cari listesini çeker,
    /// token değerini gizleyerek özet sonucu döner.
    /// </summary>
    public async Task<BilsoftV5TestResponseDto> RunConnectionTestAsync(CancellationToken cancellationToken = default)
    {
        var token = await EnsureAccessTokenAsync(forceRefresh: false, cancellationToken);
        var authState = GetAuthState();

        if (string.IsNullOrWhiteSpace(token))
        {
            return new BilsoftV5TestResponseDto
            {
                Success = false,
                Message = authState.StatusMessage,
                Auth = authState
            };
        }

        var stocksTask = GetStockListAsync(new { }, cancellationToken);
        var currentsTask = GetCurrentSelectionListAsync(new { }, cancellationToken);
        await Task.WhenAll(stocksTask, currentsTask);

        var stocksRes = stocksTask.Result;
        var currentsRes = currentsTask.Result;

        var (stocksCount, stocksSample) = ExtractCountAndSample(stocksRes.Data ?? stocksRes.RawRoot, maxSample: 5);
        var (currentsCount, currentsSample) = ExtractCountAndSample(currentsRes.Data ?? currentsRes.RawRoot, maxSample: 5);

        var overallSuccess = stocksRes.Success && currentsRes.Success;

        return new BilsoftV5TestResponseDto
        {
            Success = overallSuccess,
            Message = overallSuccess
                ? $"Bilsoft V5 bağlantısı doğrulandı. {stocksCount} stok ve {currentsCount} cari kaydı okundu."
                : "Bilsoft V5 girişi başarılı ancak okuma isteklerinden biri veya birkaçı hata döndürdü.",
            Auth = GetAuthState(),
            StocksSuccess = stocksRes.Success,
            StocksCount = stocksCount,
            StocksSample = stocksSample,
            StocksError = stocksRes.Error,
            CurrentsSuccess = currentsRes.Success,
            CurrentsCount = currentsCount,
            CurrentsSample = currentsSample,
            CurrentsError = currentsRes.Error
        };
    }

    // ==================== 5. CORE AUTHORIZED HTTP HELPER ====================

    private async Task<BilsoftV5ApiResult> SendAuthorizedAsync(
        HttpMethod method,
        string path,
        object? bodyPayload,
        CancellationToken cancellationToken)
    {
        var token = await EnsureAccessTokenAsync(forceRefresh: false, cancellationToken);
        if (string.IsNullOrWhiteSpace(token))
        {
            return new BilsoftV5ApiResult
            {
                Success = false,
                StatusCode = (int)HttpStatusCode.Unauthorized,
                Error = new BilsoftV5ErrorInfo
                {
                    StatusCode = (int)HttpStatusCode.Unauthorized,
                    Code = "AUTH_TOKEN_UNAVAILABLE",
                    Message = _lastStatusMessage
                }
            };
        }

        var result = await ExecuteSingleRequestAsync(method, path, bodyPayload, token, cancellationToken);

        // 401 alınırsa RefreshToken / yeniden giriş ile bir kez daha dene
        if (result.StatusCode == (int)HttpStatusCode.Unauthorized)
        {
            _logger.LogWarning("Bilsoft V5 {Path} returned 401; attempting token refresh / re-login and retrying once.", path);
            var refreshedToken = await EnsureAccessTokenAsync(forceRefresh: true, cancellationToken);
            if (!string.IsNullOrWhiteSpace(refreshedToken))
            {
                result = await ExecuteSingleRequestAsync(method, path, bodyPayload, refreshedToken, cancellationToken);
            }
        }

        return result;
    }

    private async Task<BilsoftV5ApiResult> ExecuteSingleRequestAsync(
        HttpMethod method,
        string path,
        object? bodyPayload,
        string bearerToken,
        CancellationToken cancellationToken)
    {
        try
        {
            var client = _httpClientFactory.CreateClient("BilsoftV5Api");
            using var req = new HttpRequestMessage(method, $"{_options.BaseUrl}{path}");
            req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", bearerToken);

            if (method != HttpMethod.Get && method != HttpMethod.Head)
            {
                req.Content = CreateJsonContent(bodyPayload ?? new { });
            }

            using var resp = await client.SendAsync(req, cancellationToken);
            var rawBody = await resp.Content.ReadAsStringAsync(cancellationToken);
            var statusCode = (int)resp.StatusCode;

            if (!resp.IsSuccessStatusCode || IsEnvelopeFailure(rawBody))
            {
                var err = ExtractErrorInfo(resp, rawBody);
                LogApiError(path, err);
                return new BilsoftV5ApiResult
                {
                    Success = false,
                    StatusCode = statusCode,
                    RawRoot = TryParseJsonElement(rawBody),
                    Error = err
                };
            }

            var root = TryParseJsonElement(rawBody);
            JsonElement? dataEl = null;
            if (root.HasValue && root.Value.ValueKind == JsonValueKind.Object &&
                TryGetPropertyIgnoreCase(root.Value, "data", out var extractedData))
            {
                dataEl = extractedData.Clone();
            }
            else if (root.HasValue)
            {
                dataEl = root.Value.Clone();
            }

            return new BilsoftV5ApiResult
            {
                Success = true,
                StatusCode = statusCode,
                Data = dataEl,
                RawRoot = root
            };
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Bilsoft V5 request {Method} {Path} threw an exception.", method.Method, path);
            return new BilsoftV5ApiResult
            {
                Success = false,
                StatusCode = 0,
                Error = new BilsoftV5ErrorInfo
                {
                    StatusCode = 0,
                    Code = "HTTP_EXCEPTION",
                    Message = ex.Message
                }
            };
        }
    }

    // ==================== 6. STRUCTURED LOGGING & JSON PARSING HELPERS ====================

    private void LogApiError(string endpoint, BilsoftV5ErrorInfo err)
    {
        if (err.StatusCode is 401 or 403 or 429 or 503)
        {
            _logger.LogWarning(
                "Bilsoft V5 HTTP {StatusCode} error on {Endpoint} | Code={Code} | Message={Message} | CorrelationId={CorrelationId}",
                err.StatusCode,
                endpoint,
                err.Code ?? "-",
                err.Message ?? "-",
                err.CorrelationId ?? "-");
            return;
        }

        _logger.LogWarning(
            "Bilsoft V5 API error on {Endpoint} (HTTP {StatusCode}) | Code={Code} | Message={Message} | CorrelationId={CorrelationId}",
            endpoint,
            err.StatusCode,
            err.Code ?? "-",
            err.Message ?? "-",
            err.CorrelationId ?? "-");
    }

    private static BilsoftV5ErrorInfo ExtractErrorInfo(HttpResponseMessage response, string rawBody)
    {
        var info = new BilsoftV5ErrorInfo
        {
            StatusCode = (int)response.StatusCode
        };

        // Header üzerinden correlationId fallback
        foreach (var headerName in new[] { "X-Correlation-Id", "X-Correlation-ID", "Correlation-Id", "X-Request-Id" })
        {
            if (response.Headers.TryGetValues(headerName, out var vals))
            {
                var first = vals.FirstOrDefault();
                if (!string.IsNullOrWhiteSpace(first))
                {
                    info.CorrelationId = first;
                    break;
                }
            }
        }

        if (!string.IsNullOrWhiteSpace(rawBody))
        {
            try
            {
                using var doc = JsonDocument.Parse(rawBody);
                var root = doc.RootElement;
                if (root.ValueKind == JsonValueKind.Object)
                {
                    info.Code = ReadStringAny(root, "code", "errorCode", "statusCode");
                    info.Message = ReadStringAny(root, "message", "errorMessage", "title", "detail");
                    var bodyCorrId = ReadStringAny(root, "correlationId", "traceId", "requestId");
                    if (!string.IsNullOrWhiteSpace(bodyCorrId))
                    {
                        info.CorrelationId = bodyCorrId;
                    }
                }
            }
            catch
            {
                // JSON değilse düz metin özetini mesaj olarak kullan
                info.Message = rawBody.Length > 300 ? rawBody[..300] : rawBody;
            }
        }

        if (string.IsNullOrWhiteSpace(info.Message))
        {
            info.Message = response.ReasonPhrase ?? $"HTTP {(int)response.StatusCode}";
        }

        return info;
    }

    private static List<BilsoftV5BranchDto> ExtractBranches(string json)
    {
        var results = new List<BilsoftV5BranchDto>();
        if (string.IsNullOrWhiteSpace(json)) return results;

        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            var target = TryGetPropertyIgnoreCase(root, "data", out var dataEl) ? dataEl : root;
            CollectBranchesRecursive(target, null, null, results);
        }
        catch
        {
            // ignore parse errors
        }

        return results
            .Where(b => !string.IsNullOrWhiteSpace(b.BranchId))
            .GroupBy(b => b.BranchId, StringComparer.OrdinalIgnoreCase)
            .Select(g => g.First())
            .ToList();
    }

    private static void CollectBranchesRecursive(
        JsonElement el,
        string? inheritedTaxNo,
        string? inheritedCompany,
        List<BilsoftV5BranchDto> output)
    {
        if (el.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in el.EnumerateArray())
            {
                CollectBranchesRecursive(item, inheritedTaxNo, inheritedCompany, output);
            }
            return;
        }

        if (el.ValueKind != JsonValueKind.Object)
            return;

        var currentTax = ReadStringAny(el, "vergino", "vergiNo", "vergiNumarasi", "taxNo") ?? inheritedTaxNo;
        var currentCompany = ReadStringAny(el, "firmaAd", "firmaAdi", "companyName", "unvan") ?? inheritedCompany;

        // Alt şube listesi taşıyan container alanları varsa önce onları tara
        var descendedIntoBranches = false;
        foreach (var childArrKey in new[] { "subeler", "subeListesi", "subeDTO", "branches", "firmaSubeler", "items", "list", "firmalar", "firmaListesi", "donemler" })
        {
            if (TryGetPropertyIgnoreCase(el, childArrKey, out var childEl) &&
                (childEl.ValueKind == JsonValueKind.Array || childEl.ValueKind == JsonValueKind.Object))
            {
                descendedIntoBranches = true;
                CollectBranchesRecursive(childEl, currentTax, currentCompany, output);
            }
        }

        // Doğrudan şube kaydı (subeId / branchId / id)
        var branchId = ReadScalarAsStringAny(el, "subeId", "branchId");
        if (string.IsNullOrWhiteSpace(branchId) && !descendedIntoBranches)
        {
            branchId = ReadScalarAsStringAny(el, "id");
        }

        if (!string.IsNullOrWhiteSpace(branchId))
        {
            var branchName = ReadStringAny(el, "subeAdi", "subeAd", "branchName", "ad", "name") ?? $"Şube #{branchId}";
            output.Add(new BilsoftV5BranchDto
            {
                BranchId = branchId,
                BranchName = branchName,
                TaxNo = currentTax,
                CompanyName = currentCompany
            });
        }
    }

    private static bool TryExtractAuthTokens(
        string json,
        out string? token,
        out string? refreshToken,
        out DateTime? tokenExpirationUtc,
        out DateTime? refreshExpirationUtc)
    {
        token = null;
        refreshToken = null;
        tokenExpirationUtc = null;
        refreshExpirationUtc = null;

        if (string.IsNullOrWhiteSpace(json)) return false;

        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            var container = TryGetPropertyIgnoreCase(root, "data", out var dataEl) && dataEl.ValueKind == JsonValueKind.Object
                ? dataEl
                : root;

            token = ReadStringAny(container, "token", "accessToken", "jwtToken")
                    ?? ReadStringAny(root, "token", "accessToken");

            refreshToken = ReadStringAny(container, "refreshToken", "refresh_token")
                           ?? ReadStringAny(root, "refreshToken", "refresh_token");

            tokenExpirationUtc = ReadExpirationUtc(container, "expiration", "tokenExpiration", "expiresAt", "accessTokenExpiration")
                                 ?? ReadExpirationSecondsUtc(container, "expiresIn", "expires_in");

            refreshExpirationUtc = ReadExpirationUtc(container, "refreshTokenExpiration", "refreshExpiresAt", "refreshTokenExpiresAt")
                                   ?? ReadExpirationSecondsUtc(container, "refreshExpiresIn", "refresh_expires_in");

            return !string.IsNullOrWhiteSpace(token);
        }
        catch
        {
            return false;
        }
    }

    private static DateTime? TryReadJwtExpirationUtc(string jwt)
    {
        try
        {
            var parts = jwt.Split('.');
            if (parts.Length < 2) return null;

            var payload = parts[1].Replace('-', '+').Replace('_', '/');
            switch (payload.Length % 4)
            {
                case 2: payload += "=="; break;
                case 3: payload += "="; break;
            }

            var bytes = Convert.FromBase64String(payload);
            using var doc = JsonDocument.Parse(bytes);
            if (TryGetPropertyIgnoreCase(doc.RootElement, "exp", out var expEl) &&
                expEl.ValueKind == JsonValueKind.Number &&
                expEl.TryGetInt64(out var expUnix))
            {
                return DateTimeOffset.FromUnixTimeSeconds(expUnix).UtcDateTime;
            }
        }
        catch
        {
            // ignore malformed JWT
        }

        return null;
    }

    private static (int Count, List<JsonElement> Sample) ExtractCountAndSample(JsonElement? element, int maxSample)
    {
        var sample = new List<JsonElement>();
        if (!element.HasValue) return (0, sample);

        var el = element.Value;
        JsonElement? arrayEl = null;

        if (el.ValueKind == JsonValueKind.Array)
        {
            arrayEl = el;
        }
        else if (el.ValueKind == JsonValueKind.Object)
        {
            foreach (var key in new[] { "items", "list", "data", "records", "results", "rows" })
            {
                if (TryGetPropertyIgnoreCase(el, key, out var candidate) && candidate.ValueKind == JsonValueKind.Array)
                {
                    arrayEl = candidate;
                    break;
                }
            }
        }

        if (!arrayEl.HasValue)
        {
            sample.Add(el.Clone());
            return (1, sample);
        }

        var count = arrayEl.Value.GetArrayLength();
        var i = 0;
        foreach (var item in arrayEl.Value.EnumerateArray())
        {
            if (i >= maxSample) break;
            sample.Add(item.Clone());
            i++;
        }

        // Toplam sayfa bilgisi (totalCount / totalRecords) varsa onu tercih et
        if (el.ValueKind == JsonValueKind.Object)
        {
            foreach (var totalKey in new[] { "totalCount", "totalRecords", "total", "count" })
            {
                if (TryGetPropertyIgnoreCase(el, totalKey, out var totalEl) &&
                    totalEl.ValueKind == JsonValueKind.Number &&
                    totalEl.TryGetInt32(out var totalNum) &&
                    totalNum > count)
                {
                    count = totalNum;
                    break;
                }
            }
        }

        return (count, sample);
    }

    private static object ParseBranchIdValue(string branchId)
    {
        if (int.TryParse(branchId, out var intId))
            return intId;
        if (long.TryParse(branchId, out var longId))
            return longId;
        return branchId;
    }

    private static StringContent CreateJsonContent(object payload)
    {
        string json;
        if (payload is JsonElement je)
        {
            json = je.ValueKind is JsonValueKind.Undefined or JsonValueKind.Null
                ? "{}"
                : je.GetRawText();
        }
        else
        {
            json = JsonSerializer.Serialize(payload, SerializerOptions);
        }

        return new StringContent(json, Encoding.UTF8, "application/json");
    }

    private static bool IsEnvelopeFailure(string rawBody)
    {
        if (string.IsNullOrWhiteSpace(rawBody)) return false;
        try
        {
            using var doc = JsonDocument.Parse(rawBody);
            if (doc.RootElement.ValueKind == JsonValueKind.Object &&
                TryGetPropertyIgnoreCase(doc.RootElement, "success", out var succEl) &&
                succEl.ValueKind == JsonValueKind.False)
            {
                return true;
            }
        }
        catch
        {
            // ignore
        }

        return false;
    }

    private static JsonElement? TryParseJsonElement(string rawBody)
    {
        if (string.IsNullOrWhiteSpace(rawBody)) return null;
        try
        {
            using var doc = JsonDocument.Parse(rawBody);
            return doc.RootElement.Clone();
        }
        catch
        {
            return null;
        }
    }

    private static bool TryGetPropertyIgnoreCase(JsonElement obj, string propertyName, out JsonElement value)
    {
        if (obj.ValueKind == JsonValueKind.Object)
        {
            if (obj.TryGetProperty(propertyName, out value))
                return true;

            foreach (var prop in obj.EnumerateObject())
            {
                if (string.Equals(prop.Name, propertyName, StringComparison.OrdinalIgnoreCase))
                {
                    value = prop.Value;
                    return true;
                }
            }
        }

        value = default;
        return false;
    }

    private static string? ReadStringAny(JsonElement obj, params string[] keys)
    {
        foreach (var key in keys)
        {
            if (TryGetPropertyIgnoreCase(obj, key, out var el))
            {
                if (el.ValueKind == JsonValueKind.String)
                {
                    var s = el.GetString();
                    if (!string.IsNullOrWhiteSpace(s)) return s;
                }
                else if (el.ValueKind == JsonValueKind.Number)
                {
                    return el.GetRawText();
                }
            }
        }

        return null;
    }

    private static string? ReadScalarAsStringAny(JsonElement obj, params string[] keys)
    {
        foreach (var key in keys)
        {
            if (TryGetPropertyIgnoreCase(obj, key, out var el))
            {
                if (el.ValueKind == JsonValueKind.String)
                {
                    var s = el.GetString()?.Trim();
                    if (!string.IsNullOrWhiteSpace(s)) return s;
                }
                else if (el.ValueKind == JsonValueKind.Number)
                {
                    return el.GetRawText();
                }
            }
        }

        return null;
    }

    private static DateTime? ReadExpirationUtc(JsonElement obj, params string[] keys)
    {
        foreach (var key in keys)
        {
            if (TryGetPropertyIgnoreCase(obj, key, out var el) &&
                el.ValueKind == JsonValueKind.String &&
                DateTime.TryParse(el.GetString(), out var dt))
            {
                return dt.Kind == DateTimeKind.Unspecified
                    ? DateTime.SpecifyKind(dt, DateTimeKind.Utc)
                    : dt.ToUniversalTime();
            }
        }

        return null;
    }

    private static DateTime? ReadExpirationSecondsUtc(JsonElement obj, params string[] keys)
    {
        foreach (var key in keys)
        {
            if (TryGetPropertyIgnoreCase(obj, key, out var el) &&
                el.ValueKind == JsonValueKind.Number &&
                el.TryGetInt64(out var seconds) &&
                seconds > 0)
            {
                return DateTime.UtcNow.AddSeconds(seconds);
            }
        }

        return null;
    }
}
