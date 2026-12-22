using IngenIA365ERP.Application.Identity.Profile.Preferencias;
using IngenIA365ERP.Application.Lending.PersonStatement;
using IngenIA365ERP.Domain.Entities.Admin;
using IngenIA365ERP.Domain.Lending.PersonStatement;

namespace IngenIA365ERP.Application.Tests.Lending.PersonStatement;

public class TablaDelEstadoDeCuentaTests
{
    private static ProductoDelEstadoDeCuentaDto Credito(string numero, string rol = "Deudor") => new(
        "Credito", Guid.NewGuid(), numero, "VENTAASO · Ventas", "Crédito", rol, "Vigente", "Principal", new DateOnly(2026, 11, 12),
        302350m, 302350m, 310000m, 151175m, "Mensual", 2, 2, 0m, "Cuota fija", new DateOnly(2026, 11, 29), new DateOnly(2026, 11, 29), 151175m,
        new DateOnly(2026, 12, 29), 0, 2, 0, 0, 0, 0, 0m, 0m, 0m, 0m, 0m, null, null);

    private static ProductoDelEstadoDeCuentaDto Aportes() => new(
        "Cuenta", Guid.NewGuid(), "AP-1", "APORTES · Aportes", "Aportes", "Titular", "Activa", "Principal", new DateOnly(2020, 1, 1),
        null, 1_000_000m, null, null, null, null, null, null, null, null, null, null, null, null, null, null, null, null, null, null, null, null,
        null, null, 1_000_000m, null);

    private static EstadoDeCuentaDeLaPersonaDto Estado(params ProductoDelEstadoDeCuentaDto[] productos) => new(
        new PersonaDelEstadoDeCuentaDto(Guid.NewGuid(), "MANUEL CARDENAS", "16280096", "m@x.co", null, true), new DateOnly(2026, 11, 13), productos,
        new TotalesDelEstadoDeCuentaDto(302350m, 310000m, 0m, 0, 1_000_000m, 0m), []);

    [Fact]
    public void Cada_columna_del_catalogo_tiene_su_definicion_en_la_tabla()
    {
        Assert.Equal(ColumnasDelEstadoDeCuenta.Codigos.OrderBy(c => c), TablaDelEstadoDeCuenta.CodigosDefinidos.OrderBy(c => c));
    }

    [Fact]
    public void Sin_columnas_elegidas_salen_las_de_por_defecto_y_la_clase()
    {
        var tabla = TablaDelEstadoDeCuenta.Armar(Estado(Credito("CR-000001"), Aportes()), null);

        Assert.Equal(ColumnasDelEstadoDeCuenta.PorDefecto.Count + 1, tabla.Columnas.Count);
        Assert.Equal("Clase", tabla.Columnas[0].Nombre);
        Assert.Equal(2, tabla.Filas.Count);
        Assert.Equal("Crédito", tabla.Filas[0].Valores[0]);
        Assert.Equal("Aportes", tabla.Filas[1].Valores[0]);
    }

    [Fact]
    public void Las_columnas_salen_en_el_orden_del_catalogo_y_sin_desconocidas()
    {
        var tabla = TablaDelEstadoDeCuenta.Armar(Estado(Credito("CR-000001")), ["saldo", "inventada", "numero"]);

        Assert.Equal(["Clase", "Número", "Saldo"], tabla.Columnas.Select(c => c.Nombre));
        Assert.Equal(["Crédito", "CR-000001", (object?)302350m], tabla.Filas[0].Valores);
    }

    /// <summary>2026-12-21 (feature 039, B1): la referencia sale siempre: en su columna si la eligieron, y si no, junto al producto.</summary>
    [Fact]
    public void La_referencia_va_en_su_columna_o_junto_al_producto()
    {
        var e = Estado(Credito("CR-000001") with { Referencia = "ABC123 · 045 · DIC-2026" }, Aportes());

        var sin = TablaDelEstadoDeCuenta.Armar(e, ["producto", "numero"]);
        Assert.Equal(["Crédito", "VENTAASO · Ventas · ABC123 · 045 · DIC-2026", "CR-000001"], sin.Filas[0].Valores);
        Assert.Equal("APORTES · Aportes", sin.Filas[1].Valores[1]);

        var con = TablaDelEstadoDeCuenta.Armar(e, ["producto", "referencia"]);
        Assert.Equal(["Crédito", "VENTAASO · Ventas", "ABC123 · 045 · DIC-2026"], con.Filas[0].Valores);

        var hoja = DocumentoDelEstadoDeCuenta.Armar(e, ["producto", "numero"], conClase: false, decimales: false, horizontal: false, null, DateTimeOffset.UnixEpoch);
        Assert.Contains(hoja.Bloques.SelectMany(b => b.Filas), f => Equals(f.Valores[0], "VENTAASO · Ventas · ABC123 · 045 · DIC-2026"));
    }

