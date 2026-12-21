namespace CDIM.Core.Models;

public class PackageConfig
{
    public int    ConfigId             { get; set; }
    public int    ClientId             { get; set; }
    public string PackageName          { get; set; } = string.Empty;
    public string Version              { get; set; } = "v1.0";
    public bool   RequireSsnForActive  { get; set; } = true;
    public bool   EnforceDateFormat    { get; set; } = true;
    public bool   DuplicateSsnCheck    { get; set; } = true;
    public bool   ValidateStatusValues { get; set; } = true;
    public bool   AutoMapStatusValues  { get; set; } = false;
    public bool   RequireManifestCount { get; set; } = true;
    public bool   AllowPartialDelivery { get; set; } = false;
    public int    ErrorThresholdPct    { get; set; } = 5;
    public string DeliveryMethod       { get; set; } = "Download";
    public string SftpOutboundPath     { get; set; } = string.Empty;
    public bool   IsActive             { get; set; } = true;
    public string LastUpdatedBy        { get; set; } = "System";
    public DateTime LastUpdatedAt      { get; set; }

    // Navigation
    public string ClientName { get; set; } = string.Empty;
}
