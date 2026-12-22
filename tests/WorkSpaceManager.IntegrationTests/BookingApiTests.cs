using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using WorkSpaceManager.BookingService.Data;
using WorkSpaceManager.Shared.Common;
using WorkSpaceManager.Shared.DTOs;
using WorkSpaceManager.Shared.Models;
using Xunit;

namespace WorkSpaceManager.IntegrationTests;

public class BookingApiTests : IClassFixture<BookingApiFactory>
{
    private readonly BookingApiFactory _factory;

    public BookingApiTests(BookingApiFactory factory) => _factory = factory;

    private sealed record Seeded(Guid TenantId, Guid UserId, Guid DeskId);

    private async Task<Seeded> SeedAsync()
    {
        var tenantId = Guid.NewGuid();
        var userId = Guid.NewGuid();
        var building = new Building { TenantId = tenantId, Name = "Edificio Integracion" };
        var floor = new Floor
        {
            TenantId = tenantId,
            BuildingId = building.Id,
            Name = "Planta 1",
            Building = building,
        };
        var desk = new Desk
        {
            TenantId = tenantId,
            FloorId = floor.Id,
            DeskNumber = "D-101",
            Floor = floor,
            IsAvailable = true,
        };
        var user = new User
        {
            Id = userId,
            TenantId = tenantId,
            Email = $"ana.{userId:N}@example.com",
            FirstName = "Ana",
            LastName = "Perez",
            EmployeeId = "EMP-INT",
        };

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<BookingDbContext>();
        db.AddRange(building, floor, desk, user);
        await db.SaveChangesAsync();
        return new Seeded(tenantId, userId, desk.Id);
    }

    private HttpClient CreateClient(Seeded seed, string? roles = null)
    {
        var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Add(TestAuthHandler.UserHeader, seed.UserId.ToString());
        client.DefaultRequestHeaders.Add(TestAuthHandler.TenantHeader, seed.TenantId.ToString());
        if (!string.IsNullOrWhiteSpace(roles))
        {
            client.DefaultRequestHeaders.Add(TestAuthHandler.RolesHeader, roles);
        }
        return client;
    }

    private static CreateBookingRequest NewBooking(Guid deskId, int startHour, int endHour) => new()
    {
        DeskId = deskId,
        BookingDate = DateTime.UtcNow.Date.AddDays(1),
        StartTime = TimeSpan.FromHours(startHour),
        EndTime = TimeSpan.FromHours(endHour),
        Purpose = "Prueba de integracion",
    };

    [Fact]
    public async Task Health_devuelve_200_y_estado_Healthy()
    {
        var client = _factory.CreateClient();

        var response = await client.GetAsync("/health");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("Healthy", await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Endpoint_protegido_sin_autenticacion_devuelve_401()
    {
        var client = _factory.CreateClient();

        var response = await client.GetAsync("/api/bookings/my-bookings");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Crear_reserva_y_consultarla_en_mis_reservas()
    {
        var seed = await SeedAsync();
        using var client = CreateClient(seed);
        var request = NewBooking(seed.DeskId, 9, 11);

        var createResponse = await client.PostAsJsonAsync("/api/bookings", request);

        Assert.Equal(HttpStatusCode.OK, createResponse.StatusCode);
        var created = await createResponse.Content.ReadFromJsonAsync<ApiResponse<BookingResponse>>();
        Assert.NotNull(created);
        Assert.True(created!.Success);
        Assert.Equal("Booking created successfully", created.Message);
        Assert.NotNull(created.Data);
        Assert.NotEqual(Guid.Empty, created.Data!.Id);
        Assert.Equal(BookingStatus.Confirmed, created.Data.Status);
        Assert.Equal(request.DeskId, created.Data.DeskId);
        Assert.Equal(request.BookingDate.Date, created.Data.BookingDate.Date);
        Assert.Equal("D-101", created.Data.DeskNumber);
        Assert.Equal("Planta 1", created.Data.FloorName);
        Assert.Equal("Edificio Integracion", created.Data.BuildingName);
        Assert.Equal("Ana Perez", created.Data.UserName);

        var listResponse = await client.GetAsync("/api/bookings/my-bookings");

        Assert.Equal(HttpStatusCode.OK, listResponse.StatusCode);
        var listed = await listResponse.Content.ReadFromJsonAsync<ApiResponse<PagedResponse<BookingResponse>>>();
        Assert.NotNull(listed);
        Assert.True(listed!.Success);
        Assert.NotNull(listed.Data);
        Assert.Equal(1, listed.Data!.TotalCount);
        Assert.Single(listed.Data.Items);
        Assert.Equal(created.Data.Id, listed.Data.Items[0].Id);
    }

    [Fact]
    public async Task Crear_reserva_en_horario_ocupado_devuelve_400()
    {
        var seed = await SeedAsync();
        using var client = CreateClient(seed);

        var first = await client.PostAsJsonAsync("/api/bookings", NewBooking(seed.DeskId, 9, 11));
        Assert.Equal(HttpStatusCode.OK, first.StatusCode);

        var conflict = await client.PostAsJsonAsync("/api/bookings", NewBooking(seed.DeskId, 10, 12));

        Assert.Equal(HttpStatusCode.BadRequest, conflict.StatusCode);
        var body = await conflict.Content.ReadFromJsonAsync<ApiResponse<BookingResponse>>();
        Assert.NotNull(body);
        Assert.False(body!.Success);
        Assert.Equal("Resource is already booked for the selected time slot", body.Message);
    }

    [Fact]
    public async Task Crear_reserva_con_escritorio_inexistente_devuelve_400()
    {
        var seed = await SeedAsync();
        using var client = CreateClient(seed);

        var response = await client.PostAsJsonAsync("/api/bookings", NewBooking(Guid.NewGuid(), 9, 11));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<ApiResponse<BookingResponse>>();
        Assert.NotNull(body);
        Assert.False(body!.Success);
        Assert.Equal("Desk not found", body.Message);
    }

    [Fact]
    public async Task Buscar_reservas_exige_rol_admin_o_manager()
    {
        var seed = await SeedAsync();
        using var userClient = CreateClient(seed);
        var created = await userClient.PostAsJsonAsync("/api/bookings", NewBooking(seed.DeskId, 9, 11));
        Assert.Equal(HttpStatusCode.OK, created.StatusCode);

        var forbidden = await userClient.PostAsJsonAsync("/api/bookings/search", new BookingSearchRequest());
        Assert.Equal(HttpStatusCode.Forbidden, forbidden.StatusCode);

        using var adminClient = CreateClient(seed, roles: "admin");
        var allowed = await adminClient.PostAsJsonAsync("/api/bookings/search", new BookingSearchRequest());
        Assert.Equal(HttpStatusCode.OK, allowed.StatusCode);
        var body = await allowed.Content.ReadFromJsonAsync<ApiResponse<PagedResponse<BookingResponse>>>();
        Assert.NotNull(body);
        Assert.True(body!.Success);
        Assert.NotNull(body.Data);
        Assert.Equal(1, body.Data!.TotalCount);
    }
}
