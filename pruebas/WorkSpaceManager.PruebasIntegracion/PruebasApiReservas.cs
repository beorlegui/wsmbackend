using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using WorkSpaceManager.BookingService.Data;
using WorkSpaceManager.Shared.Common;
using WorkSpaceManager.Shared.DTOs;
using WorkSpaceManager.Shared.Models;
using Xunit;

namespace WorkSpaceManager.PruebasIntegracion;

public class PruebasApiReservas : IClassFixture<FabricaApiReservas>
{
    private readonly FabricaApiReservas _fabrica;

    public PruebasApiReservas(FabricaApiReservas fabrica) => _fabrica = fabrica;

    private sealed record DatosIniciales(Guid OrganizacionId, Guid UsuarioId, Guid EscritorioId);

    private async Task<DatosIniciales> CrearDatosAsync()
    {
        var organizacionId = Guid.NewGuid();
        var usuarioId = Guid.NewGuid();
        var edificio = new Building { TenantId = organizacionId, Name = "Edificio Integracion" };
        var planta = new Floor
        {
            TenantId = organizacionId,
            BuildingId = edificio.Id,
            Name = "Planta 1",
            Building = edificio,
        };
        var escritorio = new Desk
        {
            TenantId = organizacionId,
            FloorId = planta.Id,
            DeskNumber = "D-101",
            Floor = planta,
            IsAvailable = true,
        };
        var usuario = new User
        {
            Id = usuarioId,
            TenantId = organizacionId,
            Email = $"ana.{usuarioId:N}@example.com",
            FirstName = "Ana",
            LastName = "Perez",
            EmployeeId = "EMP-INT",
        };

        using var ambito = _fabrica.Services.CreateScope();
        var contexto = ambito.ServiceProvider.GetRequiredService<BookingDbContext>();
        contexto.AddRange(edificio, planta, escritorio, usuario);
        await contexto.SaveChangesAsync();
        return new DatosIniciales(organizacionId, usuarioId, escritorio.Id);
    }

    private HttpClient CrearCliente(DatosIniciales datos, string? roles = null)
    {
        var cliente = _fabrica.CreateClient();
        cliente.DefaultRequestHeaders.Add(ManejadorAutenticacionPrueba.CabeceraUsuario, datos.UsuarioId.ToString());
        cliente.DefaultRequestHeaders.Add(ManejadorAutenticacionPrueba.CabeceraOrganizacion, datos.OrganizacionId.ToString());
        if (!string.IsNullOrWhiteSpace(roles))
        {
            cliente.DefaultRequestHeaders.Add(ManejadorAutenticacionPrueba.CabeceraRoles, roles);
        }
        return cliente;
    }

    private static CreateBookingRequest NuevaReserva(Guid escritorioId, int horaInicio, int horaFin) => new()
    {
        DeskId = escritorioId,
        BookingDate = DateTime.UtcNow.Date.AddDays(1),
        StartTime = TimeSpan.FromHours(horaInicio),
        EndTime = TimeSpan.FromHours(horaFin),
        Purpose = "Prueba de integracion",
    };

