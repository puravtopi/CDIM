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
    private readonly IPasswordResetService  _passwordReset;
    private readonly IConfiguration          _config;

    public AuthController(IUserService userService, ILogger<AuthController> logger,
                          IPasswordResetService passwordReset, IConfiguration config)
    {
        _passwordReset = passwordReset;
        _config        = config;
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

    // ── GET/POST /Auth/ForgotPassword  (sends the reset link) ─────────────────
    [HttpGet]
    public IActionResult ForgotPassword() =>
        User.Identity?.IsAuthenticated == true ? RedirectToAction("Index", "Dashboard") : View(new ForgotPasswordViewModel());

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ForgotPassword(ForgotPasswordViewModel model)
    {
        if (!ModelState.IsValid) return View(model);

        // the link points at the configured public address when there is one, otherwise at this request
        var baseUrl = _config["Email:ResetBaseUrl"];
        if (string.IsNullOrWhiteSpace(baseUrl)) baseUrl = $"{Request.Scheme}://{Request.Host}";

        await _passwordReset.RequestResetAsync(model.Email, baseUrl, HttpContext.Connection.RemoteIpAddress?.ToString());

        // same answer whether or not the address has an account
        model.Sent = true;
        return View(model);
    }

    // ── GET/POST /Auth/ResetPassword  (the link from the e-mail) ──────────────
    [HttpGet]
    public async Task<IActionResult> ResetPassword(string? token)
    {
        var info = await _passwordReset.ValidateTokenAsync(token ?? string.Empty);
        return View(new ResetPasswordViewModel { Token = token ?? string.Empty, LinkValid = info.Valid, MaskedEmail = info.MaskedEmail });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ResetPassword(ResetPasswordViewModel model)
    {
        var info = await _passwordReset.ValidateTokenAsync(model.Token);
        model.LinkValid   = info.Valid;
        model.MaskedEmail = info.MaskedEmail;
        if (!info.Valid) return View(model);
        if (!ModelState.IsValid) return View(model);

        var result = await _passwordReset.ResetPasswordAsync(model.Token, model.Password);
        if (!result.Success)
        {
            ModelState.AddModelError(string.Empty, result.Message);
            return View(model);
        }

        TempData["Success"] = result.Message;
        return RedirectToAction("Login");
    }

    // ── GET /Auth/AccessDenied ────────────────────────────────────────────────
    [HttpGet]
    public IActionResult AccessDenied() => View();
}
