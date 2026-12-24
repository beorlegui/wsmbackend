using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using WorkSpaceManager.IdentityService.Data;
using WorkSpaceManager.IdentityService.Services;
using WorkSpaceManager.Shared.DTOs;
using WorkSpaceManager.Shared.Models;
using Xunit;

namespace WorkSpaceManager.PruebasIntegracionIdentidad;

public class PruebasRolesYGrupos
{
    private readonly Guid _organizacion = Guid.NewGuid();
    private readonly IdentityDbContext _contexto;
    private readonly RoleService _roles;
    private readonly GroupService _grupos;

    public PruebasRolesYGrupos()
    {
        _contexto = new IdentityDbContext(new DbContextOptionsBuilder<IdentityDbContext>()
            .UseInMemoryDatabase($"roles-{Guid.NewGuid()}").Options);
        _roles = new RoleService(_contexto, NullLogger<RoleService>.Instance);
        _grupos = new GroupService(_contexto, NullLogger<GroupService>.Instance);
    }

    private async Task<RoleResponse> CrearRol(string nombre)
    {
        var resultado = await _roles.CreateRoleAsync(_organizacion, new CreateRoleRequest { Name = nombre });
        Assert.True(resultado.Success);
        return resultado.Data!;
    }

    private async Task<GroupResponse> CrearGrupo(string nombre, Guid? padre = null)
    {
        var resultado = await _grupos.CreateGroupAsync(_organizacion,
            new CreateGroupRequest { Name = nombre, ParentGroupId = padre });
        Assert.True(resultado.Success);
        return resultado.Data!;
    }

    [Fact]
    public async Task No_se_repite_el_nombre_de_un_rol()
    {
        await CrearRol("gestor");
        var lector = await CrearRol("lector");

        var creado = await _roles.CreateRoleAsync(_organizacion, new CreateRoleRequest { Name = "gestor" });
        var renombrado = await _roles.UpdateRoleAsync(_organizacion, lector.Id, new UpdateRoleRequest { Name = "gestor" });

        Assert.False(creado.Success);
        Assert.False(renombrado.Success);
    }

    [Fact]
    public async Task Los_roles_salen_paginados_y_por_orden()
    {
        await CrearRol("lector");
        await CrearRol("auditor");

        var pagina = await _roles.GetAllRolesAsync(_organizacion, 1, 1);

        Assert.Equal(2, pagina.TotalCount);
        Assert.Equal("auditor", Assert.Single(pagina.Items).Name);
    }

    [Fact]
    public async Task Un_rol_se_actualiza_y_se_borra()
    {
        var rol = await CrearRol("lector");

        var actualizado = await _roles.UpdateRoleAsync(_organizacion, rol.Id,
            new UpdateRoleRequest { Description = "Solo consulta", IsActive = false });
        var borrado = await _roles.DeleteRoleAsync(_organizacion, rol.Id);

        Assert.Equal("Solo consulta", actualizado.Data!.Description);
        Assert.False(actualizado.Data.IsActive);
        Assert.True(borrado.Success);
        Assert.False((await _roles.GetRoleByIdAsync(_organizacion, rol.Id)).Success);
    }

    [Fact]
    public async Task Los_roles_del_sistema_no_se_modifican_ni_se_borran()
    {
        var rol = new Role { TenantId = _organizacion, Name = "admin", IsSystemRole = true };
        _contexto.Roles.Add(rol);
        await _contexto.SaveChangesAsync();

        Assert.False((await _roles.UpdateRoleAsync(_organizacion, rol.Id, new UpdateRoleRequest { Name = "otro" })).Success);
        Assert.False((await _roles.DeleteRoleAsync(_organizacion, rol.Id)).Success);
        Assert.Equal("admin", (await _roles.GetRoleByIdAsync(_organizacion, rol.Id)).Data!.Name);
    }

    [Fact]
    public async Task Los_permisos_se_anaden_y_se_quitan_de_un_rol()
    {
        var permiso = new Permission { TenantId = _organizacion, Name = "reservas.leer", Resource = "reservas", Action = "leer" };
        _contexto.Permissions.Add(permiso);
        await _contexto.SaveChangesAsync();
        var rol = await CrearRol("lector");

        Assert.True((await _roles.AddPermissionToRoleAsync(_organizacion, rol.Id, permiso.Id)).Success);
        Assert.False((await _roles.AddPermissionToRoleAsync(_organizacion, rol.Id, permiso.Id)).Success);
        var conPermiso = await _roles.GetRoleByIdAsync(_organizacion, rol.Id);
        Assert.True((await _roles.RemovePermissionFromRoleAsync(_organizacion, rol.Id, permiso.Id)).Success);
        var sinPermiso = await _roles.GetRoleByIdAsync(_organizacion, rol.Id);

        Assert.Equal("reservas.leer", Assert.Single(conPermiso.Data!.Permissions).Name);
        Assert.Empty(sinPermiso.Data!.Permissions);
    }

    [Fact]
    public async Task Un_grupo_con_subgrupos_no_se_borra()
    {
        var padre = await CrearGrupo("Empresa");
        var hijo = await CrearGrupo("Ventas", padre.Id);

        Assert.Equal("Empresa", hijo.ParentGroupName);
        Assert.False((await _grupos.DeleteGroupAsync(_organizacion, padre.Id)).Success);
        Assert.True((await _grupos.DeleteGroupAsync(_organizacion, hijo.Id)).Success);
        Assert.True((await _grupos.DeleteGroupAsync(_organizacion, padre.Id)).Success);
    }

    [Fact]
    public async Task Un_grupo_no_puede_ser_su_propio_padre()
    {
        var grupo = await CrearGrupo("Ventas");

        var resultado = await _grupos.UpdateGroupAsync(_organizacion, grupo.Id,
            new UpdateGroupRequest { ParentGroupId = grupo.Id });

        Assert.False(resultado.Success);
    }

    [Fact]
    public async Task No_se_repite_el_nombre_de_un_grupo()
    {
        await CrearGrupo("Ventas");

        var resultado = await _grupos.CreateGroupAsync(_organizacion, new CreateGroupRequest { Name = "Ventas" });

        Assert.False(resultado.Success);
        Assert.Equal(1, (await _grupos.GetAllGroupsAsync(_organizacion)).TotalCount);
    }

    [Fact]
    public async Task Los_miembros_se_anaden_y_se_quitan_de_un_grupo()
    {
        var grupo = await CrearGrupo("Ventas");
        var usuario = new User { TenantId = _organizacion, FirstName = "Ana", LastName = "Ruiz", Email = "ana@ejemplo.es" };
        _contexto.Users.Add(usuario);
        await _contexto.SaveChangesAsync();
        var alta = new AddGroupMemberRequest { GroupId = grupo.Id, UserId = usuario.Id };
        var baja = new RemoveGroupMemberRequest { GroupId = grupo.Id, UserId = usuario.Id };

        Assert.True((await _grupos.AddMemberAsync(_organizacion, alta)).Success);
        Assert.False((await _grupos.AddMemberAsync(_organizacion, alta)).Success);
        var miembros = await _grupos.GetGroupMembersAsync(_organizacion, grupo.Id);
        Assert.True((await _grupos.RemoveMemberAsync(_organizacion, baja)).Success);
        var despues = await _grupos.GetGroupMembersAsync(_organizacion, grupo.Id);

        Assert.Equal("Ana Ruiz", Assert.Single(miembros.Items).UserName);
        Assert.Empty(despues.Items);
    }
}
