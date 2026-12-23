using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using WorkSpaceManager.AuditService.Data;
using WorkSpaceManager.AuditService.Services;
using WorkSpaceManager.Shared.DTOs;
using Xunit;

namespace WorkSpaceManager.PruebasIntegracionIdentidad;

public class PruebasAuditoria
{
    private readonly Guid _organizacion = Guid.NewGuid();
    private readonly AuditLogService _auditoria;

    public PruebasAuditoria()
    {
        var contexto = new AuditDbContext(new DbContextOptionsBuilder<AuditDbContext>()
            .UseInMemoryDatabase($"auditoria-{Guid.NewGuid()}").Options);
        _auditoria = new AuditLogService(contexto, NullLogger<AuditLogService>.Instance);
    }

    private async Task<AuditLogResponse> Registrar(string accion, bool correcto = true, string usuario = "ana")
    {
        var resultado = await _auditoria.CreateAuditLogAsync(_organizacion, new CreateAuditLogRequest
        {
            UserName = usuario,
            Action = accion,
            Resource = "reservas",
            Success = correcto,
            Metadata = new Dictionary<string, object> { ["origen"] = "web" }
        });
        Assert.True(resultado.Success);
        return resultado.Data!;
    }

    [Fact]
    public async Task El_registro_guardado_se_puede_consultar()
    {
        var registro = await Registrar("crear");

        var resultado = await _auditoria.GetAuditLogByIdAsync(_organizacion, registro.Id);

        Assert.Equal("crear", resultado.Data!.Action);
        Assert.Equal("web", resultado.Data.Metadata!["origen"].ToString());
    }

    [Fact]
    public async Task Una_organizacion_no_ve_los_registros_de_otra()
    {
        var registro = await Registrar("crear");
        var otra = Guid.NewGuid();

        Assert.False((await _auditoria.GetAuditLogByIdAsync(otra, registro.Id)).Success);
        Assert.Empty((await _auditoria.SearchAuditLogsAsync(otra, new AuditLogSearchRequest())).Logs);
    }

    [Fact]
    public async Task La_busqueda_aplica_todos_los_filtros()
    {
        await Registrar("crear");
        await Registrar("borrar", false);
        await Registrar("borrar", false, "luis");

        var resultado = await _auditoria.SearchAuditLogsAsync(_organizacion, new AuditLogSearchRequest
        {
            StartDate = DateTime.UtcNow.AddHours(-1),
            EndDate = DateTime.UtcNow.AddHours(1),
            UserName = "lu",
            Action = "borrar",
            Resource = "reservas",
            Success = false
        });

        Assert.Equal("luis", Assert.Single(resultado.Logs).UserName);
    }

    [Fact]
    public async Task La_busqueda_se_pagina()
    {
        await Registrar("crear");
        await Registrar("crear");
        await Registrar("crear");

        var resultado = await _auditoria.SearchAuditLogsAsync(_organizacion,
            new AuditLogSearchRequest { PageNumber = 2, PageSize = 2 });

        Assert.Single(resultado.Logs);
        Assert.Equal(3, resultado.TotalRecords);
        Assert.Equal(2, resultado.TotalPages);
        Assert.True(resultado.HasPreviousPage);
        Assert.False(resultado.HasNextPage);
    }

    [Fact]
    public async Task Las_estadisticas_cuentan_aciertos_y_fallos()
    {
        await Registrar("crear");
        await Registrar("crear", usuario: "luis");
        await Registrar("crear");
        await Registrar("borrar", false);

        var datos = (await _auditoria.GetStatisticsAsync(_organizacion, DateTime.UtcNow.AddHours(-1), DateTime.UtcNow.AddHours(1))).Data!;

        Assert.Equal(4, datos.TotalLogs);
        Assert.Equal(1, datos.FailedOperations);
        Assert.Equal(75, datos.SuccessRate);
        Assert.Equal(3, datos.ActionCounts["crear"]);
        Assert.Equal(3, datos.UserActivityCounts["ana"]);
    }

    [Fact]
    public async Task Sin_registros_las_estadisticas_salen_a_cero()
    {
        var datos = (await _auditoria.GetStatisticsAsync(_organizacion, null, null)).Data!;

        Assert.Equal(0, datos.TotalLogs);
        Assert.Equal(0, datos.SuccessRate);
        Assert.Null(datos.FirstLogDate);
    }

    [Fact]
    public async Task Solo_se_borran_los_registros_anteriores_a_la_fecha()
    {
        var registro = await Registrar("crear");

        await _auditoria.DeleteAuditLogsAsync(_organizacion, DateTime.UtcNow.AddDays(-1));
        Assert.True((await _auditoria.GetAuditLogByIdAsync(_organizacion, registro.Id)).Success);

        await _auditoria.DeleteAuditLogsAsync(_organizacion, DateTime.UtcNow.AddMinutes(1));
        Assert.False((await _auditoria.GetAuditLogByIdAsync(_organizacion, registro.Id)).Success);
    }
}
