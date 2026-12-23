using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using WorkSpaceManager.PruebasIntegracion;
using WorkSpaceManager.SpaceManagementService.Controllers;
using WorkSpaceManager.SpaceManagementService.Data;

namespace WorkSpaceManager.PruebasIntegracionEspacios;

public class FabricaApiEspacios : WebApplicationFactory<BuildingsController>
{
    private readonly string _nombreBaseDatos = $"espacios-pruebas-{Guid.NewGuid()}";

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");

        builder.ConfigureServices(services =>
        {
            services.RemoveAll<DbContextOptions<SpaceDbContext>>();
            services.RemoveAll<SpaceDbContext>();
            services.AddDbContext<SpaceDbContext>(options =>
                options.UseInMemoryDatabase(_nombreBaseDatos));

            services.AddAuthentication(options =>
            {
                options.DefaultAuthenticateScheme = ManejadorAutenticacionPrueba.NombreEsquema;
                options.DefaultChallengeScheme = ManejadorAutenticacionPrueba.NombreEsquema;
                options.DefaultScheme = ManejadorAutenticacionPrueba.NombreEsquema;
            }).AddScheme<AuthenticationSchemeOptions, ManejadorAutenticacionPrueba>(
                ManejadorAutenticacionPrueba.NombreEsquema, _ => { });
        });
    }
}
