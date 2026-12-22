using System.Security.Claims;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace WorkSpaceManager.PruebasIntegracion;

public class ManejadorAutenticacionPrueba : AuthenticationHandler<AuthenticationSchemeOptions>
{
    public const string NombreEsquema = "Prueba";
    public const string CabeceraUsuario = "X-Usuario-Prueba";
    public const string CabeceraOrganizacion = "X-Organizacion-Prueba";
    public const string CabeceraRoles = "X-Roles-Prueba";

    public ManejadorAutenticacionPrueba(
        IOptionsMonitor<AuthenticationSchemeOptions> options,
        ILoggerFactory logger,
        UrlEncoder encoder)
        : base(options, logger, encoder)
    {
    }

    protected override Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        if (!Request.Headers.TryGetValue(CabeceraUsuario, out var valoresUsuario)
            || !Guid.TryParse(valoresUsuario.ToString(), out var usuarioId))
        {
            return Task.FromResult(AuthenticateResult.NoResult());
        }

        var textoOrganizacion = Request.Headers[CabeceraOrganizacion].ToString();
        if (!Guid.TryParse(textoOrganizacion, out var organizacionId))
        {
            return Task.FromResult(AuthenticateResult.Fail("Cabecera de organizacion invalida"));
        }

        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, usuarioId.ToString()),
            new("sub", usuarioId.ToString()),
            new("tenant_id", organizacionId.ToString()),
        };

        var roles = Request.Headers[CabeceraRoles].ToString();
        foreach (var rol in roles.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            claims.Add(new Claim(ClaimTypes.Role, rol));
        }

        var identidad = new ClaimsIdentity(claims, NombreEsquema);
        var principal = new ClaimsPrincipal(identidad);
        var ticket = new AuthenticationTicket(principal, NombreEsquema);
        return Task.FromResult(AuthenticateResult.Success(ticket));
    }
}
