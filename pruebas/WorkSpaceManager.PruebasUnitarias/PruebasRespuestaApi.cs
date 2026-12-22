using WorkSpaceManager.Shared.Common;
using Xunit;

namespace WorkSpaceManager.PruebasUnitarias;

public class PruebasRespuestaApi
{
    [Fact]
    public void RespuestaExitosa_marca_exito_y_usa_el_mensaje_por_defecto()
    {
        var respuesta = ApiResponse<string>.SuccessResponse("datos");

        Assert.True(respuesta.Success);
        Assert.Equal("datos", respuesta.Data);
        Assert.Equal("Operation completed successfully", respuesta.Message);
        Assert.Empty(respuesta.Errors);
        Assert.True(respuesta.Timestamp <= DateTime.UtcNow);
    }

    [Fact]
    public void RespuestaExitosa_respeta_el_mensaje_personalizado()
    {
        var respuesta = ApiResponse<int>.SuccessResponse(7, "creado");

        Assert.True(respuesta.Success);
        Assert.Equal(7, respuesta.Data);
        Assert.Equal("creado", respuesta.Message);
    }

    [Fact]
    public void RespuestaDeError_sin_errores_deja_la_lista_vacia()
    {
        var respuesta = ApiResponse<string>.ErrorResponse("fallo");

        Assert.False(respuesta.Success);
        Assert.Equal("fallo", respuesta.Message);
        Assert.Null(respuesta.Data);
        Assert.NotNull(respuesta.Errors);
        Assert.Empty(respuesta.Errors);
    }

    [Fact]
    public void RespuestaDeError_con_lista_copia_los_errores()
    {
        var errores = new List<string> { "campo obligatorio", "formato invalido" };

        var respuesta = ApiResponse<string>.ErrorResponse("validacion", errores);

        Assert.False(respuesta.Success);
        Assert.Equal(errores, respuesta.Errors);
    }

    [Fact]
    public void RespuestaDeError_con_un_error_lo_mete_en_la_lista()
    {
        var respuesta = ApiResponse<string>.ErrorResponse("validacion", "campo obligatorio");

        Assert.False(respuesta.Success);
        Assert.Equal(new[] { "campo obligatorio" }, respuesta.Errors);
    }

    [Fact]
    public void RespuestaPaginada_calcula_total_de_paginas_y_banderas()
    {
        var elementos = new List<int> { 1, 2 };

        var pagina2 = new PagedResponse<int>(elementos, count: 25, pageNumber: 2, pageSize: 10);

        Assert.Equal(elementos, pagina2.Items);
        Assert.Equal(2, pagina2.PageNumber);
        Assert.Equal(10, pagina2.PageSize);
        Assert.Equal(25, pagina2.TotalCount);
        Assert.Equal(3, pagina2.TotalPages);
        Assert.True(pagina2.HasPreviousPage);
        Assert.True(pagina2.HasNextPage);
    }

    [Theory]
    [InlineData(25, 10, 1, false, true)]
    [InlineData(25, 10, 3, true, false)]
    [InlineData(20, 10, 2, true, false)]
    [InlineData(0, 10, 1, false, false)]
    public void RespuestaPaginada_banderas_en_los_bordes(
        int totalElementos, int tamanoPagina, int numeroPagina, bool hayAnterior, bool haySiguiente)
    {
        var respuesta = new PagedResponse<int>(new List<int>(), totalElementos, numeroPagina, tamanoPagina);

        Assert.Equal(hayAnterior, respuesta.HasPreviousPage);
        Assert.Equal(haySiguiente, respuesta.HasNextPage);
    }
}
