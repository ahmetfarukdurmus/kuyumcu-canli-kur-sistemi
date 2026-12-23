namespace KuyumcuKur.Api.Services;

public sealed class BilsoftV5Options
{
    public const string SectionName = "BilsoftV5";

    public string BaseUrl { get; set; } = "https://grandv2api.bilsoft.com";
    public string TaxNo { get; set; } = string.Empty;
    public string Username { get; set; } = string.Empty;
    public string Password { get; set; } = string.Empty;
    public string BranchId { get; set; } = string.Empty;
    public bool RequireRuntimeLogin { get; set; } = true;
}
