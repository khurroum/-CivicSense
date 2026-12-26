using System.Security.Claims;
using System.Text;
using CivicSense.DataAccess;
using CivicSense.Entities;
using CivicSense.Web.UI.Models;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace CivicSense.Web.UI.Controllers
{
    [Authorize]
    public class ProfileController : Controller
    {
        private const long MaxImageBytes = 5 * 1024 * 1024;

        private const string ImageFolder =
            "uploads/profile-pictures";

        private const string ImageClaim = "profile_image";

        private readonly ApplicationDbContext _db;
        private readonly IWebHostEnvironment _environment;

        public ProfileController(
            ApplicationDbContext db,
            IWebHostEnvironment environment)
        {
            _db = db;
            _environment = environment;
        }

        private int CurrentUserId
        {
            get
            {
                var raw = User.FindFirstValue(
                    ClaimTypes.NameIdentifier);

                if (!int.TryParse(raw, out int id) || id <= 0)
                    throw new UnauthorizedAccessException();

                return id;
            }
        }

        private string WebRoot =>
            _environment.WebRootPath ??
            Path.Combine(_environment.ContentRootPath, "wwwroot");

        [HttpGet]
        public async Task<IActionResult> Index()
        {
            var user = await _db.Users
                .AsNoTracking()
                .FirstOrDefaultAsync(x =>
                    x.Id == CurrentUserId && x.IsActive);

            if (user == null)
                return NotFound();

            var model = new ProfileViewModel
            {
                FullName = user.FullName,
                Email = user.Email,
                RoleName = UserRoleLookup.NameOf(user.Role),
                ProfileImagePath = user.ProfileImagePath
            };

            return View(model);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [RequestSizeLimit(6 * 1024 * 1024)]
        public async Task<IActionResult> UploadPicture(
            IFormFile? profilePicture)
        {
            if (profilePicture == null ||
                profilePicture.Length == 0)
            {
                TempData["ErrorMessage"] =
                    "Please select a profile picture.";

                return RedirectToAction(nameof(Index));
            }

            if (profilePicture.Length > MaxImageBytes)
            {
                TempData["ErrorMessage"] =
                    "Image size must not exceed 5 MB.";

                return RedirectToAction(nameof(Index));
            }

            string? contentType =
                await DetectImageTypeAsync(profilePicture);

            if (contentType == null)
            {
                TempData["ErrorMessage"] =
                    "Only valid JPEG, PNG and WebP images are allowed.";

                return RedirectToAction(nameof(Index));
            }

            string extension = contentType switch
            {
                "image/jpeg" => ".jpg",
                "image/png" => ".png",
                "image/webp" => ".webp",
                _ => throw new InvalidOperationException()
            };

            var user = await _db.Users.FirstOrDefaultAsync(
                x => x.Id == CurrentUserId && x.IsActive);

            if (user == null)
                return NotFound();

            string directory = Path.Combine(
                WebRoot,
                "uploads",
                "profile-pictures");

            Directory.CreateDirectory(directory);

            string fileName =
                Guid.NewGuid().ToString("N") + extension;

            string fullPath = Path.Combine(
                directory,
                fileName);

            string publicPath =
                "/" + ImageFolder.Replace("\\", "/") +
                "/" + fileName;

            string? oldImagePath = user.ProfileImagePath;

            try
            {
                await using (var destination = new FileStream(
                    fullPath,
                    FileMode.CreateNew,
                    FileAccess.Write,
                    FileShare.None))
                {
                    await profilePicture.CopyToAsync(destination);
                }

                user.ProfileImagePath = publicPath;

                await _db.SaveChangesAsync();

                await RefreshImageClaimAsync(publicPath);

                DeleteManagedImage(oldImagePath);

                TempData["SuccessMessage"] =
                    "Profile picture updated successfully.";

                return RedirectToAction(nameof(Index));
            }
            catch
            {
                if (System.IO.File.Exists(fullPath))
                    System.IO.File.Delete(fullPath);

                throw;
            }
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> RemovePicture()
        {
            var user = await _db.Users.FirstOrDefaultAsync(
                x => x.Id == CurrentUserId && x.IsActive);

            if (user == null)
                return NotFound();

            string? oldImagePath = user.ProfileImagePath;

            user.ProfileImagePath = null;

            await _db.SaveChangesAsync();

            await RefreshImageClaimAsync(null);

            DeleteManagedImage(oldImagePath);

            TempData["SuccessMessage"] =
                "Profile picture removed successfully.";

            return RedirectToAction(nameof(Index));
        }

        private async Task<string?> DetectImageTypeAsync(
            IFormFile file)
        {
            byte[] header = new byte[12];

            await using var stream = file.OpenReadStream();

            int total = 0;

            while (total < header.Length)
            {
                int read = await stream.ReadAsync(
                    header.AsMemory(total));

                if (read == 0)
                    break;

                total += read;
            }

            // JPEG
            if (total >= 3 &&
                header[0] == 0xFF &&
                header[1] == 0xD8 &&
                header[2] == 0xFF)
            {
                return "image/jpeg";
            }

            // PNG
            byte[] pngSignature =
            {
                0x89, 0x50, 0x4E, 0x47,
                0x0D, 0x0A, 0x1A, 0x0A
            };

            if (total >= 8)
            {
                bool isPng = true;

                for (int i = 0; i < 8; i++)
                {
                    if (header[i] != pngSignature[i])
                        isPng = false;
                }

                if (isPng)
                    return "image/png";
            }

            // WebP
            if (total >= 12 &&
                Encoding.ASCII.GetString(header, 0, 4) == "RIFF" &&
                Encoding.ASCII.GetString(header, 8, 4) == "WEBP")
            {
                return "image/webp";
            }

            return null;
        }

        private void DeleteManagedImage(string? imagePath)
        {
            if (string.IsNullOrWhiteSpace(imagePath))
                return;

            string normalized = imagePath.Replace('\\', '/');

            string prefix =
                "/" + ImageFolder.Replace("\\", "/") + "/";

            if (!normalized.StartsWith(
                prefix,
                StringComparison.OrdinalIgnoreCase))
            {
                return;
            }

            string fileName = normalized.Substring(prefix.Length);

            if (string.IsNullOrWhiteSpace(fileName) ||
                Path.GetFileName(fileName) != fileName)
            {
                return;
            }

            string physicalPath = Path.Combine(
                WebRoot,
                "uploads",
                "profile-pictures",
                fileName);

            if (System.IO.File.Exists(physicalPath))
                System.IO.File.Delete(physicalPath);
        }

        private async Task RefreshImageClaimAsync(string? imagePath)
        {
            var ticket = await HttpContext.AuthenticateAsync(
                CookieAuthenticationDefaults.AuthenticationScheme);

            var claims = User.Claims
                .Where(x => x.Type != ImageClaim)
                .ToList();

            if (!string.IsNullOrWhiteSpace(imagePath))
            {
                claims.Add(new Claim(ImageClaim, imagePath));
            }

            var identity = new ClaimsIdentity(
                claims,
                CookieAuthenticationDefaults.AuthenticationScheme,
                ClaimTypes.Name,
                ClaimTypes.Role);

            var principal = new ClaimsPrincipal(identity);

            var properties = ticket.Properties ??
                new AuthenticationProperties
                {
                    AllowRefresh = true
                };

            await HttpContext.SignInAsync(
                CookieAuthenticationDefaults.AuthenticationScheme,
                principal,
                properties);
        }
    }
}