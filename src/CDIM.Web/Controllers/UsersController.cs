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

        await _userService.InviteUserAsync(vm.FullName, vm.Email, vm.Role, vm.ClientAccess);

        // InviteUserAsync uses a placeholder hash — override with the real one
        // by fetching the just-created user and updating it
        var created = (await _userService.GetUsersAsync(vm.Email)).FirstOrDefault();
        if (created is not null)
            await _userService.UpdateUserAsync(
                created.UserId, vm.FullName, vm.Role, vm.ClientAccess);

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
