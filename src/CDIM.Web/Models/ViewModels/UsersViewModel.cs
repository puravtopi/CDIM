using System.ComponentModel.DataAnnotations;

namespace CDIM.Web.Models.ViewModels;

// ── List page ──────────────────────────────────────────────────────────────
public class UsersListViewModel
{
    public List<UserRow>  Users      { get; set; } = new();

    // Filter state (round-trip)
    public string? SearchQuery  { get; set; }
    public string? RoleFilter   { get; set; }
    public string? ClientFilter { get; set; }

    public List<string> AvailableRoles   { get; set; } = new();
    public List<string> AvailableClients { get; set; } = new();

    // Invite panel (embedded form on the list page)
    public InviteUserViewModel InviteForm { get; set; } = new();
}

public class UserRow
{
    public int      UserId       { get; set; }
    public string   FullName     { get; set; } = string.Empty;
    public string   Email        { get; set; } = string.Empty;
    public string   Role         { get; set; } = string.Empty;
    public string   ClientAccess { get; set; } = string.Empty;
    public DateTime? LastActiveAt { get; set; }
    public bool     IsActive     { get; set; }

    public string Initials => string.Concat(
        FullName.Split(' ', StringSplitOptions.RemoveEmptyEntries)
                .Where(w => w.Length > 0).Take(2)
                .Select(w => char.ToUpper(w[0])));

    public string RoleClass => Role switch
    {
        "Admin"          => "role-admin",
        "ProcessManager" => "role-pm",
        "Processor"      => "role-processor",
        _                => "role-viewer"
    };
}

// ── Add User ───────────────────────────────────────────────────────────────
public class AddUserViewModel
{
    [Required(ErrorMessage = "Full name is required")]
    [StringLength(100, MinimumLength = 2, ErrorMessage = "Name must be 2–100 characters")]
    [Display(Name = "Full Name")]
    public string FullName { get; set; } = string.Empty;

    [Required(ErrorMessage = "Email is required")]
    [EmailAddress(ErrorMessage = "Enter a valid email")]
    [Display(Name = "Email Address")]
    public string Email { get; set; } = string.Empty;

    [Required(ErrorMessage = "Role is required")]
    [Display(Name = "Role")]
    public string Role { get; set; } = "Processor";

    [Required(ErrorMessage = "Client access is required")]
    [Display(Name = "Client Access")]
    public string ClientAccess { get; set; } = string.Empty;

    [Required(ErrorMessage = "Password is required")]
    [StringLength(100, MinimumLength = 8, ErrorMessage = "Password must be at least 8 characters")]
    [DataType(DataType.Password)]
    [Display(Name = "Password")]
    public string Password { get; set; } = string.Empty;

    [Required(ErrorMessage = "Please confirm the password")]
    [DataType(DataType.Password)]
    [Compare(nameof(Password), ErrorMessage = "Passwords do not match")]
    [Display(Name = "Confirm Password")]
    public string ConfirmPassword { get; set; } = string.Empty;

    // Populated by the controller for the select dropdowns
    public List<string> AvailableRoles   { get; set; } = new();
    public List<string> AvailableClients { get; set; } = new();
}

// ── Edit User ──────────────────────────────────────────────────────────────
public class EditUserViewModel
{
    public int UserId { get; set; }

    [Required(ErrorMessage = "Full name is required")]
    [StringLength(100, MinimumLength = 2)]
    [Display(Name = "Full Name")]
    public string FullName { get; set; } = string.Empty;

    [Display(Name = "Email Address")]
    public string Email { get; set; } = string.Empty;   // read-only on edit

    [Required(ErrorMessage = "Role is required")]
    [Display(Name = "Role")]
    public string Role { get; set; } = string.Empty;

    [Required(ErrorMessage = "Client access is required")]
    [Display(Name = "Client Access")]
    public string ClientAccess { get; set; } = string.Empty;

    [Display(Name = "Active")]
    public bool IsActive { get; set; } = true;

    // Password change (optional on edit — blank = no change)
    [DataType(DataType.Password)]
    [StringLength(100, MinimumLength = 8, ErrorMessage = "Password must be at least 8 characters")]
    [Display(Name = "New Password")]
    public string? NewPassword { get; set; }

    [DataType(DataType.Password)]
    [Compare(nameof(NewPassword), ErrorMessage = "Passwords do not match")]
    [Display(Name = "Confirm New Password")]
    public string? ConfirmNewPassword { get; set; }

    // Populated by controller
    public List<string> AvailableRoles   { get; set; } = new();
    public List<string> AvailableClients { get; set; } = new();
}

// ── Shared option ──────────────────────────────────────────────────────────
//public class ClientOption
//{
//    public int    ClientId   { get; set; }
//    public string Name       { get; set; } = string.Empty;
//    public string PackageName { get; set; } = string.Empty;
//}

// ── Kept for backward compat (Invite panel removed — use AddUser) ──────────
public class InviteUserViewModel
{
    [Required] public string FullName     { get; set; } = string.Empty;
    [Required][EmailAddress] public string Email { get; set; } = string.Empty;
    [Required] public string Role         { get; set; } = "Viewer";
    [Required] public string ClientAccess { get; set; } = string.Empty;
}
