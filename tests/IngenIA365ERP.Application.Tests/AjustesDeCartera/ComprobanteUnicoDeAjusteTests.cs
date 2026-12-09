using FluentAssertions;
using IngenIA365ERP.Application.Accounting.Ajustes;
using IngenIA365ERP.Domain.Lending.Parameters;
using Xunit;

namespace IngenIA365ERP.Application.Tests.AjustesDeCartera;

/// <summary>
/// 2026-12-08 (feature 035, entrega D): la nota en un solo comprobante. Al anular, el comprobante único se reversa entero si lo que traen los módulos al
/// anular espeja, cuenta por cuenta, lo que trajeron al aplicar; si no (una regla de la matriz cambió entre tanto), se arma uno nuevo. Esa decisión es
/// <see cref="NetoPorCuenta"/>, que se prueba aquí. (nuevo)
/// </summary>
public sealed class ComprobanteUnicoDeAjusteTests
{
    [Fact]
    public void El_neto_suma_por_cuenta_y_deja_fuera_las_que_quedan_en_cero()
    {
        var neto = ComprobanteUnicoDeAjuste.Neto([(1, 100m), (1, -40m), (2, 50m), (2, -50m), (3, -60m)]);

        neto.Valores.Should().BeEquivalentTo(new Dictionary<int, decimal> { [1] = 60m, [3] = -60m });
    }

    [Fact]
    public void Lo_que_traen_los_modulos_es_el_comprobante_menos_las_lineas_propias_de_la_nota()
    {
        // El comprobante único: dos líneas contables de la nota (cuenta 9) y lo del recibo y del crédito (cuentas 1 y 2).
        var comprobante = ComprobanteUnicoDeAjuste.Neto([(9, 300m), (1, -300m), (1, 300m), (2, -300m)]);
        var propias = ComprobanteUnicoDeAjuste.Neto([(9, 300m)]);

        comprobante.Restar(propias).Valores.Should().BeEquivalentTo(new Dictionary<int, decimal> { [2] = -300m });
    }

    [Fact]
    public void La_anulacion_espeja_si_cada_cuenta_suma_lo_contrario()
    {
        var aplicado = ComprobanteUnicoDeAjuste.Neto([(1, 300m), (2, -300m)]);

        aplicado.EsEspejoDe(ComprobanteUnicoDeAjuste.Neto([(1, -300m), (2, 300m)])).Should().BeTrue();
        aplicado.EsEspejoDe(ComprobanteUnicoDeAjuste.Neto([(1, -300m), (3, 300m)])).Should().BeFalse("la matriz llevó la anulación a otra cuenta");
        aplicado.EsEspejoDe(ComprobanteUnicoDeAjuste.Neto([(1, -200m), (2, 200m)])).Should().BeFalse("no anula el mismo valor");
        aplicado.EsEspejoDe(ComprobanteUnicoDeAjuste.Neto([(1, -300m), (2, 300m), (4, 10m), (5, -10m)])).Should().BeFalse("trae cuentas de más");
    }

    [Fact]
    public void Sin_nada_de_los_modulos_la_anulacion_vacia_espeja()
    {
        ComprobanteUnicoDeAjuste.Neto([]).EsEspejoDe(ComprobanteUnicoDeAjuste.Neto([])).Should().BeTrue();
    }

    [Fact]
    public void Los_dos_parametros_nuevos_estan_en_el_catalogo_con_su_defecto()
    {
        var catalogo = ParametrosDeCartera.Definiciones.ToDictionary(p => p.Clave);

        catalogo.Should().ContainKey(ParametrosDeCartera.AjustesUnSoloComprobante);
        catalogo[ParametrosDeCartera.AjustesUnSoloComprobante].DefectoSeguro.Should().Be("false", "de fábrica la nota sigue en dos comprobantes");
        catalogo.Should().ContainKey(ParametrosDeCartera.AjustesExigeSoporte);
        catalogo[ParametrosDeCartera.AjustesExigeSoporte].DefectoSeguro.Should().Be("true", "de fábrica el soporte se exige como antes");
    }
}
