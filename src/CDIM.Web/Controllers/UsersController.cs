using CDIM.Core.Interfaces.Services;
using CDIM.Core.Models;
using CDIM.Web.Models.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CDIM.Web.Controllers;

[Authorize(Roles = UserRoles.UserManagementAccess)]  // Admin, ProcessManager
public class UsersController : Controller
{
    private readonly IUserService            _userService;
    private readonly IClientService          _clientService;
    private readonly ILogger<UsersController> _logger;

    public UsersController(
        IUserService            userService,
        IClientService          clientService,
        ILogger<UsersController> logger)
    {
        _userService   = userService;
        _clientService = clientService;
        _logger        = logger;
    }

    // ── GET /Users ────────────────────────────────────────────────────────
    public async Task<IActionResult> Index(string? search, string? role, string? client)
    {
        ViewData["Title"] = "User Management";

        var users   = await _userService.GetUsersAsync(search, role, client);
        var clients = await _clientService.GetActiveClientsAsync();

        var vm = new UsersListViewModel
        {
            SearchQuery      = search,
            RoleFilter       = role,
            ClientFilter     = client,
            AvailableRoles   = UserRoles.All.ToList(),
            AvailableClients = clients.Select(c => c.Name).ToList(),
            Users            = users.Select(u => new UserRow
            {
                UserId       = u.UserId,
                FullName     = u.FullName,
                Email        = u.Email,
                Role         = u.Role,
                ClientAccess = u.ClientAccess,
                LastActiveAt = u.LastActiveAt,
                IsActive     = u.IsActive,
            }).ToList()
        };

        return View(vm);
    }

    // ── GET /Users/Add ────────────────────────────────────────────────────
    [HttpGet]
    public async Task<IActionResult> Add()
    {
        ViewData["Title"] = "Add User";
        return View(await BuildAddVmAsync(new AddUserViewModel()));
    }

    // ── POST /Users/Add ───────────────────────────────────────────────────
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Add(AddUserViewModel vm)
    {
        if (!ModelState.IsValid)
        {
            ViewData["Title"] = "Add User";
            return View(await BuildAddVmAsync(vm));
        }

        // Hash password and create user
        string hash = BCrypt.Net.BCrypt.HashPassword(vm.Password, workFactor: 12);

        var email = (vm.Email ?? string.Empty).Trim().ToLowerInvariant();   // login looks the e-mail up the same way
        await _userService.InviteUserAsync(vm.FullName, email, vm.Role, vm.ClientAccess);

        // InviteUserAsync uses a placeholder hash — override with the real one
        // by fetching the just-created user and updating it
        var created = (await _userService.GetUsersAsync(email))
            .FirstOrDefault(u => string.Equals(u.Email?.Trim(), email, StringComparison.OrdinalIgnoreCase));
        if (created is not null)
        {
            await _userService.UpdateUserAsync(
                created.UserId, vm.FullName, vm.Role, vm.ClientAccess);
            // the typed password must be saved, otherwise the placeholder hash stays and login always fails
            await _userService.ChangePasswordHashAsync(created.UserId, hash);

            // read it back: the saved hash must accept the typed password
            var saved = await _userService.GetUserAsync(created.UserId);
            if (saved is null || !BCrypt.Net.BCrypt.Verify(vm.Password, saved.PasswordHash))
            {
                _logger.LogError("Password for new user {Email} was not saved correctly", email);
                TempData["Error"] = $"User '{vm.FullName}' was created, but the password could not be saved. Open the user, set the password again and save.";
                return RedirectToAction(nameof(Index));
            }
        }
        else
        {
            TempData["Error"] = $"User '{vm.FullName}' was created, but the password could not be saved. Open the user, set the password again and save.";
            return RedirectToAction(nameof(Index));
        }

        _logger.LogInformation("User {Email} created by {Actor}", vm.Email, User.Identity?.Name);
        TempData["Success"] = $"User '{vm.FullName}' added successfully.";
        return RedirectToAction(nameof(Index));
    }

    // ── GET /Users/Edit/5 ─────────────────────────────────────────────────
    [HttpGet]
    public async Task<IActionResult> Edit(int id)
    {
        ViewData["Title"] = "Edit User";

        var user = await _userService.GetUserAsync(id);
        if (user is null) return NotFound();

        var vm = new EditUserViewModel
        {
            UserId       = user.UserId,
            FullName     = user.FullName,
            Email        = user.Email,
            Role         = user.Role,
            ClientAccess = user.ClientAccess,
            IsActive     = user.IsActive,
        };

        return View(await BuildEditVmAsync(vm));
    }

