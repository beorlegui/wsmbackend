using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using WorkSpaceManager.IdentityService.Data;
using WorkSpaceManager.IdentityService.Services;
using WorkSpaceManager.Shared.DTOs;
using WorkSpaceManager.Shared.Models;
using Xunit;

namespace WorkSpaceManager.PruebasIntegracionIdentidad;

public class PruebasUsuarios
{
    private readonly Guid _organizacion = Guid.NewGuid();
    private readonly IdentityDbContext _contexto;
    private readonly UserService _usuarios;
    private readonly RoleService _roles;
    private readonly GroupService _grupos;

    public PruebasUsuarios()
    {
        _contexto = new IdentityDbContext(new DbContextOptionsBuilder<IdentityDbContext>()
            .UseInMemoryDatabase($"usuarios-{Guid.NewGuid()}").Options);
        _usuarios = new UserService(_contexto, NullLogger<UserService>.Instance);
        _roles = new RoleService(_contexto, NullLogger<RoleService>.Instance);
        _grupos = new GroupService(_contexto, NullLogger<GroupService>.Instance);
    }

    private async Task<UserResponse> CrearUsuario(string correo = "ana@ejemplo.es", string nombre = "Ana",
        string departamento = "Ventas", List<Guid>? roles = null, List<Guid>? grupos = null)
    {
        var resultado = await _usuarios.CreateUserAsync(_organizacion, new CreateUserRequest
        {
            EmployeeId = "E1",
            FirstName = nombre,
            LastName = "Ruiz",
            Email = correo,
            Department = departamento,
            RoleIds = roles,
            GroupIds = grupos
        });
        Assert.True(resultado.Success);
        return resultado.Data!;
    }

    private async Task<RoleResponse> CrearRol(string nombre = "gestor") =>
        (await _roles.CreateRoleAsync(_organizacion, new CreateRoleRequest { Name = nombre })).Data!;

    [Fact]
    public async Task El_usuario_se_crea_con_su_rol_y_su_grupo()
    {
        var rol = await CrearRol();
        var grupo = (await _grupos.CreateGroupAsync(_organizacion, new CreateGroupRequest { Name = "Equipo" })).Data!;

        var usuario = await CrearUsuario(roles: [rol.Id], grupos: [grupo.Id]);

        Assert.Equal("Ana Ruiz", usuario.FullName);
        Assert.True(usuario.IsActive);
        Assert.Equal("gestor", Assert.Single(usuario.Roles).Name);
        Assert.Equal("Equipo", Assert.Single(usuario.Groups).Name);
    }

    [Fact]
    public async Task La_contrasena_se_guarda_cifrada()
    {
        var clave = Guid.NewGuid().ToString();
        await _usuarios.CreateUserAsync(_organizacion, new CreateUserRequest
        {
            EmployeeId = "E1",
            FirstName = "Ana",
            LastName = "Ruiz",
            Email = "ana@ejemplo.es",
            Password = clave
        });

        var guardada = (await _contexto.Users.SingleAsync()).PasswordHash;

        Assert.NotEqual(clave, guardada);
        Assert.True(BCrypt.Net.BCrypt.Verify(clave, guardada));
    }

    [Fact]
    public async Task No_se_repite_el_correo_en_la_organizacion()
    {
        await CrearUsuario();

        var resultado = await _usuarios.CreateUserAsync(_organizacion, new CreateUserRequest { Email = "ana@ejemplo.es" });

        Assert.False(resultado.Success);
        Assert.Equal(1, await _contexto.Users.CountAsync());
    }

    [Fact]
    public async Task Una_organizacion_no_ve_los_usuarios_de_otra()
    {
        var usuario = await CrearUsuario();
        var otra = Guid.NewGuid();

        Assert.False((await _usuarios.GetUserByIdAsync(otra, usuario.Id)).Success);
        Assert.False((await _usuarios.GetUserByEmailAsync(otra, usuario.Email)).Success);
        Assert.False((await _usuarios.DeleteUserAsync(otra, usuario.Id)).Success);
        Assert.True((await _usuarios.GetUserByEmailAsync(_organizacion, usuario.Email)).Success);
    }

