
using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using CivicSense.Entities;
using CivicSense.Facade.DTOs;
using CivicSense.Facade.Interface;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CivicSense.Web.UI.Controllers
{
    public class AccountController : Controller
    {
        private readonly IAccountService _accountService;

        public AccountController(
            IAccountService accountService)
        {
            _accountService = accountService;
        }

        // ==========================================
        // REGISTER - GET
        // ==========================================

        [HttpGet]
        [AllowAnonymous]
        public IActionResult Register()
        {
            if (User.Identity?.IsAuthenticated == true)
            {
                return RedirectToAction(
                    "Index", "Dashboard");
            }

            return View(new RegisterDto());
        }

        // ==========================================
        // REGISTER - POST
        // ==========================================

        [HttpPost]
        [AllowAnonymous]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Register(
            RegisterDto model)
        {
            if (!ModelState.IsValid)
            {
                return View(model);
            }

            try
            {
                await _accountService.RegisterAsync(model);

                TempData["SuccessMessage"] =
                    "Registration successful. Please log in.";

                return RedirectToAction(nameof(Login));
            }
            catch (ValidationException ex)
            {
                ModelState.AddModelError(
                    string.Empty,
                    ex.Message);

                return View(model);
            }
        }

        // ==========================================
        // LOGIN - GET
        // ==========================================

        [HttpGet]
        [AllowAnonymous]
        public IActionResult Login(string? returnUrl = null)
        {
            if (User.Identity?.IsAuthenticated == true)
            {
                return RedirectToAction(
                    "Index", "Dashboard");
            }

            ViewData["ReturnUrl"] = returnUrl;

            return View(new LoginDto());
        }

        // ==========================================
        // LOGIN - POST
        // ==========================================

        [HttpPost]
        [AllowAnonymous]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Login(
            LoginDto model,
            string? returnUrl = null)
        {
            ViewData["ReturnUrl"] = returnUrl;

            if (!ModelState.IsValid)
            {
                return View(model);
            }

            var user = await _accountService.LoginAsync(model);

            if (user == null)
            {
                ModelState.AddModelError(
                    string.Empty,
                    "Invalid email or password.");

                return View(model);
            }

            // ======================================
            // CREATE AUTHENTICATION CLAIMS
            // ======================================

            var claims = new List<Claim>
            {
                new Claim(
                    ClaimTypes.NameIdentifier,
                    user.Id.ToString()),

                new Claim(
                    ClaimTypes.Name,
                    user.FullName),

                new Claim(
                    ClaimTypes.Email,
                    user.Email),

                new Claim(
                    "profile_image",
                    user.ProfileImagePath ?? string.Empty),

                new Claim(
                    ClaimTypes.Role,
                    user.RoleName)
            };

            var identity = new ClaimsIdentity(
                claims,
                CookieAuthenticationDefaults
                    .AuthenticationScheme);

            var principal = new ClaimsPrincipal(identity);

            var authProperties = new AuthenticationProperties
            {
                IsPersistent = model.RememberMe,
                AllowRefresh = true
            };

            // ======================================
            // SIGN IN USER
            // ======================================

            await HttpContext.SignInAsync(
                CookieAuthenticationDefaults
                    .AuthenticationScheme,
                principal,
                authProperties);

            // ======================================
            // ROLE-BASED REDIRECT
            // ======================================

            // Resident always opens the dedicated
            // Resident Dashboard after logging in.
            if (user.Role == UserRoleLookup.Resident)
            {
                return RedirectToAction(
                    "Resident",
                    "Dashboard");
            }

            // For Admin and Staff, preserve legitimate
            // protected-page return URLs, but never
            // redirect back to the public landing page.
            bool hasValidReturnUrl =
                !string.IsNullOrWhiteSpace(returnUrl) &&
                Url.IsLocalUrl(returnUrl) &&
                returnUrl != "/" &&
                !returnUrl.Equals(
                    "/Home/Index",
                    StringComparison.OrdinalIgnoreCase);

            if (hasValidReturnUrl)
            {
                return LocalRedirect(returnUrl!);
            }

            // Admin and Staff use the existing
            // Dashboard/Index route.
            return RedirectToAction(
                "Index",
                "Dashboard");
        }

        // ==========================================
        // LOGOUT
        // ==========================================

        [HttpPost]
        [Authorize]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Logout()
        {
            await HttpContext.SignOutAsync(
                CookieAuthenticationDefaults
                    .AuthenticationScheme);

            return RedirectToAction(nameof(Login));
        }

        // ==========================================
        // ACCESS DENIED
        // ==========================================

        [HttpGet]
        [AllowAnonymous]
        public IActionResult AccessDenied()
        {
            return Content(
                "Access denied. You do not have " +
                "permission to view this page.");
        }
    }
}
