using IngenIA365ERP.Shared.Services.Cartera;
using Xunit;

namespace IngenIA365ERP.Shared.Tests.Cartera;

/// <summary>
/// 2026-11-16 (pedido del dueño): los valores del estado de cuenta van sin símbolo de moneda y con o sin centavos según la preferencia del usuario;
/// el tamaño del texto se vuelve una clase conocida aunque llegue un valor desconocido.
/// </summary>
public class FormatoDelEstadoDeCuentaTests
{
    [Fact]
    public void Sin_centavos_y_sin_simbolo()
    {
        var texto = FormatoDelEstadoDeCuenta.Valor(1234567.89m, decimales: false);
        Assert.Equal("1,234,568", texto);
        Assert.DoesNotContain("$", texto);
        Assert.DoesNotContain("COP", texto);
    }

    [Fact]
    public void Con_centavos() => Assert.Equal("1,234,567.89", FormatoDelEstadoDeCuenta.Valor(1234567.89m, decimales: true));

    [Fact]
    public void Un_valor_que_no_aplica_es_raya() => Assert.Equal("—", FormatoDelEstadoDeCuenta.Valor((decimal?)null, decimales: true));

    [Theory]
    [InlineData("pequeno", "texto-estado-pequeno")]
    [InlineData("grande", "texto-estado-grande")]
    [InlineData("normal", "texto-estado-normal")]
    [InlineData("cualquiera", "texto-estado-normal")]
    [InlineData(null, "texto-estado-normal")]
    public void El_tamano_es_una_clase_conocida(string? tamano, string clase) => Assert.Equal(clase, FormatoDelEstadoDeCuenta.ClaseDeTamano(tamano));

    [Fact]
    public void Las_columnas_numericas_respetan_los_centavos()
    {
        var saldo = ColumnasDelEstadoDeCuenta.Todas.Single(c => c.Codigo == "saldo");
        var producto = new ProductoDelEstadoDeCuentaDto("Credito", Guid.NewGuid(), "C-1", "CONS · Consumo", "Crédito", "Deudor", "Vigente", null, null,
            null, 1500.5m, null, null, null, null, null, null, null, null, null, null, null, null, null, null, null, null, null, null, null, null, null,
            null, null, null);
        Assert.Equal("1,501", saldo.Valor(producto, false));
        Assert.Equal("1,500.50", saldo.Valor(producto, true));
    }

    /// <summary>2026-12-17: el texto del usuario cierra la impresión, sin volverse HTML, y los aportes pendientes entran a los conceptos y a su total.</summary>
    [Fact]
    public void La_impresion_cierra_con_el_texto_y_suma_los_aportes_pendientes()
    {
        var totales = new TotalesDelEstadoDeCuentaDto(1_000m, 1_200m, 0m, 0, 0m, 0m, ConceptoCapital: 1_000m) { ParaCancelarEnCreditos = 1_000m, AportesPendientes = 200m };
        var e = new EstadoDeCuentaDeLaPersonaDto(new PersonaDelEstadoDeCuentaDto(Guid.NewGuid(), "Ana Ejemplo", "1", null, null, true), new DateOnly(2026, 12, 17), [], totales, []);

        var html = IngenIA365ERP.Shared.Components.Cartera.ImpresosDelEstadoDeCuenta.EstadoDeCuenta(e, [], [], decimales: false, "Pague <b>hoy</b>");

        Assert.Equal(1_200m, totales.TotalDeConceptos);
        Assert.Contains("Cuotas de aportes pendientes", html);
        Assert.Contains("Pague &lt;b&gt;hoy&lt;/b&gt;</p></body>", html);
    }

    /// <summary>2026-12-17: una columna que no cabe en la hoja no se puede marcar, y al pasar a la hoja angosta salen las que sobran.</summary>
    [Fact]
    public void La_hoja_admite_solo_lo_que_cabe()
    {
        Assert.True(HojaDelEstadoDeCuenta.Ocupado(HojaDelEstadoDeCuenta.PorDefecto) <= HojaDelEstadoDeCuenta.AnchoVertical);
        Assert.False(HojaDelEstadoDeCuenta.Cabe("oficina", HojaDelEstadoDeCuenta.PorDefecto, HojaDelEstadoDeCuenta.Vertical));
        Assert.True(HojaDelEstadoDeCuenta.Cabe("oficina", HojaDelEstadoDeCuenta.PorDefecto, HojaDelEstadoDeCuenta.Horizontal));
        var todas = ColumnasDelEstadoDeCuenta.Todas.Select(c => c.Codigo).ToList();
        Assert.True(HojaDelEstadoDeCuenta.Ocupado(HojaDelEstadoDeCuenta.QueCaben(todas, HojaDelEstadoDeCuenta.Vertical)) <= HojaDelEstadoDeCuenta.AnchoVertical);
    }
}
