using System.Net;
using System.Net.Http.Json;
using WorkSpaceManager.PruebasIntegracion;
using WorkSpaceManager.Shared.Common;
using WorkSpaceManager.Shared.DTOs;
using Xunit;

namespace WorkSpaceManager.PruebasIntegracionEspacios;

public class PruebasMesasYSalas : IClassFixture<FabricaApiEspacios>
{
    private readonly FabricaApiEspacios _fabrica;
    private readonly HttpClient _cliente;

    public PruebasMesasYSalas(FabricaApiEspacios fabrica)
    {
        _fabrica = fabrica;
        _cliente = CrearCliente(Guid.NewGuid());
    }

    private HttpClient CrearCliente(Guid organizacion)
    {
        var cliente = _fabrica.CreateClient();
        cliente.DefaultRequestHeaders.Add(ManejadorAutenticacionPrueba.CabeceraUsuario, Guid.NewGuid().ToString());
        cliente.DefaultRequestHeaders.Add(ManejadorAutenticacionPrueba.CabeceraOrganizacion, organizacion.ToString());
        cliente.DefaultRequestHeaders.Add(ManejadorAutenticacionPrueba.CabeceraRoles, "admin");
        return cliente;
    }

    private static async Task<T> Leer<T>(HttpResponseMessage respuesta)
    {
        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
        return (await respuesta.Content.ReadFromJsonAsync<ApiResponse<T>>())!.Data!;
    }

    private async Task<Guid> CrearPlanta()
    {
        var edificio = await Leer<BuildingResponse>(await _cliente.PostAsJsonAsync("/api/buildings",
            new CreateBuildingRequest { Name = "Sede central" }));
        var planta = await Leer<FloorResponse>(await _cliente.PostAsJsonAsync("/api/floors",
            new CreateFloorRequest { BuildingId = edificio.Id, Name = "Planta 1", FloorNumber = 1 }));
        return planta.Id;
    }

    private Task<HttpResponseMessage> CrearMesa(Guid planta, string numero, bool monitor = false) =>
        _cliente.PostAsJsonAsync("/api/desks",
            new CreateDeskRequest { FloorId = planta, DeskNumber = numero, HasMonitor = monitor });

    private Task<HttpResponseMessage> CrearSala(Guid planta, string numero, int capacidad = 4) =>
        _cliente.PostAsJsonAsync("/api/meetingrooms",
            new CreateMeetingRoomRequest { FloorId = planta, Name = $"Sala {numero}", RoomNumber = numero, Capacity = capacidad });

    [Fact]
    public async Task La_mesa_creada_suma_en_su_planta_y_al_borrarla_resta()
    {
        var planta = await CrearPlanta();

        var mesa = await Leer<DeskResponse>(await CrearMesa(planta, "M1"));
        var conMesa = await Leer<FloorResponse>(await _cliente.GetAsync($"/api/floors/{planta}"));
        await Leer<bool>(await _cliente.DeleteAsync($"/api/desks/{mesa.Id}"));
        var sinMesa = await Leer<FloorResponse>(await _cliente.GetAsync($"/api/floors/{planta}"));

        Assert.True(mesa.IsAvailable);
        Assert.Equal("Sede central", mesa.BuildingName);
        Assert.Equal(1, conMesa.TotalDesks);
        Assert.Equal(0, sinMesa.TotalDesks);
        Assert.Equal(HttpStatusCode.NotFound, (await _cliente.GetAsync($"/api/desks/{mesa.Id}")).StatusCode);
    }

    [Fact]
    public async Task No_se_repite_el_numero_de_mesa_en_una_planta()
    {
        var planta = await CrearPlanta();
        await CrearMesa(planta, "M1");
        var otra = await Leer<DeskResponse>(await CrearMesa(planta, "M2"));

        var repetida = await CrearMesa(planta, "M1");
        var renombrada = await _cliente.PutAsJsonAsync($"/api/desks/{otra.Id}", new UpdateDeskRequest { DeskNumber = "M1" });

        Assert.Equal(HttpStatusCode.BadRequest, repetida.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, renombrada.StatusCode);
    }

