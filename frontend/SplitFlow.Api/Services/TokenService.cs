using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using Microsoft.IdentityModel.Tokens;
using SplitFlow.Api.Models;

namespace SplitFlow.Api.Services;

public sealed class TokenService(IConfiguration configuration)
{
    public sealed record GroupInvitation(Guid GroupId, string? InvitedEmail);

    public string Create(AppUser user)
    {
        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(configuration["Jwt:Key"]!));
        var credentials = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);
        var claims = new[] { new Claim(ClaimTypes.NameIdentifier, user.Id.ToString()), new Claim(ClaimTypes.Email, user.Email), new Claim(ClaimTypes.Name, user.DisplayName) };
        var token = new JwtSecurityToken(configuration["Jwt:Issuer"], configuration["Jwt:Audience"], claims,
            expires: DateTime.UtcNow.AddHours(4), signingCredentials: credentials);
        return new JwtSecurityTokenHandler().WriteToken(token);
    }

    public (string token, DateTime expiresAtUtc) CreateGroupInvitation(Guid groupId, Guid inviterId, string? invitedEmail)
    {
        var expires = DateTime.UtcNow.AddDays(7);
        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(configuration["Jwt:Key"]!));
        var credentials = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);
        var claims = new List<Claim>
        {
            new("invitation_type", "group"),
            new("group_id", groupId.ToString()),
            new(ClaimTypes.NameIdentifier, inviterId.ToString())
        };
        if (!string.IsNullOrWhiteSpace(invitedEmail)) claims.Add(new Claim("invited_email", invitedEmail));
        var token = new JwtSecurityToken(configuration["Jwt:Issuer"], configuration["Jwt:Audience"], claims,
            expires: expires, signingCredentials: credentials);
        return (new JwtSecurityTokenHandler().WriteToken(token), expires);
    }

    public GroupInvitation? ValidateGroupInvitation(string value)
    {
        try
        {
            var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(configuration["Jwt:Key"]!));
            var principal = new JwtSecurityTokenHandler().ValidateToken(value, new TokenValidationParameters
            {
                ValidateIssuer = true, ValidIssuer = configuration["Jwt:Issuer"],
                ValidateAudience = true, ValidAudience = configuration["Jwt:Audience"],
                ValidateIssuerSigningKey = true, IssuerSigningKey = key,
                ValidateLifetime = true, ClockSkew = TimeSpan.FromSeconds(30)
            }, out _);
            if (principal.FindFirst("invitation_type")?.Value != "group" ||
                !Guid.TryParse(principal.FindFirst("group_id")?.Value, out var groupId)) return null;
            return new GroupInvitation(groupId, principal.FindFirst("invited_email")?.Value);
        }
        catch { return null; }
    }
}
