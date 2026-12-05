using System.Globalization;
using System.Security.Claims;
using FarmManagement.Models;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Npgsql;

namespace FarmManagement.Controllers;

public class AccountController(NpgsqlDataSource database, IPasswordHasher<string> hasher) : Controller
{
    [AllowAnonymous]
    [HttpGet]
    [ResponseCache(Location = ResponseCacheLocation.None, NoStore = true)]
    public IActionResult Login(string? returnUrl)
    {
        if (User.Identity?.IsAuthenticated == true)
        {
            return RedirectAfterLogin(returnUrl);
        }

        return View(new LoginForm { ReturnUrl = returnUrl });
    }

    [AllowAnonymous]
    [HttpPost]
    [EnableRateLimiting("login")]
    [ResponseCache(Location = ResponseCacheLocation.None, NoStore = true)]
    public async Task<IActionResult> Login(LoginForm form, CancellationToken cancellationToken)
    {
        if (!ModelState.IsValid)
        {
            return View(form);
        }

        var username = form.Username.Trim().ToLowerInvariant();
        await using var command = database.CreateCommand(
            "SELECT id, password_hash FROM farm_users WHERE username = @username;");
        command.Parameters.AddWithValue("username", username);

        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        if (!await reader.ReadAsync(cancellationToken) ||
            hasher.VerifyHashedPassword(username, reader.GetString(1), form.Password) == PasswordVerificationResult.Failed)
        {
            ModelState.AddModelError(string.Empty, "Невірне ім’я користувача або пароль.");
            return View(form);
        }

        var scheme = CookieAuthenticationDefaults.AuthenticationScheme;
        var identity = new ClaimsIdentity(
        [
            new Claim(ClaimTypes.NameIdentifier, reader.GetInt32(0).ToString(CultureInfo.InvariantCulture)),
            new Claim(ClaimTypes.Name, username)
        ], scheme);

        await HttpContext.SignInAsync(scheme, new ClaimsPrincipal(identity));
        return RedirectAfterLogin(form.ReturnUrl);
    }

    [HttpPost]
    public async Task<IActionResult> Logout()
    {
        await HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
        return RedirectToAction(nameof(Login));
    }

    private IActionResult RedirectAfterLogin(string? returnUrl)
    {
        if (Url.IsLocalUrl(returnUrl))
        {
            return LocalRedirect(returnUrl!);
        }

        return RedirectToAction(nameof(HomeController.Index), "Home");
    }
}
