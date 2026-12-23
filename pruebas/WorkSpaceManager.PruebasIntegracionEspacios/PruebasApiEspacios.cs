using System.Net;
using System.Net.Http.Json;
using WorkSpaceManager.PruebasIntegracion;
using WorkSpaceManager.Shared.Common;
using WorkSpaceManager.Shared.DTOs;
using Xunit;

namespace WorkSpaceManager.PruebasIntegracionEspacios;

public class PruebasApiEspacios : IClassFixture<FabricaApiEspacios>
{
    private readonly FabricaApiEspacios _fabrica;

    public PruebasApiEspacios(FabricaApiEspacios fabrica) => _fabrica = fabrica;

    private HttpClient CrearCliente(Guid organizacion, string? roles = null)
    {
        var cliente = _fabrica.CreateClient();
        cliente.DefaultRequestHeaders.Add(ManejadorAutenticacionPrueba.CabeceraUsuario, Guid.NewGuid().ToString());
        cliente.DefaultRequestHeaders.Add(ManejadorAutenticacionPrueba.CabeceraOrganizacion, organizacion.ToString());
        if (roles is not null)
        {
            cliente.DefaultRequestHeaders.Add(ManejadorAutenticacionPrueba.CabeceraRoles, roles);
        }
        return cliente;
    }

    private static async Task<T> Leer<T>(HttpResponseMessage respuesta)
    {
        var cuerpo = await respuesta.Content.ReadFromJsonAsync<ApiResponse<T>>();
        Assert.NotNull(cuerpo);
        Assert.NotNull(cuerpo!.Data);
        return cuerpo.Data!;
    }

    private static async Task<BuildingResponse> CrearEdificio(HttpClient cliente)
    {
        var respuesta = await cliente.PostAsJsonAsync("/api/buildings",
            new CreateBuildingRequest { Name = "Sede central", TotalFloors = 2 });
        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
        return await Leer<BuildingResponse>(respuesta);
    }

    private static Task<HttpResponseMessage> CrearPlanta(HttpClient cliente, Guid edificio) =>
        cliente.PostAsJsonAsync("/api/floors",
            new CreateFloorRequest { BuildingId = edificio, Name = "Planta 1", FloorNumber = 1 });

    [Fact]
    public async Task La_ruta_de_salud_responde_Healthy()
    {
        var respuesta = await _fabrica.CreateClient().GetAsync("/health");

        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
        Assert.Equal("Healthy", await respuesta.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Sin_autenticacion_devuelve_401()
    {
        var respuesta = await _fabrica.CreateClient().GetAsync("/api/buildings");

        Assert.Equal(HttpStatusCode.Unauthorized, respuesta.StatusCode);
    }

    [Fact]
    public async Task Un_usuario_sin_rol_no_puede_crear_edificios()
    {
        using var cliente = CrearCliente(Guid.NewGuid(), "user");

        var respuesta = await cliente.PostAsJsonAsync("/api/buildings",
            new CreateBuildingRequest { Name = "Sede central" });

        Assert.Equal(HttpStatusCode.Forbidden, respuesta.StatusCode);
    }

    [Fact]
    public async Task No_se_crea_un_edificio_sin_nombre()
    {
        using var cliente = CrearCliente(Guid.NewGuid(), "admin");

        var respuesta = await cliente.PostAsJsonAsync("/api/buildings",
            new CreateBuildingRequest { Name = "" });

        Assert.Equal(HttpStatusCode.BadRequest, respuesta.StatusCode);
    }

    [Fact]
    public async Task El_edificio_creado_aparece_en_la_lista()
    {
        using var cliente = CrearCliente(Guid.NewGuid(), "admin");
        var edificio = await CrearEdificio(cliente);

        var lista = await Leer<PagedResponse<BuildingResponse>>(await cliente.GetAsync("/api/buildings"));

        Assert.Equal(1, lista.TotalCount);
        Assert.Equal(edificio.Id, Assert.Single(lista.Items).Id);
    }

    [Fact]
    public async Task Una_organizacion_no_ve_los_edificios_de_otra()
    {
        using var propietaria = CrearCliente(Guid.NewGuid(), "admin");
        var edificio = await CrearEdificio(propietaria);
        using var otra = CrearCliente(Guid.NewGuid(), "admin");

        var detalle = await otra.GetAsync($"/api/buildings/{edificio.Id}");
        var lista = await Leer<PagedResponse<BuildingResponse>>(await otra.GetAsync("/api/buildings"));

        Assert.Equal(HttpStatusCode.NotFound, detalle.StatusCode);
        Assert.Empty(lista.Items);
    }

    [Fact]
    public async Task La_planta_creada_cuenta_en_su_edificio()
    {
        using var cliente = CrearCliente(Guid.NewGuid(), "admin");
        var edificio = await CrearEdificio(cliente);

        var respuesta = await CrearPlanta(cliente, edificio.Id);

        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
        var planta = await Leer<FloorResponse>(respuesta);
        Assert.Equal("Sede central", planta.BuildingName);
        var detalle = await Leer<BuildingResponse>(await cliente.GetAsync($"/api/buildings/{edificio.Id}"));
        Assert.Equal(1, detalle.FloorsCount);
    }

    [Fact]
    public async Task No_se_crea_una_planta_en_un_edificio_inexistente()
    {
        using var cliente = CrearCliente(Guid.NewGuid(), "admin");

        var respuesta = await CrearPlanta(cliente, Guid.NewGuid());

        Assert.Equal(HttpStatusCode.BadRequest, respuesta.StatusCode);
    }

    [Fact]
    public async Task No_se_borra_un_edificio_con_plantas()
    {
        using var cliente = CrearCliente(Guid.NewGuid(), "admin");
        var edificio = await CrearEdificio(cliente);
        await CrearPlanta(cliente, edificio.Id);

        var respuesta = await cliente.DeleteAsync($"/api/buildings/{edificio.Id}");

        Assert.Equal(HttpStatusCode.BadRequest, respuesta.StatusCode);
    }

    [Fact]
    public async Task Un_edificio_borrado_deja_de_encontrarse()
    {
        using var cliente = CrearCliente(Guid.NewGuid(), "admin");
        var edificio = await CrearEdificio(cliente);

        var borrado = await cliente.DeleteAsync($"/api/buildings/{edificio.Id}");
        var detalle = await cliente.GetAsync($"/api/buildings/{edificio.Id}");

        Assert.Equal(HttpStatusCode.OK, borrado.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, detalle.StatusCode);
    }

    [Fact]
    public async Task El_responsable_de_instalaciones_crea_pero_no_borra()
    {
        using var cliente = CrearCliente(Guid.NewGuid(), "facility_manager");
        var edificio = await CrearEdificio(cliente);

        var respuesta = await cliente.DeleteAsync($"/api/buildings/{edificio.Id}");

        Assert.Equal(HttpStatusCode.Forbidden, respuesta.StatusCode);
    }
}
