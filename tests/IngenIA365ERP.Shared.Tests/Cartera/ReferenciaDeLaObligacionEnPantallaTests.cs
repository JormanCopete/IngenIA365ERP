using IngenIA365ERP.Shared.Services.Cartera;
using IngenIA365ERP.Shared.Services.Inventario;
using IngenIA365ERP.Shared.Services.Recaudo;
using Xunit;

namespace IngenIA365ERP.Shared.Tests.Cartera;

/// <summary>Feature 039, B1 (2026-12-21): cómo se arma el parámetro con orden y dónde se lee la referencia. (nuevo)</summary>
public class ReferenciaDeLaObligacionEnPantallaTests
{
    private static readonly string[] Partes = ["Placa", "Lateral", "Periodo", "Factura"];

    [Fact]
    public void Las_partes_se_mueven_y_conservan_el_orden_escrito()
    {
        var elegidas = ListaConOrden.Leer("Periodo,Placa,Color,Periodo", Partes);
        Assert.Equal(["Periodo", "Placa"], elegidas);
        Assert.Equal("Placa,Periodo", ListaConOrden.Escribir(ListaConOrden.Mover(elegidas, "Placa", -1)));
        Assert.Equal("Periodo,Placa", ListaConOrden.Escribir(ListaConOrden.Mover(elegidas, "Placa", 1)));
        Assert.Empty(ListaConOrden.Leer("", Partes));
    }

    [Fact]
    public void El_ejemplo_usa_las_muestras()
    {
        var muestras = new Dictionary<string, string> { ["Placa"] = "ABC123", ["Periodo"] = "DIC-2026" };
        Assert.Equal("DIC-2026 · ABC123", ListaConOrden.Ejemplo(["Periodo", "Placa"], muestras));
        Assert.Null(ListaConOrden.Ejemplo([], muestras));
    }

    [Fact]
    public void Sin_la_columna_Referencia_el_producto_la_lleva_al_lado()
    {
        var p = new ProductoDelEstadoDeCuentaDto("Credito", Guid.NewGuid(), "CR-1", "Servicios", "Crédito", "Deudor", "Vigente", null, null, null, 0m, null, null, null, null, null,
            null, null, null, null, null, null, null, null, null, null, null, null, null, null, null, null, null, null, null) { Referencia = "ABC123 · 045" };

        string Valor(string codigo, params string[] elegidas) => ColumnasDelEstadoDeCuenta.Elegidas(elegidas).Single(c => c.Codigo == codigo).Valor(p, false);
        Assert.Equal("Servicios · ABC123 · 045", Valor("producto", "producto", "numero"));
        Assert.Equal("Servicios", Valor("producto", "producto", "referencia"));
        Assert.Equal("ABC123 · 045", Valor("referencia", "producto", "referencia"));
        Assert.Equal("Servicios", (p with { Referencia = null }).ProductoConReferencia);
    }

    [Fact]
    public void En_la_caja_el_credito_se_nombra_con_su_referencia()
    {
        var o = new ObligacionPagableDto(Guid.NewGuid(), "CR-1", "Servicios", 1, 0, 0m, 0m, 0m, 0m, [], []);
        Assert.Equal("CR-1", o.NumeroConReferencia);
        Assert.Equal("CR-1 · ABC123 · 045", (o with { DisplayReference = "ABC123 · 045" }).NumeroConReferencia);
    }
}
