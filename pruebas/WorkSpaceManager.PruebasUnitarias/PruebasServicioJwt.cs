using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.IdentityModel.Tokens;
using WorkSpaceManager.IdentityService.Services;
using WorkSpaceManager.Shared.Models;
using Xunit;

namespace WorkSpaceManager.PruebasUnitarias;

public class PruebasServicioJwt
{
    private const string Clave = "clave-de-prueba-con-mas-de-32-caracteres-1234567890";
    private const string Emisor = "WorkSpaceManager";
    private const string Audiencia = "WorkSpaceManager-API";

    private static IConfiguration CrearConfiguracion(int minutosExpiracion = 60) =>
        new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["JWT:Secret"] = Clave,
                ["JWT:Issuer"] = Emisor,
                ["JWT:Audience"] = Audiencia,
                ["JWT:AccessTokenExpirationMinutes"] = minutosExpiracion.ToString(),
            })
            .Build();

    private static JwtService CrearServicio(IConfiguration configuracion) =>
        new(configuracion, null!, NullLogger<JwtService>.Instance);

    private static User CrearUsuario() => new()
    {
        Id = Guid.NewGuid(),
        TenantId = Guid.NewGuid(),
        Email = "ana.perez@example.com",
        FirstName = "Ana",
        LastName = "Perez",
        EmployeeId = "EMP-001",
    };

    private static ClaimsPrincipal Validar(string token)
    {
        var parametros = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidIssuer = Emisor,
            ValidateAudience = true,
            ValidAudience = Audiencia,
            ValidateIssuerSigningKey = true,
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(Clave)),
            ValidateLifetime = true,
            ClockSkew = TimeSpan.Zero,
        };

        return new JwtSecurityTokenHandler().ValidateToken(token, parametros, out _);
    }

    [Fact]
    public async Task GenerarTokenAcceso_firma_un_jwt_valido_con_los_claims_del_usuario()
    {
        var usuario = CrearUsuario();
        var servicio = CrearServicio(CrearConfiguracion());

        var token = await servicio.GenerateAccessTokenAsync(usuario, new List<string> { "admin", "manager" });

        var principal = Validar(token);
        var identidad = (ClaimsIdentity)principal.Identity!;

        Assert.Equal(usuario.Id.ToString(), identidad.FindFirst(ClaimTypes.NameIdentifier)?.Value);
        Assert.Equal("ana.perez@example.com", identidad.FindFirst(ClaimTypes.Email)?.Value);
        Assert.Equal(usuario.TenantId.ToString(), identidad.FindFirst("tenant_id")?.Value);
        Assert.Equal("EMP-001", identidad.FindFirst("employee_id")?.Value);
        Assert.Equal("Ana Perez", identidad.FindFirst(ClaimTypes.Name)?.Value);
        Assert.False(string.IsNullOrWhiteSpace(identidad.FindFirst(JwtRegisteredClaimNames.Jti)?.Value));

        var roles = identidad.FindAll(ClaimTypes.Role).Select(c => c.Value).ToList();
        Assert.Contains("admin", roles);
        Assert.Contains("manager", roles);
    }

    [Fact]
    public async Task GenerarTokenAcceso_respeta_el_tiempo_de_expiracion_configurado()
    {
        var servicio = CrearServicio(CrearConfiguracion(minutosExpiracion: 15));

        var token = await servicio.GenerateAccessTokenAsync(CrearUsuario(), new List<string>());

        var jwt = new JwtSecurityTokenHandler().ReadJwtToken(token);
        var minutosHastaExpirar = (jwt.ValidTo - DateTime.UtcNow).TotalMinutes;
        Assert.InRange(minutosHastaExpirar, 14.5, 15.1);
    }

    [Fact]
    public async Task GenerarTokenAcceso_sin_secreto_lanza_InvalidOperationException()
    {
        var servicio = CrearServicio(new ConfigurationBuilder().Build());

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => servicio.GenerateAccessTokenAsync(CrearUsuario(), new List<string>()));
    }

    [Fact]
    public async Task GenerarTokenRefresco_genera_tokens_aleatorios_de_64_bytes_en_base64()
    {
        var servicio = CrearServicio(CrearConfiguracion());

        var primero = await servicio.GenerateRefreshTokenAsync();
        var segundo = await servicio.GenerateRefreshTokenAsync();

        Assert.False(string.IsNullOrWhiteSpace(primero));
        Assert.NotEqual(primero, segundo);
        Assert.Equal(64, Convert.FromBase64String(primero).Length);
        Assert.Equal(64, Convert.FromBase64String(segundo).Length);
    }
}