    [Theory]
    [InlineData("[\"saldo\",\"numero\"]", true)]
    [InlineData("[]", true)]
    [InlineData("[\"saldo\",\"saldo\"]", false)]
    [InlineData("[\"inventada\"]", false)]
    [InlineData("no es json", false)]
    public void La_preferencia_de_columnas_solo_admite_codigos_del_catalogo(string valor, bool valida)
    {
        var validador = new SaveMyPreferencesCommandValidator();
        var r = validador.Validate(new SaveMyPreferencesCommand(new Dictionary<string, string?> { [UserSettingKeys.ColumnasEstadoDeCuenta] = valor }));
        Assert.Equal(valida, r.IsValid);
    }

    // ------------------------------------------------------------ 2026-12-17: el documento, la hoja y el texto --

    [Fact]
    public void El_documento_separa_creditos_codeudor_y_cuentas_y_destaca_el_total()
    {
        var e = Estado(Credito("CR-000001"), Credito("CR-000002"), Credito("CR-000003", "Codeudor"), Aportes() with { ParaCancelar = 90_000m, ValorVencido = 90_000m }) with
        {
            Totales = new TotalesDelEstadoDeCuentaDto(604_700m, 710_000m, 90_000m, 17, 1_000_000m, 0m, null, null, 604_700m, 15_300m, 0m, 0m, 0m)
            { ParaCancelarEnCreditos = 620_000m, AportesPendientes = 90_000m },
        };
        var d = DocumentoDelEstadoDeCuenta.Armar(e, ["producto", "numero", "paraCancelar", "cuota"], conClase: false, decimales: false, horizontal: false, "  Hola\r\nadiós ",
            DateTimeOffset.UnixEpoch);

        Assert.Equal(["Lo que debe por concepto", "Créditos", "Créditos como codeudor", "Aportes y ahorros"], d.Bloques.Select(b => b.Titulo));
        var destacado = Assert.Single(d.Encabezado, x => x.Destacado);
        Assert.Equal(("Total para cancelar", (object?)710_000m), (destacado.Etiqueta, destacado.Valor));
        Assert.Equal(["Total", (object?)710_000m], d.Bloques[0].Totales!.Valores);
        Assert.Contains(d.Bloques[0].Filas, f => Equals(f.Valores[0], "Cuotas de aportes pendientes") && Equals(f.Valores[1], 90_000m));
        // La cuota no se suma; el total para cancelar, sí. Una sola fila no lleva total.
        Assert.Equal(["Total (2)", null, (object?)620_000m, null], d.Bloques[1].Totales!.Valores);
        Assert.Null(d.Bloques[3].Totales);
        Assert.True(d.Bloques[3].Filas[0].Resaltada);
        Assert.Equal("Hola\nadiós", d.TextoFinal);
    }

    [Fact]
    public void En_la_hoja_salen_solo_las_columnas_que_caben()
    {
        var todas = ColumnasDelEstadoDeCuenta.Todas.Select(c => c.Codigo).ToList();
        var vertical = HojaDelEstadoDeCuenta.QueCaben(todas, horizontal: false);
        var horizontal = HojaDelEstadoDeCuenta.QueCaben(todas, horizontal: true);

        Assert.True(vertical.Sum(c => HojaDelEstadoDeCuenta.Anchos[c]) <= HojaDelEstadoDeCuenta.AnchoVertical);
        Assert.True(horizontal.Sum(c => HojaDelEstadoDeCuenta.Anchos[c]) <= HojaDelEstadoDeCuenta.AnchoHorizontal);
        Assert.True(horizontal.Count > vertical.Count);
        Assert.Equal(HojaDelEstadoDeCuenta.PorDefecto.Order(), HojaDelEstadoDeCuenta.QueCaben(null, horizontal: false).Order());
        Assert.Equal(["numero", "saldo"], HojaDelEstadoDeCuenta.QueCaben(["saldo", "inventada", "numero"], horizontal: false));
    }

    [Theory]
    [InlineData(500, true)]
    [InlineData(501, false)]
    public void El_texto_admite_hasta_quinientos_caracteres(int largo, bool admitido)
    {
        Assert.Equal(admitido, DocumentoDelEstadoDeCuenta.TextoAdmitido(new string('a', largo)));
        Assert.Null(DocumentoDelEstadoDeCuenta.Texto("  \r\n "));
    }

    [Theory]
    [InlineData("vertical", true)]
    [InlineData("horizontal", true)]
    [InlineData("oficio", false)]
    public void La_preferencia_de_la_hoja_es_vertical_u_horizontal(string valor, bool valida)
    {
        var r = new SaveMyPreferencesCommandValidator().Validate(new SaveMyPreferencesCommand(new Dictionary<string, string?>
        {
            [UserSettingKeys.HojaEstadoDeCuenta] = valor, [UserSettingKeys.ColumnasHojaEstadoDeCuenta] = "[\"saldo\"]",
        }));
        Assert.Equal(valida, r.IsValid);
    }
}