    [Fact]
    public async Task La_busqueda_filtra_por_texto_departamento_y_estado()
    {
        var ana = await CrearUsuario();
        await CrearUsuario("luis@ejemplo.es", "Luis", "Compras");
        await _usuarios.UpdateUserAsync(_organizacion, ana.Id, new UpdateUserRequest { IsActive = false });

        var texto = await _usuarios.SearchUsersAsync(_organizacion, new UserSearchRequest { SearchTerm = "LUIS" });
        var departamento = await _usuarios.SearchUsersAsync(_organizacion, new UserSearchRequest { Department = "Ventas" });
        var activos = await _usuarios.SearchUsersAsync(_organizacion, new UserSearchRequest { IsActive = true });

        Assert.Equal("Luis", Assert.Single(texto.Items).FirstName);
        Assert.Equal("Ana", Assert.Single(departamento.Items).FirstName);
        Assert.Equal("Luis", Assert.Single(activos.Items).FirstName);
    }

    [Fact]
    public async Task Al_actualizar_solo_cambian_los_campos_enviados()
    {
        var usuario = await CrearUsuario();

        var resultado = await _usuarios.UpdateUserAsync(_organizacion, usuario.Id,
            new UpdateUserRequest { LastName = "Soto", JobTitle = "Jefa" });

        Assert.Equal("Ana Soto", resultado.Data!.FullName);
        Assert.Equal("Jefa", resultado.Data.JobTitle);
        Assert.Equal("Ventas", resultado.Data.Department);
    }

    [Fact]
    public async Task No_se_puede_cambiar_al_correo_de_otro_usuario()
    {
        await CrearUsuario();
        var luis = await CrearUsuario("luis@ejemplo.es", "Luis");

        var resultado = await _usuarios.UpdateUserAsync(_organizacion, luis.Id,
            new UpdateUserRequest { Email = "ana@ejemplo.es" });

        Assert.False(resultado.Success);
    }

    [Fact]
    public async Task Un_usuario_borrado_deja_de_encontrarse()
    {
        var usuario = await CrearUsuario();

        Assert.True((await _usuarios.DeleteUserAsync(_organizacion, usuario.Id)).Success);

        Assert.False((await _usuarios.GetUserByIdAsync(_organizacion, usuario.Id)).Success);
    }

    [Fact]
    public async Task El_rol_se_asigna_una_vez_y_se_puede_quitar_y_recuperar()
    {
        var usuario = await CrearUsuario();
        var rol = await CrearRol();
        var asignar = new AssignRoleRequest { UserId = usuario.Id, RoleId = rol.Id };
        var quitar = new RevokeRoleRequest { UserId = usuario.Id, RoleId = rol.Id };

        Assert.True((await _usuarios.AssignRoleAsync(_organizacion, asignar)).Success);
        Assert.False((await _usuarios.AssignRoleAsync(_organizacion, asignar)).Success);
        Assert.Equal(["gestor"], await _usuarios.GetUserRolesAsync(usuario.Id));

        Assert.True((await _usuarios.RevokeRoleAsync(_organizacion, quitar)).Success);
        Assert.Equal([SystemRoles.User], await _usuarios.GetUserRolesAsync(usuario.Id));

        Assert.True((await _usuarios.AssignRoleAsync(_organizacion, asignar)).Success);
        Assert.Equal(["gestor"], await _usuarios.GetUserRolesAsync(usuario.Id));
    }

    [Fact]
    public async Task Un_rol_caducado_no_cuenta()
    {
        var usuario = await CrearUsuario();
        var rol = await CrearRol();

        await _usuarios.AssignRoleAsync(_organizacion, new AssignRoleRequest
        {
            UserId = usuario.Id,
            RoleId = rol.Id,
            ExpiresAt = DateTime.UtcNow.AddDays(-1)
        });

        Assert.Equal([SystemRoles.User], await _usuarios.GetUserRolesAsync(usuario.Id));
    }
}