    [Fact]
    public async Task Salud_devuelve_200_y_estado_Healthy()
    {
        var cliente = _fabrica.CreateClient();

        var respuesta = await cliente.GetAsync("/health");

        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
        Assert.Equal("Healthy", await respuesta.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Reservas_sin_autenticacion_devuelven_401()
    {
        var cliente = _fabrica.CreateClient();

        var respuesta = await cliente.GetAsync("/api/bookings/my-bookings");

        Assert.Equal(HttpStatusCode.Unauthorized, respuesta.StatusCode);
    }

    [Fact]
    public async Task Crear_reserva_y_consultarla_en_mis_reservas()
    {
        var datos = await CrearDatosAsync();
        using var cliente = CrearCliente(datos);
        var solicitud = NuevaReserva(datos.EscritorioId, 9, 11);

        var respuestaCreacion = await cliente.PostAsJsonAsync("/api/bookings", solicitud);

        Assert.Equal(HttpStatusCode.OK, respuestaCreacion.StatusCode);
        var creada = await respuestaCreacion.Content.ReadFromJsonAsync<ApiResponse<BookingResponse>>();
        Assert.NotNull(creada);
        Assert.True(creada!.Success);
        Assert.Equal("Booking created successfully", creada.Message);
        Assert.NotNull(creada.Data);
        Assert.NotEqual(Guid.Empty, creada.Data!.Id);
        Assert.Equal(BookingStatus.Confirmed, creada.Data.Status);
        Assert.Equal(solicitud.DeskId, creada.Data.DeskId);
        Assert.Equal(solicitud.BookingDate.Date, creada.Data.BookingDate.Date);
        Assert.Equal("D-101", creada.Data.DeskNumber);
        Assert.Equal("Planta 1", creada.Data.FloorName);
        Assert.Equal("Edificio Integracion", creada.Data.BuildingName);
        Assert.Equal("Ana Perez", creada.Data.UserName);

        var respuestaListado = await cliente.GetAsync("/api/bookings/my-bookings");

        Assert.Equal(HttpStatusCode.OK, respuestaListado.StatusCode);
        var listado = await respuestaListado.Content.ReadFromJsonAsync<ApiResponse<PagedResponse<BookingResponse>>>();
        Assert.NotNull(listado);
        Assert.True(listado!.Success);
        Assert.NotNull(listado.Data);
        Assert.Equal(1, listado.Data!.TotalCount);
        Assert.Single(listado.Data.Items);
        Assert.Equal(creada.Data.Id, listado.Data.Items[0].Id);
    }

    [Fact]
    public async Task Crear_reserva_en_horario_ocupado_devuelve_400()
    {
        var datos = await CrearDatosAsync();
        using var cliente = CrearCliente(datos);

        var primera = await cliente.PostAsJsonAsync("/api/bookings", NuevaReserva(datos.EscritorioId, 9, 11));
        Assert.Equal(HttpStatusCode.OK, primera.StatusCode);

        var conflicto = await cliente.PostAsJsonAsync("/api/bookings", NuevaReserva(datos.EscritorioId, 10, 12));

        Assert.Equal(HttpStatusCode.BadRequest, conflicto.StatusCode);
        var cuerpo = await conflicto.Content.ReadFromJsonAsync<ApiResponse<BookingResponse>>();
        Assert.NotNull(cuerpo);
        Assert.False(cuerpo!.Success);
        Assert.Equal("Resource is already booked for the selected time slot", cuerpo.Message);
    }

    [Fact]
    public async Task Crear_reserva_con_escritorio_inexistente_devuelve_400()
    {
        var datos = await CrearDatosAsync();
        using var cliente = CrearCliente(datos);

        var respuesta = await cliente.PostAsJsonAsync("/api/bookings", NuevaReserva(Guid.NewGuid(), 9, 11));

        Assert.Equal(HttpStatusCode.BadRequest, respuesta.StatusCode);
        var cuerpo = await respuesta.Content.ReadFromJsonAsync<ApiResponse<BookingResponse>>();
        Assert.NotNull(cuerpo);
        Assert.False(cuerpo!.Success);
        Assert.Equal("Desk not found", cuerpo.Message);
    }

    [Fact]
    public async Task Buscar_reservas_exige_rol_admin_o_manager()
    {
        var datos = await CrearDatosAsync();
        using var clienteUsuario = CrearCliente(datos);
        var creada = await clienteUsuario.PostAsJsonAsync("/api/bookings", NuevaReserva(datos.EscritorioId, 9, 11));
        Assert.Equal(HttpStatusCode.OK, creada.StatusCode);

        var prohibida = await clienteUsuario.PostAsJsonAsync("/api/bookings/search", new BookingSearchRequest());
        Assert.Equal(HttpStatusCode.Forbidden, prohibida.StatusCode);

        using var clienteAdmin = CrearCliente(datos, roles: "admin");
        var permitida = await clienteAdmin.PostAsJsonAsync("/api/bookings/search", new BookingSearchRequest());
        Assert.Equal(HttpStatusCode.OK, permitida.StatusCode);
        var cuerpo = await permitida.Content.ReadFromJsonAsync<ApiResponse<PagedResponse<BookingResponse>>>();
        Assert.NotNull(cuerpo);
        Assert.True(cuerpo!.Success);
        Assert.NotNull(cuerpo.Data);
        Assert.Equal(1, cuerpo.Data!.TotalCount);
    }
}
