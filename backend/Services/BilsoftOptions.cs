namespace KuyumcuKur.Api.Services;

public sealed class BilsoftOptions
{
    public const string SectionName = "Bilsoft";

    public string BaseUrl { get; set; } = "https://apiv4.bilsoft.com";
    public string ApiVersion { get; set; } = "V4";
    public string ApiKullaniciAdi { get; set; } = string.Empty;
    public string ApiSifre { get; set; } = string.Empty;
    public string VergiNumarasi { get; set; } = string.Empty;
    public string KullaniciAdi { get; set; } = string.Empty;
    public string KullaniciSifre { get; set; } = string.Empty;
    public string VeritabaniAd { get; set; } = string.Empty;
    public string DonemYil { get; set; } = "2026";
    public string SubeAd { get; set; } = "Merkez";
    public string MacAdresi { get; set; } = "00-15-5D-01-02-03";
}
