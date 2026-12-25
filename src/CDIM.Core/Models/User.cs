namespace CDIM.Core.Models;

public class User
{
    public int      UserId        { get; set; }
    public string   FullName      { get; set; } = string.Empty;
    public string   Email         { get; set; } = string.Empty;
    public string   PasswordHash  { get; set; } = string.Empty;
    public string   Role          { get; set; } = "Processor";
    public string   ClientAccess  { get; set; } = "All";
    public bool     IsActive      { get; set; } = true;
    public DateTime? LastActiveAt { get; set; }
    public DateTime CreatedAt     { get; set; }

    public string Initials => string.Concat(
        FullName.Split(' ', StringSplitOptions.RemoveEmptyEntries)
                .Where(w => w.Length > 0)
                .Take(2)
                .Select(w => char.ToUpper(w[0])));
}

public static class UserRoles
{
    public const string Admin          = "Admin";
    public const string ProcessManager = "ProcessManager";
    public const string Processor      = "Processor";
    public const string Viewer         = "Viewer";
    public const string PackageManager = "PackageManager";
    public const string FileProcessingAccess = "Admin,PackageManager,Processor";
    public const string ApprovalAccess = "Admin,ProcessManager";
    public const string UserManagementAccess = "Admin";
    public const string ClientManagementAccess = "Admin";
    public const string PackageConfigAccess = "Admin,PackageManager";
    /// <summary>Package Config screens: Admin and Package Manager edit, Viewer may only look (writes are blocked by ViewOnlyForViewer).</summary>
    public const string PackageConfigViewAccess = "Admin,PackageManager,Viewer";

    public static readonly string[] All = [Admin, ProcessManager, Processor, Viewer, PackageManager];
    public const string AllStr = "Admin, ProcessManager, Processor, Viewer, PackageManager";
}
