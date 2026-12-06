using IngenIA365ERP.Application.AjustesDeCartera;
using IngenIA365ERP.Application.Common.Integration.Adjustments;
using static IngenIA365ERP.Application.Common.Integration.Adjustments.MovimientosDeNotasDeAjuste;

namespace IngenIA365ERP.Application.Tests.AjustesDeCartera;

/// <summary>
/// Feature 035 (T033; FR-018): cómo los libros de créditos y cuentas reconocen y nombran el movimiento de una nota de ajuste sin leer sus tablas: la operación
/// pagó con el medio de la clase <c>Adjustment</c> y la referencia del medio es el número de la nota; su reverso cita esa operación. Y el producto que muestra
/// el informe «Ajustes de cartera».
/// </summary>
public class MovimientosDeNotasDeAjusteTests
{
    private static readonly IReadOnlyDictionary<long, OperacionConMedio> SinOriginales = new Dictionary<long, OperacionConMedio>();

    [Fact]
    public void La_operacion_pagada_con_el_medio_de_la_nota_es_de_la_nota()
    {
        var notas = Notas([new OperacionConMedio(1, ClaseDelMedio, " AJ-000012 ", null)], SinOriginales);
        Assert.Equal(new NotaDeLaOperacion("AJ-000012", Anulacion: false), notas[1]);
    }

    [Theory]
    [InlineData("Cash", "AJ-000012")]
    [InlineData("InternalOffset", "AJ-000012")]
    [InlineData(ClaseDelMedio, null)]
    [InlineData(ClaseDelMedio, "  ")]
    [InlineData(null, "AJ-000012")]
    public void Otro_medio_o_sin_referencia_no_es_de_una_nota(string? clase, string? referencia) =>
        Assert.Empty(Notas([new OperacionConMedio(1, clase, referencia, null)], SinOriginales));

    [Fact]
    public void El_reverso_de_la_operacion_de_una_nota_es_su_anulacion()
    {
        var original = new OperacionConMedio(1, ClaseDelMedio, "AJ-000012", null);
        // El reverso copia la clase del medio del pago; la referencia es la del recibo que anula, y la nota se lee de la operación original.
        var reverso = new OperacionConMedio(2, ClaseDelMedio, "RC-000099", 1);
        var notas = Notas([reverso], new Dictionary<long, OperacionConMedio> { [1] = original });
        Assert.Equal(new NotaDeLaOperacion("AJ-000012", Anulacion: true), notas[2]);
    }

    [Fact]
    public void El_reverso_de_un_pago_que_no_es_de_una_nota_no_se_marca()
    {
        var original = new OperacionConMedio(1, "Cash", "RC-000010", null);
        var reverso = new OperacionConMedio(2, ClaseDelMedio, "AJ-000012", 1);
        Assert.Empty(Notas([reverso], new Dictionary<long, OperacionConMedio> { [1] = original }));
    }

    [Fact]
    public void El_texto_lleva_el_numero_y_el_motivo()
    {
        Assert.Equal("Nota de ajuste AJ-000012 · Castigo de intereses", Texto(new NotaDeLaOperacion("AJ-000012", false), " Castigo de intereses "));
        Assert.Equal("Anulación de la nota de ajuste AJ-000012 · Castigo", Texto(new NotaDeLaOperacion("AJ-000012", true), "Castigo"));
        Assert.Equal("Nota de ajuste AJ-000012", Texto(new NotaDeLaOperacion("AJ-000012", false), null));
    }

    [Fact]
    public void Sin_motivo_muestra_la_justificacion_recortada()
    {
        Assert.Equal("Castigo", Motivo("Castigo", "Lo que sea"));
        Assert.Equal("Corrección del cargue", Motivo(null, "  Corrección del cargue  "));
        var larga = new string('x', LargoDeLaJustificacion + 30);
        var recortada = Motivo(" ", larga);
        Assert.Equal(LargoDeLaJustificacion, recortada.Length);
        Assert.EndsWith("…", recortada, StringComparison.Ordinal);
        Assert.Equal(string.Empty, Motivo(null, null));
    }

    [Fact]
    public async Task Los_textos_piden_los_motivos_una_sola_vez_y_sin_notas_no_consultan()
    {
        var puerto = new PuertoDePrueba(new Dictionary<string, string> { ["AJ-000012"] = "Castigo" });
        var textos = await TextosAsync(
            [
                new OperacionConMedio(1, ClaseDelMedio, "AJ-000012", null),
                new OperacionConMedio(2, ClaseDelMedio, "AJ-000012", null),
                new OperacionConMedio(3, ClaseDelMedio, "AJ-000013", null),
                new OperacionConMedio(4, "Cash", "RC-1", null),
            ],
            SinOriginales, puerto, CancellationToken.None);
        Assert.Equal("Nota de ajuste AJ-000012 · Castigo", textos[1]);
        Assert.Equal("Nota de ajuste AJ-000012 · Castigo", textos[2]);
        Assert.Equal("Nota de ajuste AJ-000013", textos[3]);
        Assert.False(textos.ContainsKey(4));
        Assert.Equal(1, puerto.Llamadas);
        Assert.Equal(new[] { "AJ-000012", "AJ-000013" }, puerto.Pedidos.Order(StringComparer.Ordinal).ToArray());

        var otro = new PuertoDePrueba(new Dictionary<string, string>());
        Assert.Empty(await TextosAsync([new OperacionConMedio(1, "Cash", "RC-1", null)], SinOriginales, otro, CancellationToken.None));
        Assert.Equal(0, otro.Llamadas);
    }

    [Theory]
    [InlineData("CR-000010", null, null, "CR-000010")]
    [InlineData("CR-000010", "FV-7", null, "CR-000010")]
    [InlineData(null, "FV-7", null, "FV-7")]
    [InlineData(null, null, "SOAT · SOAT moto", "SOAT · SOAT moto")]
    [InlineData("AP-000001", null, "SOAT · SOAT moto", "AP-000001 · SOAT · SOAT moto")]
    [InlineData(null, null, null, "")]
    public void El_producto_del_informe(string? numero, string? factura, string? concepto, string esperado) =>
        Assert.Equal(esperado, AdjustmentsReportQueryHandler.Producto(numero, factura, concepto));

    [Fact]
    public void La_vista_del_informe_pide_leer_ajustes_y_trae_datos_de_las_personas()
    {
        var vista = AdjustmentsReportQueryHandler.Vista;
        Assert.Equal("adjustments", vista.Key);
        Assert.True(vista.PersonalData);
        Assert.Equal(NotasDeAjuste.PermisoLeer, vista.RequiredPermission);
        Assert.Equal(AdjustmentsReportQueryHandler.Columnas.Count, AdjustmentsReportQueryHandler.Columnas.Select(c => c.Nombre).Distinct().Count());
        Assert.Equal("_nota", AdjustmentsReportQueryHandler.Columnas[^1].Clave);
    }

    private sealed class PuertoDePrueba(IReadOnlyDictionary<string, string> motivos) : INotasDeAjusteEnLosMovimientos
    {
        public int Llamadas { get; private set; }

        public List<string> Pedidos { get; } = [];

        public Task<IReadOnlyDictionary<string, string>> MotivosAsync(IReadOnlyCollection<string> numeros, CancellationToken ct)
        {
            Llamadas++;
            Pedidos.AddRange(numeros);
            return Task.FromResult<IReadOnlyDictionary<string, string>>(
                numeros.Where(motivos.ContainsKey).ToDictionary(n => n, n => motivos[n], StringComparer.Ordinal));
        }
    }
}
