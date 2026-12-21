namespace CDIM.Core.Interfaces.Services;

public class DeliveryResult
{
    public bool    Success    { get; set; }
    public string  Message    { get; set; } = string.Empty;
    public string? RemotePath { get; set; }
}

/// <summary>Delivers an approved, scrubbed file to the package's SFTP Output Folder.</summary>
public interface IOutputDeliveryService
{
    Task<DeliveryResult> DeliverAsync(int fileRunId);
}
