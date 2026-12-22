using IngenIA365ERP.Shared.Components.Contabilidad;
using IngenIA365ERP.Shared.Models.Contabilidad;
using IngenIA365ERP.Shared.Services.Contabilidad;
using Xunit;
using static IngenIA365ERP.Shared.Services.Contabilidad.VistaDeDigitacion;

namespace IngenIA365ERP.Shared.Tests.Contabilidad;

/// <summary>2026-12-21: qué columnas del comprobante se ven. Nunca se esconde algo que hace falta corregir o que ya tiene un dato.</summary>
public class VistaDeDigitacionTests
{
    private static readonly Guid A = Guid.NewGuid(), B = Guid.NewGuid();

    private static CuentaBuscadaDto Cuenta(bool tercero = false, bool cruce = false, bool centro = false, bool sucursal = false, bool conBase = false) =>
        new(Guid.NewGuid(), "51", "x", "Debit", tercero, cruce, centro, sucursal, conBase);

    private static Contenido Con(LineaDeComprobanteModelo? linea = null, Guid[]? sucursales = null, Guid[]? centros = null, params ErrorDeLineaDto[] errores) =>
        new(linea is null ? [] : [linea], errores, sucursales ?? [A], centros ?? [A], A);

    [Fact]
    public void Automatico_oculta_lo_de_una_sola_opcion_y_la_base()
    {
        Assert.Equal([Tercero, Cruce], Visibles([], Con()).Order().Reverse());
        Assert.Equal(new HashSet<string> { Tercero, Cruce, Centro, Sucursal }, Visibles([], Con(sucursales: [A, B], centros: [A, B])));
        // Con la única opción puesta sigue oculta, aunque la cuenta la exija.
        var linea = new LineaDeComprobanteModelo { Cuenta = Cuenta(centro: true, sucursal: true), CentroPublicId = A, SucursalPublicId = A };
        Assert.DoesNotContain(Centro, Visibles([], Con(linea)));
        Assert.DoesNotContain(Sucursal, Visibles([], Con(linea)));
        Assert.Contains(Base, Visibles([], Con(new() { Cuenta = Cuenta(conBase: true) })));
    }

    [Fact]
    public void Una_columna_oculta_vuelve_si_hace_falta()
    {
        string[] solo = [VistaDeDigitacion.Cuenta];
        Assert.Empty(Visibles(solo, Con(sucursales: [A, B], centros: [A, B])));
        Assert.Contains(Tercero, Visibles(solo, Con(new() { Cuenta = Cuenta(tercero: true) })));
        Assert.Contains(Cruce, Visibles(solo, Con(new() { NumeroCruce = "9" })));
        Assert.Contains(Centro, Visibles(solo, Con(new() { Cuenta = Cuenta(centro: true) })));
        Assert.Contains(Sucursal, Visibles(solo, Con(new() { SucursalPublicId = B }, [A, B])));
        Assert.DoesNotContain(Sucursal, Visibles(solo, Con(new() { SucursalPublicId = A }, [A, B])));
        Assert.Contains(Base, Visibles(solo, Con(errores: new ErrorDeLineaDto(1, "TaxBase", "x", "x", "Error"))));
    }

    [Fact]
    public void El_detalle_oculto_vuelve_como_boton_si_tiene_texto()
    {
        Assert.Equal(DetalleOculto, DetalleQueSeVe(DetalleOculto, Con()));
        Assert.Equal(DetalleConBoton, DetalleQueSeVe(DetalleOculto, Con(new() { Detalle = "algo" })));
        Assert.Equal(DetalleEnLinea, DetalleQueSeVe(DetalleEnLinea, Con()));
        Assert.Equal(DetalleConBoton, DetalleQueSeVe("otro", Con()));
    }

    [Fact]
    public void Las_columnas_se_cuentan_para_la_fila_de_saldos()
    {
        Assert.Equal((11, 5), (ColumnasDeLaGrilla.Todas.Cuantas, ColumnasDeLaGrilla.Todas.DesdeElDebito));
        var pocas = ColumnasDeLaGrilla.De(new HashSet<string> { Tercero }, DetalleOculto);
        Assert.Equal((6, 3), (pocas.Cuantas, pocas.DesdeElDebito));
        Assert.Equal(pocas, ColumnasDeLaGrilla.De(new HashSet<string> { Tercero }, DetalleOculto));
    }

    [Fact]
    public void Los_tamanos_tienen_extremos()
    {
        Assert.Null(Vecino("muy-pequeno", -1));
        Assert.Null(Vecino("muy-grande", 1));
        Assert.Equal("grande", Vecino("cualquiera", 1));
        Assert.Equal(5, Tamanos.Count);
    }
}
