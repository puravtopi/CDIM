using CDIM.Core.Interfaces.Services;
using CDIM.Web.Models.ViewModels;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Mvc;
using System.Security.Claims;

namespace CDIM.Web.Controllers;

public class AuthController : Controller
{
    private readonly IUserService            _userService;
    private readonly ILogger<AuthController> _logger;

    public AuthController(IUserService userService, ILogger<AuthController> logger)
    {
        _userService = userService;
        _logger      = logger;
    }

    // ── GET /Auth/Login ───────────────────────────────────────────────────────
    [HttpGet]
    public IActionResult Login(string? returnUrl = null)
    {
        //string hash = BCrypt.Net.BCrypt.HashPassword("Admin@123", workFactor: 12);
        if (User.Identity?.IsAuthenticated == true)
            return RedirectToAction("Index", "Dashboard");

        return View(new LoginViewModel { ReturnUrl = returnUrl });
    }

    // ── POST /Auth/Login ──────────────────────────────────────────────────────
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Login(LoginViewModel model)
    {
        if (!ModelState.IsValid)
            return View(model);

        // model.Username accepts an e-mail address
        var user = await _userService.AuthenticateAsync(model.Username, model.Password);

        if (user is null)
        {
            _logger.LogWarning("Failed login attempt for {Username}", model.Username);
            ModelState.AddModelError(string.Empty, "Invalid email or password.");
            return View(model);
        }

        // Build claims principal from the authenticated User entity
        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, user.UserId.ToString()),
            new(ClaimTypes.Name,           user.FullName),
            new(ClaimTypes.Email,          user.Email),
            new(ClaimTypes.Role,           user.Role),
            // Custom claims used by the layout / views
            new("ClientAccess",            user.ClientAccess),
            new("Initials",                user.Initials),
        };

        var identity  = new ClaimsIdentity(claims, CookieAuthenticationDefaults.AuthenticationScheme);
        var principal = new ClaimsPrincipal(identity);

        var props = new AuthenticationProperties
        {
            IsPersistent = model.RememberMe,
            ExpiresUtc   = model.RememberMe
                ? DateTimeOffset.UtcNow.AddDays(30)
                : DateTimeOffset.UtcNow.AddHours(8)
        };

        await HttpContext.SignInAsync(
            CookieAuthenticationDefaults.AuthenticationScheme, principal, props);

        _logger.LogInformation("User {Email} (Role={Role}) signed in.", user.Email, user.Role);

        if (!string.IsNullOrEmpty(model.ReturnUrl) && Url.IsLocalUrl(model.ReturnUrl))
            return Redirect(model.ReturnUrl);

        return RedirectToAction("Index", "Dashboard");
    }

    // ── POST /Auth/Logout ─────────────────────────────────────────────────────
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Logout()
    {
        _logger.LogInformation("User {Name} signed out.", User.Identity?.Name);
        await HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
        return RedirectToAction("Login");
    }

    // ── GET /Auth/Logout (sidebar link) ──────────────────────────────────────
    [HttpGet]
    public async Task<IActionResult> LogoutGet()
    {
        await HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
        return RedirectToAction("Login");
    }

    // ── GET /Auth/AccessDenied ────────────────────────────────────────────────
    [HttpGet]
    public IActionResult AccessDenied() => View();
}
