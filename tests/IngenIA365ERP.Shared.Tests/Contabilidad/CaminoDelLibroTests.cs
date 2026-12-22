using FluentAssertions;
using IngenIA365ERP.Shared.Services.Contabilidad;
using IngenIA365ERP.Shared.Services.Reportes;
using Xunit;

namespace IngenIA365ERP.Shared.Tests.Contabilidad;

/// <summary>
/// 2026-12-20: las migas del libro auxiliar dicen el nivel de cada paso y nunca muestran la clave cruda de un nodo; la posición va
/// en la dirección (nodo y, bajo un comprobante, de dónde se abrió), así Atrás sube un nivel y recargar no la pierde.
/// </summary>
public class CaminoDelLibroTests
{
    private static readonly Guid Ana = Guid.Parse("5a0d9b8e-1c2f-4e3a-9b7d-0123456789ab");

    [Fact]
    public void Una_cuenta_arma_sus_ancestros_por_la_longitud_del_codigo_con_su_nivel()
    {
        var migas = CaminoDelLibro.DesdeNodo("account:110505", "Clases");

        migas.Select(m => m.Texto).Should().Equal("Clases", "Clase 1", "Grupo 11", "Cuenta 1105", "Subcuenta 110505");
        migas.Select(m => m.Nodo).Should().Equal(null, "account:1", "account:11", "account:1105", "account:110505");
    }

    [Fact]
    public void Un_documento_cruce_cuelga_de_su_tercero_y_su_cuenta_sin_claves_crudas()
    {
        var migas = CaminoDelLibro.DesdeNodo($"document:11050501|{Ana}|FV|001", "Clases");

        migas.Select(m => m.Texto).Should().Equal("Clases", "Clase 1", "Grupo 11", "Cuenta 1105", "Subcuenta 110505", "Auxiliar 11050501", "Tercero", "Doc. cruce FV 001");
        migas[^2].Nodo.Should().Be($"person:11050501|{Ana}");
        migas.Should().NotContain(m => m.Texto.Contains(Ana.ToString()) || m.Texto.Contains('|'));
        CaminoDelLibro.DesdeNodo("document:4135|none|none|none", "Clases")[^1].Texto.Should().Be("Doc. cruce: sin documento");
        CaminoDelLibro.DesdeNodo("person:4135|none", "Clases")[^1].Texto.Should().Be("Tercero: sin tercero");
    }

    [Fact]
    public void Las_lineas_de_una_cuenta_y_un_comprobante_tienen_su_miga()
    {
        var lineas = CaminoDelLibro.DesdeNodo("entries:11050501", "Cuentas de movimiento");
        lineas.Select(m => m.Texto).Should().Equal("Cuentas de movimiento", "Clase 1", "Grupo 11", "Cuenta 1105", "Subcuenta 110505", "Auxiliar 11050501");
        lineas.Select(m => m.Nodo).Should().Equal(null, "account:1", "account:11", "account:1105", "account:110505", "entries:11050501");

        var id = Guid.NewGuid();
        var suelto = CaminoDelLibro.DesdeNodo($"voucher:{id}", "Clases");
        suelto.Select(m => m.Texto).Should().Equal("Clases", "Comprobante");

        var bajoDocumento = CaminoDelLibro.DesdeNodo($"voucher:{id}", "Clases", $"document:1105|{Ana}|FV|001");
        bajoDocumento.Select(m => m.Texto).Should().EndWith(["Tercero", "Doc. cruce FV 001", "Comprobante"]);
        bajoDocumento[^1].Nodo.Should().Be($"voucher:{id}");
    }

    [Fact]
    public void El_camino_del_servidor_pone_los_nombres_y_el_comprobante_cuelga_del_de_su_padre()
    {
        var pasos = new[]
        {
            new PasoDelCaminoDto("Clase", "1 Activo", "account:1"),
            new PasoDelCaminoDto("Cuenta", "1105 Caja", "account:1105"),
            new PasoDelCaminoDto("Tercero", "Ana Prueba (1000000001)", $"person:1105|{Ana}"),
        };
        var delTercero = CaminoDelLibro.DesdeServidor("Clases", pasos);
        delTercero.Select(m => m.Texto).Should().Equal("Clases", "Clase 1 Activo", "Cuenta 1105 Caja", "Tercero Ana Prueba (1000000001)");

        var comprobante = CaminoDelLibro.DesdeServidor("Clases", [new PasoDelCaminoDto("Comprobante", "CG-7 del 09/03/2026", "voucher:x")], delTercero);
        comprobante.Select(m => m.Texto).Should().Equal("Clases", "Clase 1 Activo", "Cuenta 1105 Caja", "Tercero Ana Prueba (1000000001)", "Comprobante CG-7 del 09/03/2026");
    }

    [Fact]
    public void La_direccion_guarda_filtros_nodo_y_padre_y_se_lee_de_vuelta()
    {
        var filtros = new FiltrosDeInformeModelo { From = new DateOnly(2026, 1, 1), To = new DateOnly(2026, 3, 31), ShowEntries = true, AccountFrom = "1105" };
        var nodo = $"document:1105|{Ana}|FV|001";

        var url = CaminoDelLibro.Url(filtros, "voucher:abc", nodo);

        url.Should().StartWith("/contabilidad/libro-auxiliar?");
        CaminoDelLibro.Parametro(url, "node").Should().Be("voucher:abc");
        CaminoDelLibro.Parametro(url, "parent").Should().Be(nodo);
        FiltrosDeInformeModelo.DesdeQuery(url).ShowEntries.Should().BeTrue();
        CaminoDelLibro.Url(new FiltrosDeInformeModelo(), null, "ignorado").Should().Be("/contabilidad/libro-auxiliar");
        CaminoDelLibro.Parametro("?from=2026-01-01", "node").Should().BeNull();
    }

    [Theory]
    [InlineData(false, false, "Clases")]
    [InlineData(true, false, "Cuentas de movimiento")]
    [InlineData(false, true, "Movimientos por cuenta")]
    public void La_raiz_dice_la_vista_elegida(bool soloMovimiento, bool porCuenta, string esperado) =>
        CaminoDelLibro.Raiz(new FiltrosDeInformeModelo { OnlyMovement = soloMovimiento, ShowEntries = porCuenta }).Should().Be(esperado);
}