    [Fact]
    public async Task La_busqueda_de_mesas_aplica_los_filtros()
    {
        var planta = await CrearPlanta();
        await CrearMesa(planta, "M1");
        var conMonitor = await Leer<DeskResponse>(await CrearMesa(planta, "M2", true));

        var pagina = await Leer<PagedResponse<DeskResponse>>(await _cliente.PostAsJsonAsync("/api/desks/search",
            new DeskSearchRequest { FloorId = planta, HasMonitor = true, IsAvailable = true }));

        Assert.Equal(conMonitor.Id, Assert.Single(pagina.Items).Id);
    }

    [Fact]
    public async Task Una_mesa_se_puede_marcar_como_no_disponible()
    {
        var mesa = await Leer<DeskResponse>(await CrearMesa(await CrearPlanta(), "M1"));

        var cambiada = await Leer<DeskResponse>(await _cliente.PutAsJsonAsync($"/api/desks/{mesa.Id}",
            new UpdateDeskRequest { IsAvailable = false, Notes = "Averiada" }));

        Assert.False(cambiada.IsAvailable);
        Assert.Equal("Averiada", cambiada.Notes);
        Assert.Equal("M1", cambiada.DeskNumber);
    }

    [Fact]
    public async Task Una_organizacion_no_usa_las_plantas_ni_las_mesas_de_otra()
    {
        var planta = await CrearPlanta();
        var mesa = await Leer<DeskResponse>(await CrearMesa(planta, "M1"));
        using var otra = CrearCliente(Guid.NewGuid());

        var creada = await otra.PostAsJsonAsync("/api/desks", new CreateDeskRequest { FloorId = planta, DeskNumber = "M9" });

        Assert.Equal(HttpStatusCode.BadRequest, creada.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await otra.GetAsync($"/api/desks/{mesa.Id}")).StatusCode);
    }

    [Fact]
    public async Task La_sala_creada_suma_en_su_planta_y_al_borrarla_resta()
    {
        var planta = await CrearPlanta();

        var sala = await Leer<MeetingRoomResponse>(await CrearSala(planta, "S1"));
        var conSala = await Leer<FloorResponse>(await _cliente.GetAsync($"/api/floors/{planta}"));
        await Leer<bool>(await _cliente.DeleteAsync($"/api/meetingrooms/{sala.Id}"));
        var sinSala = await Leer<FloorResponse>(await _cliente.GetAsync($"/api/floors/{planta}"));

        Assert.Equal(1, conSala.TotalMeetingRooms);
        Assert.Equal(0, sinSala.TotalMeetingRooms);
        Assert.Equal(HttpStatusCode.NotFound, (await _cliente.GetAsync($"/api/meetingrooms/{sala.Id}")).StatusCode);
    }

    [Fact]
    public async Task No_se_repite_el_numero_de_sala_en_una_planta()
    {
        var planta = await CrearPlanta();
        await CrearSala(planta, "S1");

        Assert.Equal(HttpStatusCode.BadRequest, (await CrearSala(planta, "S1")).StatusCode);
    }

    [Fact]
    public async Task La_busqueda_de_salas_filtra_por_capacidad()
    {
        var planta = await CrearPlanta();
        await CrearSala(planta, "S1", 4);
        var grande = await Leer<MeetingRoomResponse>(await CrearSala(planta, "S2", 12));

        var pagina = await Leer<PagedResponse<MeetingRoomResponse>>(await _cliente.PostAsJsonAsync("/api/meetingrooms/search",
            new MeetingRoomSearchRequest { FloorId = planta, MinCapacity = 10 }));

        Assert.Equal(grande.Id, Assert.Single(pagina.Items).Id);
    }

    [Fact]
    public async Task Una_sala_se_puede_actualizar()
    {
        var sala = await Leer<MeetingRoomResponse>(await CrearSala(await CrearPlanta(), "S1"));

        var cambiada = await Leer<MeetingRoomResponse>(await _cliente.PutAsJsonAsync($"/api/meetingrooms/{sala.Id}",
            new UpdateMeetingRoomRequest { Name = "Sala grande", Capacity = 8, HasProjector = true }));

        Assert.Equal("Sala grande", cambiada.Name);
        Assert.Equal(8, cambiada.Capacity);
        Assert.True(cambiada.HasProjector);
    }
}
