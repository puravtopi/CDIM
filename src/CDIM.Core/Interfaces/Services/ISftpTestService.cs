namespace CDIM.Core.Interfaces.Services;

public class SftpTestRequest
{
    public string  Host          { get; set; } = string.Empty;
    public int     Port          { get; set; } = 22;
    public string  Username      { get; set; } = string.Empty;
    public string  AuthType      { get; set; } = "Password";   // Password | SshKey | Certificate
    public string? Password      { get; set; }                 // used for this test only, never stored
    public string? PrivateKey    { get; set; }                 // used for this test only, never stored
    public string? Passphrase    { get; set; }
    public int     ClientPackageId { get; set; }               // lets the saved password be used when none is typed
    public string  PickupFolder  { get; set; } = string.Empty;
    public string  ArchiveFolder { get; set; } = string.Empty;
    public string  OutputFolder  { get; set; } = string.Empty;
}

public class SftpTestStep
{
    public string Name   { get; set; } = string.Empty;
    public bool   Ok     { get; set; }
    public string Detail { get; set; } = string.Empty;
}

public class SftpTestResult
{
    public bool           Success  { get; set; }
    public string         Message  { get; set; } = string.Empty;
    public DateTime       TestedAt { get; set; } = DateTime.Now;
    public List<SftpTestStep> Steps { get; set; } = new();
}

public class SftpBrowseEntry
{
    public string   Name        { get; set; } = string.Empty;
    public string   Path        { get; set; } = string.Empty;
    public bool     IsDirectory { get; set; }
    public long     Size        { get; set; }
    public DateTime Modified    { get; set; }
}

public class SftpBrowseResult
{
    public bool    Success { get; set; }
    public string  Message { get; set; } = string.Empty;
    public string  Path    { get; set; } = "/";
    public string? Parent  { get; set; }
    public List<SftpBrowseEntry> Entries { get; set; } = new();
}

public class SftpHeaderResult
{
    public bool         Success  { get; set; }
    public string       Message  { get; set; } = string.Empty;
    public string       FileName { get; set; } = string.Empty;
    public string?      Sheet    { get; set; }
    public List<string> Columns  { get; set; } = new();
}

public interface ISftpTestService
{
    /// <summary>Stores the package's SFTP password encrypted. Blank is ignored.</summary>
    Task SavePasswordAsync(int clientPackageId, string password, string? updatedBy);
    /// <summary>True when a password is saved for the package.</summary>
    Task<bool> HasPasswordAsync(int clientPackageId);
    /// <summary>Removes the saved password.</summary>
    Task ClearPasswordAsync(int clientPackageId);
    /// <summary>The decrypted saved password (for the pickup job), or null.</summary>
    Task<string?> GetPasswordAsync(int clientPackageId);

    /// <summary>Downloads the sample file (read-only) and returns its header row.</summary>
    Task<SftpHeaderResult> ReadHeaderAsync(SftpTestRequest request, string filePath, string? fileType,
                                           string? delimiter, string? sheetName);

    /// <summary>Lists the folders and files at a path on the SFTP server (read-only).</summary>
    Task<SftpBrowseResult> BrowseAsync(SftpTestRequest request, string? path);

    /// <summary>Connects, logs in and checks the pickup / archive / output folders.</summary>
    Task<SftpTestResult> TestAsync(SftpTestRequest request);

    /// <summary>Remembers the outcome against the settings that were tested.</summary>
    Task SaveResultAsync(int clientPackageId, SftpTestRequest request, SftpTestResult result);

    /// <summary>When the package's current settings were last tested successfully, or null.</summary>
    Task<DateTime?> GetValidTestedAtAsync(int clientPackageId, string? host, int port, string? username,
                                          string? authType, string? pickup, string? archive, string? output);
}
