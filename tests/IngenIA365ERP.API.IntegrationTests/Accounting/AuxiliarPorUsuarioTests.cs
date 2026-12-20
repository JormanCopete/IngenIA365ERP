using System.Net;
using FluentAssertions;
using IngenIA365ERP.API.IntegrationTests.Identity;
using static IngenIA365ERP.API.IntegrationTests.Accounting.ContabilidadE2E;

namespace IngenIA365ERP.API.IntegrationTests.Accounting;

/// <summary>
/// Feature 037: el «Auxiliar por usuario y módulo» por HTTP contra las bases reales. Un comprobante manual (CNT) en la caja menor de un día
/// propio: aparece en su módulo y con su usuario, el saldo de la cuenta cuadra con el balance de prueba, excluir Contabilidad lo saca y el
/// bloque de referencia lo cuenta como «movido por los demás», las opciones listan quien lo registró, los tres archivos salen y un rango
/// mayor que el tope de la cooperativa se rechaza.
/// </summary>
[Collection(ContabilidadCollection.Nombre)]
public class AuxiliarPorUsuarioTests(CentralIdentityApiFixture fx)
{
    private static readonly DateOnly Dia = new(2026, 9, 12);
    private const string DelDia = "from=2026-09-12&to=2026-09-12";

    // La API omite lo que vale lo de fábrica: nivel 0 y clase «Detalle».
    private static int Nivel(System.Text.Json.JsonElement f) => f.TryGetProperty("nivel", out var n) ? n.GetInt32() : 0;
    private static string Clase(System.Text.Json.JsonElement f) => f.TryGetProperty("clase", out var c) ? c.GetString()! : "Detalle";

    [Fact]
    public async Task Lo_que_movio_la_caja_sale_por_modulo_y_usuario_y_cuadra_con_el_balance()
    {
        var ctx = await PrepararAsync(fx);
        using var http = fx.CreateClient();
        var admin = ctx.TokenAdmin;
        const decimal importe = 345_678m;

        var antes = await InformeAsync(http, admin, $"user-module-ledger?{DelDia}&accountFrom={CajaPrincipal}&groupBy=account,module");
        var netoAntes = antes.Totales is { } ta ? antes.Numero(ta, "Neto") : 0m;

        await ContabilizarAsync(http, admin, Dia, "Ajuste manual de la caja menor", new object[]
        {
            Linea(CajaPrincipal, ctx.SucursalPrincipal, importe, 0m, detalle: "Sobrante"),
            Linea(GastoAseo, ctx.SucursalPrincipal, 0m, importe, detalle: "Contrapartida"),
        });

        var despues = await InformeAsync(http, admin, $"user-module-ledger?{DelDia}&accountFrom={CajaPrincipal}&groupBy=account,module&summaries=true");
        despues.Numero(despues.Totales!.Value, "Neto").Should().Be(netoAntes + importe);
        var contabilidad = despues.Filas.Single(f => Tabla.Texto(f, 0) == "Contabilidad" && Nivel(f) == 1);
        despues.Numero(contabilidad, "Débitos").Should().BeGreaterThanOrEqualTo(importe);

        // La pantalla y las vistas guardadas de antes mandaban «summaries=1»: también se acepta.
        var conUno = await InformeAsync(http, admin, $"user-module-ledger?{DelDia}&accounts={CajaPrincipal}&groupBy=account,module&detail=summary&summaries=1");
        conUno.Numero(conUno.Totales!.Value, "Neto").Should().Be(netoAntes + importe);

        // El saldo final de la caja es el mismo que da el balance de prueba al mismo día.
        var cuenta = despues.Filas.First(f => Clase(f) == "Grupo" && Nivel(f) == 0);
        var balance = await InformeAsync(http, admin, $"trial-balance?{DelDia}&accountFrom={CajaPrincipal}");
        var filaBalance = balance.PorCodigo(CajaPrincipal);
        filaBalance.Should().NotBeNull();
        despues.Numero(cuenta, "Saldo").Should().Be(balance.Numero(filaBalance!.Value, "Saldo final"));

        // Detalle por comprobante, con usuario y saldo corrido.
        var detalle = await InformeAsync(http, admin, $"user-module-ledger?{DelDia}&accountFrom={CajaPrincipal}&groupBy=account&detail=voucher");
        detalle.Filas.Should().Contain(f => Clase(f) == "Detalle" && detalle.Texto(f, "Módulo") == "Contabilidad");
        detalle.Indice("Saldo").Should().BeGreaterThanOrEqualTo(0);

        // Fuera de Contabilidad: el comprobante no está y la referencia lo cuenta como movido por los demás.
        var fuera = await InformeAsync(http, admin, $"user-module-ledger?{DelDia}&accountFrom={CajaPrincipal}&modules=CNT&modulesMode=exclude&groupBy=user&detail=voucher");
        fuera.Columnas.Should().NotContain("Saldo", "con filtro de módulo el saldo no sale de lo filtrado");
        fuera.Filas.Should().NotContain(f => Clase(f) == "Detalle" && fuera.Texto(f, "Módulo") == "Contabilidad");

        // Las opciones listan a quien registró comprobantes ese día.
        var opciones = await GetAsync(http, admin, $"/api/reports/accounting/user-module-ledger/options?{DelDia}");
        opciones.GetProperty("usuarios").GetArrayLength().Should().BeGreaterThan(0);
        opciones.GetProperty("mesesMaximos").GetInt32().Should().Be(12);
        var usuario = opciones.GetProperty("usuarios")[0].GetProperty("valor").GetString()!;
        var deUno = await InformeAsync(http, admin, $"user-module-ledger?{DelDia}&accountFrom={CajaPrincipal}&users={Uri.EscapeDataString(usuario)}&groupBy=user");
        deUno.Filas.Should().OnlyContain(f => Nivel(f) == 0);

        foreach (var formato in new[] { "xlsx", "pdf", "docx" })
        {
            var archivo = await EnviarAsync(http, admin, HttpMethod.Get,
                $"/api/reports/accounting/user-module-ledger?{DelDia}&accountFrom={CajaPrincipal}&groupBy=account,user,module&detail=line&format={formato}", null);
            archivo.StatusCode.Should().Be(HttpStatusCode.OK, $"el {formato}: «{await archivo.Content.ReadAsStringAsync()}»");
            (await archivo.Content.ReadAsByteArrayAsync()).Length.Should().BeGreaterThan(500);
        }
    }

    [Fact]
    public async Task Un_rango_mayor_que_el_tope_de_la_cooperativa_se_rechaza()
    {
        var ctx = await PrepararAsync(fx);
        using var http = fx.CreateClient();

        var resp = await EnviarAsync(http, ctx.TokenAdmin, HttpMethod.Get, "/api/reports/accounting/user-module-ledger?from=2025-01-01&to=2026-09-30", null);

        resp.IsSuccessStatusCode.Should().BeFalse();
        (await CodigoDeErrorAsync(resp)).Should().Be("Accounting.Report.RangeTooLong");
    }
}
