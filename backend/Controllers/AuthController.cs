using System.Security.Cryptography;
using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SplitFlow.Api.Contracts;
using SplitFlow.Api.Data;
using SplitFlow.Api.Models;
using SplitFlow.Api.Services;

namespace SplitFlow.Api.Controllers;

[ApiController]
[Route("api/auth")]
[EnableRateLimiting("auth")]
public sealed class AuthController(SplitFlowDbContext db, TokenService tokens) : ControllerBase
{
    [Authorize, HttpGet("me")]
    public async Task<IActionResult> Me()
    {
        var id = Guid.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
        var user = await db.Users.AsNoTracking().Where(x => x.Id == id).Select(x => new { x.Id, x.Email, x.DisplayName }).SingleOrDefaultAsync();
        return user is null ? NotFound() : Ok(user);
    }

    [Authorize, HttpPut("me")]
    public async Task<IActionResult> UpdateProfile(UpdateProfileRequest request)
    {
        var id = Guid.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
        var user = await db.Users.FindAsync(id);
        if (user is null) return NotFound();
        if (string.IsNullOrWhiteSpace(request.DisplayName) || request.DisplayName.Trim().Length is < 2 or > 80)
            return BadRequest(new { message = "Името трябва да е между 2 и 80 символа." });
        user.DisplayName = request.DisplayName.Trim();
        await db.SaveChangesAsync();
        return Ok(new { user.Id, user.Email, user.DisplayName });
    }

    [Authorize, HttpPut("me/password")]
    public async Task<IActionResult> ChangePassword(ChangePasswordRequest request)
    {
        var id = Guid.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
        var user = await db.Users.FindAsync(id);
        if (user is null) return NotFound();
        if (!VerifyPassword(request.CurrentPassword, user.PasswordHash)) return BadRequest(new { message = "Текущата парола е грешна." });
        if (request.NewPassword.Length < 8) return BadRequest(new { message = "Новата парола трябва да е поне 8 символа." });
        user.PasswordHash = HashPassword(request.NewPassword);
        await db.SaveChangesAsync();
        return NoContent();
    }

    [HttpPost("register")]
    public async Task<IActionResult> Register(RegisterRequest request)
    {
        var email = request.Email.Trim().ToLowerInvariant();
        if (string.IsNullOrWhiteSpace(email) || email.Length > 256 || !email.Contains('@') || string.IsNullOrWhiteSpace(request.DisplayName) || request.DisplayName.Trim().Length is < 2 or > 80 || request.Password.Length is < 8 or > 200)
            return BadRequest(new { message = "Въведи валиден имейл, име и парола с поне 8 символа." });
        if (await db.Users.AnyAsync(x => x.Email == email)) return Conflict(new { message = "Този имейл вече е регистриран." });
        var user = new AppUser { Email = email, DisplayName = request.DisplayName.Trim(), PasswordHash = HashPassword(request.Password) };
        db.Users.Add(user);
        await db.SaveChangesAsync();
        return Ok(new { token = tokens.Create(user), user = new { user.Id, user.Email, user.DisplayName } });
    }

    [HttpPost("login")]
    public async Task<IActionResult> Login(LoginRequest request)
    {
        var email = request.Email.Trim().ToLowerInvariant();
        var user = await db.Users.SingleOrDefaultAsync(x => x.Email == email);
        if (user is null || !VerifyPassword(request.Password, user.PasswordHash)) return Unauthorized(new { message = "Невалиден имейл или парола." });
        return Ok(new { token = tokens.Create(user), user = new { user.Id, user.Email, user.DisplayName } });
    }

    private static string HashPassword(string password)
    {
        var salt = RandomNumberGenerator.GetBytes(16);
        var hash = Rfc2898DeriveBytes.Pbkdf2(password, salt, 210_000, HashAlgorithmName.SHA256, 32);
        return $"{Convert.ToBase64String(salt)}:{Convert.ToBase64String(hash)}";
    }
    private static bool VerifyPassword(string password, string saved)
    {
        try
        {
            var parts = saved.Split(':');
            var expected = Convert.FromBase64String(parts[1]);
            var actual = Rfc2898DeriveBytes.Pbkdf2(password, Convert.FromBase64String(parts[0]), 210_000, HashAlgorithmName.SHA256, expected.Length);
            return CryptographicOperations.FixedTimeEquals(actual, expected);
        }
        catch { return false; }
    }
}
