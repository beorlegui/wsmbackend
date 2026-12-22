using WorkSpaceManager.Shared.Common;
using Xunit;

namespace WorkSpaceManager.UnitTests;

public class ApiResponseTests
{
    [Fact]
    public void SuccessResponse_marca_exito_y_usa_mensaje_por_defecto()
    {
        var response = ApiResponse<string>.SuccessResponse("datos");

        Assert.True(response.Success);
        Assert.Equal("datos", response.Data);
        Assert.Equal("Operation completed successfully", response.Message);
        Assert.Empty(response.Errors);
        Assert.True(response.Timestamp <= DateTime.UtcNow);
    }

    [Fact]
    public void SuccessResponse_respeta_el_mensaje_personalizado()
    {
        var response = ApiResponse<int>.SuccessResponse(7, "creado");

        Assert.True(response.Success);
        Assert.Equal(7, response.Data);
        Assert.Equal("creado", response.Message);
    }

    [Fact]
    public void ErrorResponse_sin_errores_deja_la_lista_vacia()
    {
        var response = ApiResponse<string>.ErrorResponse("fallo");

        Assert.False(response.Success);
        Assert.Equal("fallo", response.Message);
        Assert.Null(response.Data);
        Assert.NotNull(response.Errors);
        Assert.Empty(response.Errors);
    }

    [Fact]
    public void ErrorResponse_con_lista_copia_los_errores()
    {
        var errores = new List<string> { "campo obligatorio", "formato invalido" };

        var response = ApiResponse<string>.ErrorResponse("validacion", errores);

        Assert.False(response.Success);
        Assert.Equal(errores, response.Errors);
    }

    [Fact]
    public void ErrorResponse_con_un_error_lo_mete_en_la_lista()
    {
        var response = ApiResponse<string>.ErrorResponse("validacion", "campo obligatorio");

        Assert.False(response.Success);
        Assert.Equal(new[] { "campo obligatorio" }, response.Errors);
    }

    [Fact]
    public void PagedResponse_calcula_total_de_paginas_y_banderas()
    {
        var items = new List<int> { 1, 2 };

        var page2 = new PagedResponse<int>(items, count: 25, pageNumber: 2, pageSize: 10);

        Assert.Equal(items, page2.Items);
        Assert.Equal(2, page2.PageNumber);
        Assert.Equal(10, page2.PageSize);
        Assert.Equal(25, page2.TotalCount);
        Assert.Equal(3, page2.TotalPages);
        Assert.True(page2.HasPreviousPage);
        Assert.True(page2.HasNextPage);
    }

    [Theory]
    [InlineData(25, 10, 1, false, true)]
    [InlineData(25, 10, 3, true, false)]
    [InlineData(20, 10, 2, true, false)]
    [InlineData(0, 10, 1, false, false)]
    public void PagedResponse_banderas_en_los_bordes(
        int totalCount, int pageSize, int pageNumber, bool hasPrevious, bool hasNext)
    {
        var response = new PagedResponse<int>(new List<int>(), totalCount, pageNumber, pageSize);

        Assert.Equal(hasPrevious, response.HasPreviousPage);
        Assert.Equal(hasNext, response.HasNextPage);
    }
}
