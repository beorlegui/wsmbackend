using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using WorkSpaceManager.BookingService.Data;

namespace WorkSpaceManager.PruebasIntegracion;

public class FabricaApiReservas : WebApplicationFactory<Program>
{
    private readonly string _nombreBaseDatos = $"reservas-pruebas-{Guid.NewGuid()}";

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");

        builder.ConfigureServices(services =>
        {
            services.RemoveAll<DbContextOptions<BookingDbContext>>();
            services.RemoveAll<BookingDbContext>();
            services.AddDbContext<BookingDbContext>(options =>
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