    // ── POST /Users/Edit/5 ────────────────────────────────────────────────
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit(EditUserViewModel vm)
    {
        if (!ModelState.IsValid)
        {
            ViewData["Title"] = "Edit User";
            return View(await BuildEditVmAsync(vm));
        }

        await _userService.UpdateUserAsync(
            vm.UserId, vm.FullName, vm.Role, vm.ClientAccess);

        await _userService.SetActiveAsync(vm.UserId, vm.IsActive);

        // Optional password change
        if (!string.IsNullOrWhiteSpace(vm.NewPassword))
        {
            string newHash = BCrypt.Net.BCrypt.HashPassword(vm.NewPassword, workFactor: 12);
            await _userService.ChangePasswordHashAsync(vm.UserId, newHash);

            var saved = await _userService.GetUserAsync(vm.UserId);
            if (saved is null || !BCrypt.Net.BCrypt.Verify(vm.NewPassword, saved.PasswordHash))
            {
                _logger.LogError("New password for user {Id} was not saved correctly", vm.UserId);
                TempData["Error"] = $"'{vm.FullName}' was updated, but the new password could not be saved. Try again.";
                return RedirectToAction(nameof(Index));
            }
        }

        _logger.LogInformation("User {Id} updated by {Actor}", vm.UserId, User.Identity?.Name);
        TempData["Success"] = $"'{vm.FullName}' updated successfully.";
        return RedirectToAction(nameof(Index));
    }

    // ── POST /Users/ToggleActive ──────────────────────────────────────────
    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Roles = UserRoles.Admin)]
    public async Task<IActionResult> ToggleActive(int userId, bool activate)
    {
        var user = await _userService.GetUserAsync(userId);
        if (user is null) return NotFound();

        await _userService.SetActiveAsync(userId, activate);

        string action = activate ? "activated" : "deactivated";
        _logger.LogInformation("User {Id} {Action} by {Actor}", userId, action, User.Identity?.Name);
        TempData[activate ? "Success" : "Warning"] = $"User '{user.FullName}' {action}.";
        return RedirectToAction(nameof(Index));
    }

    // ── POST /Users/Delete ────────────────────────────────────────────────
    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Roles = UserRoles.Admin)]
    public async Task<IActionResult> Delete(int userId)
    {
        var user = await _userService.GetUserAsync(userId);
        if (user is null) return NotFound();

        // a user cannot delete the account they are signed in with
        var me = User.Identity?.Name ?? "";
        if (string.Equals(me, user.Email, StringComparison.OrdinalIgnoreCase) ||
            string.Equals(me, user.FullName, StringComparison.OrdinalIgnoreCase) ||
            User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value == userId.ToString() ||
            string.Equals(User.FindFirst(System.Security.Claims.ClaimTypes.Email)?.Value, user.Email, StringComparison.OrdinalIgnoreCase))
        {
            TempData["Warning"] = "You cannot delete the account you are signed in with.";
            return RedirectToAction(nameof(Index));
        }

        try
        {
            await _userService.DeleteUserAsync(userId);
        }
        catch (Exception ex)
        {
            // normally a foreign key: the user already has history (uploads, approvals, audit entries)
            _logger.LogWarning(ex, "User {Id} could not be deleted", userId);
            TempData["Warning"] = $"'{user.FullName}' has activity history and cannot be deleted. Deactivate the user instead.";
            return RedirectToAction(nameof(Index));
        }

        _logger.LogInformation("User {Id} ({Email}) deleted by {Actor}", userId, user.Email, User.Identity?.Name);
        TempData["Warning"] = $"User '{user.FullName}' deleted.";
        return RedirectToAction(nameof(Index));
    }

    // ── Helpers ───────────────────────────────────────────────────────────
    private async Task<AddUserViewModel> BuildAddVmAsync(AddUserViewModel vm)
    {
        var clients = await _clientService.GetActiveClientsAsync();
        vm.AvailableRoles   = UserRoles.All.ToList();
        vm.AvailableClients = clients.Select(c => c.Name).ToList();
        return vm;
    }

    private async Task<EditUserViewModel> BuildEditVmAsync(EditUserViewModel vm)
    {
        var clients = await _clientService.GetActiveClientsAsync();
        vm.AvailableRoles   = UserRoles.All.ToList();
        vm.AvailableClients = clients.Select(c => c.Name).ToList();
        return vm;
    }
}
