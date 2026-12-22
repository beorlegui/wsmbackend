using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.IdentityModel.Tokens;
using WorkSpaceManager.IdentityService.Services;
using WorkSpaceManager.Shared.Models;
using Xunit;

namespace WorkSpaceManager.UnitTests;

public class JwtServiceTests
{
    private const string Secret = "clave-de-prueba-con-mas-de-32-caracteres-1234567890";
    private const string Issuer = "WorkSpaceManager";
    private const string Audience = "WorkSpaceManager-API";

    private static IConfiguration BuildConfiguration(int expirationMinutes = 60) =>
        new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["JWT:Secret"] = Secret,
                ["JWT:Issuer"] = Issuer,
                ["JWT:Audience"] = Audience,
                ["JWT:AccessTokenExpirationMinutes"] = expirationMinutes.ToString(),
            })
            .Build();

    // GenerateAccessTokenAsync no usa el DbContext, se puede pasar null en el test unitario.
    private static JwtService CreateService(IConfiguration configuration) =>
        new(configuration, null!, NullLogger<JwtService>.Instance);

    private static User CreateUser() => new()
    {
        Id = Guid.NewGuid(),
        TenantId = Guid.NewGuid(),
        Email = "ana.perez@example.com",
        FirstName = "Ana",
        LastName = "Perez",
        EmployeeId = "EMP-001",
    };

    private static ClaimsPrincipal Validate(string token, int expirationMinutes = 60)
    {
        var parameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidIssuer = Issuer,
            ValidateAudience = true,
            ValidAudience = Audience,
            ValidateIssuerSigningKey = true,
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(Secret)),
            ValidateLifetime = true,
            ClockSkew = TimeSpan.Zero,
        };

        return new JwtSecurityTokenHandler().ValidateToken(token, parameters, out _);
    }

    [Fact]
    public async Task GenerateAccessTokenAsync_firma_un_jwt_valido_con_los_claims_del_usuario()
    {
        var user = CreateUser();
        var service = CreateService(BuildConfiguration());

        var token = await service.GenerateAccessTokenAsync(user, new List<string> { "admin", "manager" });

        var principal = Validate(token);
        var identity = (ClaimsIdentity)principal.Identity!;

        Assert.Equal(user.Id.ToString(), identity.FindFirst(ClaimTypes.NameIdentifier)?.Value);
        Assert.Equal("ana.perez@example.com", identity.FindFirst(ClaimTypes.Email)?.Value);
        Assert.Equal(user.TenantId.ToString(), identity.FindFirst("tenant_id")?.Value);
        Assert.Equal("EMP-001", identity.FindFirst("employee_id")?.Value);
        Assert.Equal("Ana Perez", identity.FindFirst(ClaimTypes.Name)?.Value);
        Assert.False(string.IsNullOrWhiteSpace(identity.FindFirst(JwtRegisteredClaimNames.Jti)?.Value));

        var roles = identity.FindAll(ClaimTypes.Role).Select(c => c.Value).ToList();
        Assert.Contains("admin", roles);
        Assert.Contains("manager", roles);
    }

    [Fact]
    public async Task GenerateAccessTokenAsync_respeta_tiempo_de_expiracion_configurado()
    {
        var service = CreateService(BuildConfiguration(expirationMinutes: 15));

        var token = await service.GenerateAccessTokenAsync(CreateUser(), new List<string>());

        var jwt = new JwtSecurityTokenHandler().ReadJwtToken(token);
        var minutosHastaExpirar = (jwt.ValidTo - DateTime.UtcNow).TotalMinutes;
        Assert.InRange(minutosHastaExpirar, 14.5, 15.1);
    }

    [Fact]
    public async Task GenerateAccessTokenAsync_sin_secret_lanza_InvalidOperationException()
    {
        var service = CreateService(new ConfigurationBuilder().Build());

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => service.GenerateAccessTokenAsync(CreateUser(), new List<string>()));
    }

    [Fact]
    public async Task GenerateRefreshTokenAsync_genera_tokens_aleatorios_de_64_bytes_en_base64()
    {
        var service = CreateService(BuildConfiguration());

        var first = await service.GenerateRefreshTokenAsync();
        var second = await service.GenerateRefreshTokenAsync();

        Assert.False(string.IsNullOrWhiteSpace(first));
        Assert.NotEqual(first, second);
        Assert.Equal(64, Convert.FromBase64String(first).Length);
        Assert.Equal(64, Convert.FromBase64String(second).Length);
    }
}
