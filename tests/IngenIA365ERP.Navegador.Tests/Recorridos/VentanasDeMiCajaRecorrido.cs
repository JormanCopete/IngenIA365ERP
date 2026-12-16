using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using IngenIA365ERP.Navegador.Tests.Infraestructura;
using IngenIA365ERP.Navegador.Tests.Siembra;
using Microsoft.Playwright;
using Xunit.Abstractions;
using static Microsoft.Playwright.Assertions;

namespace IngenIA365ERP.Navegador.Tests.Recorridos;

/// <summary>
/// Las ventanas de Mi caja y los otros modos del arqueo, que <see cref="SesionesDeCajaRecorrido"/> no abre: reclasificar un medio, mover
/// efectivo, recibir y devolver una entrega, elegir a dónde va el efectivo al cerrar, el arqueo sorpresivo y la corrección (T425). La caja
/// del piloto es una sola y no tiene con quién intercambiar: los destinos, las entregas y lo que contesta cada registro los pone el
/// recorrido, que comprueba lo que la pantalla manda. No escribe nada en el servidor.
/// </summary>
[Collection(ColeccionDeNavegador.Nombre)]
public sealed class VentanasDeMiCajaRecorrido(ProductoCompleto producto, ITestOutputHelper salida) : Recorrido(producto, salida, "ventanas-de-mi-caja")
{
    private readonly List<(string Ruta, JsonNode Cuerpo, string Clave)> _enviados = [];
    private readonly Guid _principal = Guid.NewGuid(), _custodio = Guid.NewGuid(), _recibida = Guid.NewGuid();

    private ILocator Contenido => Pagina.Locator(".erp-content");

    private ILocator Motivo => Dialogo.Locator("label.campo", new() { HasText = "Motivo" }).Locator("input");

    [Fact]
    public async Task Reclasificar_mover_recibir_y_devolver()
    {
        await EntrarEnMiCajaAsync();
        await IrAsync("/recaudo/sesiones");
        await ListaAsync();
        await Expect(Contenido).ToContainTextAsync("CAJA2 · Ana le entregó 50.000 (E-1)");
        await Expect(Contenido).ToContainTextAsync("Entregó 20.000 a CAJA3 · Luis (E-2): por recibir");
        await CapturaAsync("mi-caja-con-entregas", Contenido.Locator(".caja-resumen"), Contenido.Locator("table.data-grid td:nth-child(2)"));

        // ---- Reclasificar: pide la aprobación de otra persona, se cancela y se repite ----
        var pideAprobacion = true;
        await ResponderAsync("POST", "/reclassifications", () => pideAprobacion
            ? (428, new { code = "Approvals.PresenceRequired", message = "Pida la aprobación.", data = new { approvalRequestPublicId = Guid.NewGuid(), contentSha256 = "abc" } })
            : (200, Movimiento("RC-1", 5, 10000m)));
        await BotonAsync(Contenido, "Reclasificar un medio");
        var dialogo = await DialogoAbiertoAsync("Reclasificar un medio");
        await CapturaDeAsync(dialogo, "reclasificar");
        await BotonAsync(dialogo, "Reclasificar");
        await AvisoAsync("Escriba el motivo.");
        _enviados.Should().BeEmpty("sin motivo no se manda nada");
        await dialogo.Locator("input[data-valor]").FillAsync("10000");
        await Motivo.FillAsync("Se cobró con tarjeta");
        await BotonAsync(dialogo, "Reclasificar");
        await Expect(dialogo).ToContainTextAsync("Reclasificar 10.000");
        await ListaAsync();
        await CapturaDeAsync(dialogo, "reclasificar-aprobacion");
        await Expect(dialogo.Locator(".e-footer-content").GetByRole(AriaRole.Button, new() { Name = "Reclasificar" })).ToBeDisabledAsync();
        await BotonAsync(dialogo.Locator(".info-card"), "Cancelar");
        pideAprobacion = false;
        await BotonAsync(dialogo, "Reclasificar");
        await AvisoAsync("Medio reclasificado.");
        var medios = _enviados.Select(e => (Desde: (string)e.Cuerpo["fromMeansPublicId"]!, Hacia: (string)e.Cuerpo["toMeansPublicId"]!)).ToList();
        medios.Should().HaveCount(2);
        medios[0].Desde.Should().NotBe(medios[0].Hacia, "viene desde el primer medio hacia el segundo");
        _enviados[1].Cuerpo["amount"]!.GetValue<decimal>().Should().Be(10000m);
        ((string)_enviados[1].Cuerpo["reason"]!).Should().Be("Se cobró con tarjeta");
        _enviados[1].Clave.Should().Be(_enviados[0].Clave, "la repetición va con la misma clave");
        await ListaAsync();

        // ---- Movimiento de efectivo: a la caja principal con un solo valor ----
        await ResponderAsync("POST", "/movements", () => (200, Movimiento("MC-1", 11, 30000m)));
        await BotonAsync(Contenido, "Movimiento de efectivo");
        dialogo = await DialogoAbiertoAsync("Movimiento de efectivo");
        var opcion = dialogo.Locator("select").First;
        (await opcion.Locator("option").AllInnerTextsAsync()).Should().Equal("Entregar a la caja principal (CAJA2 · Ana)",
            "Llevar a la caja fuerte", "Sacar de la caja fuerte", "Pasar a otra caja");
        await Expect(dialogo).ToContainTextAsync("Saldo de la caja fuerte: 900.000");
        await CapturaDeAsync(dialogo, "movimiento");
        await BotonAsync(dialogo, "Registrar");
        await AvisoAsync("Escriba el motivo.");
        await Motivo.FillAsync("Entrega de la tarde");
        await BotonAsync(dialogo, "Registrar");
        await AvisoAsync("Escriba el valor que entrega.");
        await dialogo.Locator("input[data-valor]").FillAsync("30000");
        await BotonAsync(dialogo, "Registrar");
        await AvisoAsync("Entrega MC-1 registrada: queda por recibir hasta que la otra caja la cuente y la confirme.");
        await AvisoAsync("Sin comprobante MC-1.");
        var enviado = Ultimo("/movements");
        ((int)enviado.Cuerpo["kind"]!, (string?)enviado.Cuerpo["counterpartSessionPublicId"], (decimal?)enviado.Cuerpo["total"]).Should().Be((4, _principal.ToString(), 30000m));
        enviado.Cuerpo["denominations"]!.AsArray().Should().BeEmpty();
        enviado.Clave.Should().NotBe(_enviados[0].Clave, "un registro nuevo lleva una clave nueva");
        await ListaAsync();

        // ---- A la caja fuerte: billete por billete y con su custodio ----
        await BotonAsync(Contenido, "Movimiento de efectivo");
        dialogo = await DialogoAbiertoAsync("Movimiento de efectivo, otra vez");
        await Expect(Motivo).ToHaveValueAsync("");
        await opcion.SelectOptionAsync("llevar");
        await Expect(dialogo).ToContainTextAsync("Custodio que recibe *");
        await CapturaDeAsync(dialogo, "movimiento-caja-fuerte");
        await dialogo.Locator("select").Nth(1).SelectOptionAsync(_custodio.ToString());
        await Motivo.FillAsync("Cierre de la mañana");
        await dialogo.Locator("input[type=number]").First.FillAsync("2");
        await BotonAsync(dialogo, "Registrar");
        await Expect(dialogo).ToBeHiddenAsync();
        enviado = Ultimo("/movements");
        ((int)enviado.Cuerpo["kind"]!, (string?)enviado.Cuerpo["secondCustodianUserPublicId"], (decimal?)enviado.Cuerpo["total"]).Should().Be((3, _custodio.ToString(), null));
        enviado.Cuerpo["denominations"]!.AsArray().Select(d => (int)d!["quantity"]!).Should().Equal(2);
        await ListaAsync();

        // ---- Recibir una entrega contando distinto: pide el motivo ----
        await ResponderAsync("POST", "/receive", () => (200, Movimiento("E-1", 12, 45000m)));
        await ResponderAsync("POST", "/return", () => (200, Movimiento("E-1", 13, 50000m)));
        await BotonAsync(Contenido, "Recibir");
        dialogo = await DialogoAbiertoAsync("Recibir la entrega");
        await Expect(dialogo.Locator(".e-dlg-header")).ToHaveTextAsync("Recibir la entrega");
        await CapturaDeAsync(dialogo, "recibir");
        await dialogo.Locator("input[data-valor]").FillAsync("45000");
        await dialogo.Locator("input[data-valor]").BlurAsync();
        await Expect(dialogo).ToContainTextAsync("Contó 45.000 y le entregaron 50.000: diferencia de 5.000.");
        await BotonAsync(dialogo, "Confirmar lo recibido");
        await AvisoAsync("Escriba el motivo de la diferencia.");
        await Motivo.FillAsync("Faltó un billete");
        await BotonAsync(dialogo, "Confirmar lo recibido");
        await AvisoAsync("Entrega recibida (E-1).");
        enviado = Ultimo("/receive");
        enviado.Ruta.Should().Contain($"/deliveries/{_recibida}/");
        ((decimal?)enviado.Cuerpo["total"], (string?)enviado.Cuerpo["reason"]).Should().Be((45000m, "Faltó un billete"));
        await ListaAsync();

        // ---- Devolverla, y retirar la propia ----
        await BotonAsync(Contenido, "Recibir");
        dialogo = await DialogoAbiertoAsync("Recibir, otra vez");
        await Expect(dialogo.Locator("input[data-valor]")).ToHaveValueAsync(new Regex("^50.?000$"));
        await BotonAsync(dialogo, "Devolver sin recibir");
        await Expect(dialogo.Locator(".e-dlg-header")).ToHaveTextAsync("Devolver la entrega");
        await BotonAsync(dialogo, "Devolver");
        await AvisoAsync("Escriba por qué se devuelve.");
        await Motivo.FillAsync("No era para esta caja");
        await BotonAsync(dialogo, "Devolver");
        await AvisoAsync("Entrega devuelta.");
        ((string?)Ultimo("/return").Cuerpo["reason"]).Should().Be("No era para esta caja");
        await ListaAsync();
        await BotonAsync(Contenido, "Retirar la entrega");
        dialogo = await DialogoAbiertoAsync("Retirar la entrega");
        await Expect(dialogo.Locator(".e-dlg-header")).ToHaveTextAsync("Retirar la entrega");
        await CapturaDeAsync(dialogo, "retirar");
        await CerrarConEscAsync("Esc al retirar la entrega");

        _enviados.Select(e => e.Clave).Distinct().Should().HaveCount(_enviados.Count - 1, "sólo la repetición de reclasificar comparte clave");
        SinErrores();
    }

    [Fact]
    public async Task El_destino_del_efectivo_el_sorpresivo_y_la_correccion()
    {
        var sesion = await EntrarEnMiCajaAsync();
        var id = (string)sesion["publicId"]!;
        var dia = Contenido.Locator(".zona-cargable > p.texto-apoyo").First;

        // ---- Al cerrar: el efectivo va a la caja principal, o a la caja fuerte con su custodio ----
        await ResponderAsync("POST", $"/{id}/count", () => (422, new { code = "Receipts.Count.ReasonRequired", message = "Hay diferencia: diga qué pasó." }));
        await IrAsync($"/recaudo/sesiones/{id}/cierre");
        await ListaAsync();
        await Expect(Contenido.Locator("h3").First).ToHaveTextAsync("Arquear y cerrar mi caja");
        await CuadrarYRevisarAsync();
        var destino = Contenido.Locator("label.campo", new() { HasText = "Al cerrar, el efectivo" }).Locator("select");
        await Expect(destino).ToHaveValueAsync("1");
        await CapturaAsync("cierre-destino", dia);
        var confirmar = Pagina.Locator("#arqueo-confirmar");
        await destino.SelectOptionAsync("2");
        await Expect(confirmar).ToBeDisabledAsync();
        await Contenido.Locator("label.campo", new() { HasText = "Custodio que recibe" }).Locator("select").SelectOptionAsync(_custodio.ToString());
        await confirmar.ClickAsync();
        await AvisoAsync("Hay diferencia: diga qué pasó.");
        var enviado = Ultimo("/count").Cuerpo;
        enviado["means"]!.AsArray().Select(m => (decimal)m!["total"]!).Should().Equal(500000m, 0m);
        enviado.AsObject().Select(p => p.Value).OfType<JsonObject>().Single()["destination"]!.GetValue<int>().Should().Be(2);

        // ---- El arqueo sorpresivo: testigo y acta, sin destino del efectivo ----
        await IrAsync($"/recaudo/sesiones/{id}/cierre?modo=sorpresivo");
        await ListaAsync();
        await Expect(Contenido.Locator("h3").First).ToHaveTextAsync("Arqueo sorpresivo");
        await CuadrarYRevisarAsync();
        await Expect(destino).ToHaveCountAsync(0);
        await Expect(confirmar).ToHaveTextAsync("Registrar el arqueo");
        await CapturaAsync("sorpresivo", dia);

        // ---- Corregir el arqueo: abre con lo que se contó y pide el motivo ----
        var medios = sesion["means"]!.AsArray();
        await ResponderAsync("GET", "/count-correction", () => (200, new
        {
            session = sesion,
            correction = new { sessionPublicId = id, cashBoxCode = "C", collectionPointCode = "P", businessDate = sesion["businessDate"], status = 3, totalCounted = 480000m,
                totalDifference = -20000m, canCorrect = true, canRequestReopening = false, pendingDeliveryToMainBox = 480000m },
            means = medios.Select((m, i) => new { paymentMeansPublicId = m!["publicId"] ?? m["paymentMeansPublicId"], expected = i == 0 ? 500000m : 0m,
                counted = i == 0 ? 480000m : 0m, difference = i == 0 ? -20000m : 0m, reason = i == 0 ? "Faltó un billete" : null,
                denominations = Array.Empty<object>(), terminalBatches = Array.Empty<object>(), references = Array.Empty<object>() }).ToArray(),
        }));
        await ResponderAsync("POST", "/count-correction", () => (422, new { code = "X", message = "No se pudo corregir." }));
        await IrAsync($"/recaudo/sesiones/{id}/cierre?modo=correccion");
        await ListaAsync();
        await Expect(Contenido.Locator("h3").First).ToHaveTextAsync("Corregir el arqueo de mi caja");
        await Expect(Contenido.Locator("section.caja-medio").First).ToContainTextAsync("antes contó 480.000 · diferencia -20.000");
        await CapturaAsync("correccion-paso-1", dia);
        await BotonAsync(Contenido, "Siguiente: revisar");
        await Expect(Contenido).ToContainTextAsync("El efectivo que entregó al cerrar (480.000) todavía no lo recibe la caja principal");
        await Expect(confirmar).ToBeDisabledAsync();
        await CapturaAsync("correccion-paso-2", dia);
        await Contenido.Locator("textarea").FillAsync("  Conté mal  ");
        await confirmar.ClickAsync();
        await AvisoAsync("No se pudo corregir.");
        ((string?)Ultimo("/count-correction").Cuerpo["reason"]).Should().Be("Conté mal");

        SinErrores();
    }

    private async Task CuadrarYRevisarAsync()
    {
        var efectivo = Contenido.Locator("section.caja-medio").First;
        await efectivo.Locator("input[data-valor]").FillAsync("500000");
        await efectivo.Locator("input[data-valor]").BlurAsync();
        await Expect(efectivo).ToContainTextAsync("diferencia 0");
        await BotonAsync(Contenido, "Siguiente: revisar");
        await Expect(Contenido).ToContainTextAsync("La caja cuadra.");
        await ListaAsync();
    }

    /// <summary>Entra y deja puestas las respuestas que la caja del piloto no tiene; devuelve su sesión, como la manda el servidor.</summary>
    private async Task<JsonNode> EntrarEnMiCajaAsync()
    {
        var coop = await PilotoDeCartera.DeLasSesionesAsync(Producto);
        await EntrarAsync(coop.Administrador);
        using var http = Producto.Api.CreateClient();
        var sesion = JsonNode.Parse((await IngenIA365ERP.API.IntegrationTests.Accounting.ContabilidadE2E.GetAsync(http, coop.Token, "/api/receipts/sessions/current")).GetRawText())!;

        var hora = DateTime.UtcNow.ToString("O");
        await ResponderAsync("GET", "/cash-destinations", () => (200, new
        {
            mode = 2,
            mainCashBox = new { cashBoxPublicId = Guid.NewGuid(), cashBoxCode = "CAJA2", sessionPublicId = _principal, cashierName = "Ana", isThisSession = false },
            vault = new { vaultPublicId = Guid.NewGuid(), balance = 900000m, usable = true, requiresCustodian = true, isCustodian = false,
                custodians = new[] { new { userPublicId = _custodio, userName = "custodio", validFrom = "2026-01-01" } } },
        }));
        await ResponderAsync("GET", "/pending-deliveries", () => (200, new object[]
        {
            new { publicId = _recibida, number = "E-1", incoming = true, counterpart = "CAJA2 · Ana", amount = 50000m, denominations = Array.Empty<object>(), reason = "Base", movedAt = hora },
            new { publicId = Guid.NewGuid(), number = "E-2", incoming = false, counterpart = "CAJA3 · Luis", amount = 20000m, denominations = Array.Empty<object>(), reason = "Vueltas", movedAt = hora },
        }));
        await ResponderAsync("GET", "/cash-moves", () => (200, new object[]
        {
            new { publicId = Guid.NewGuid(), number = "M-1", kind = 3, description = "A la caja fuerte", amount = -100000m, reason = "Exceso", movedAt = hora },
            new { publicId = Guid.NewGuid(), number = "M-2", kind = 9, description = "Consignación anulada", amount = 15000m, counterpart = "Banco", reason = "Error", movedAt = hora },
        }));
        await Pagina.RouteAsync(new Regex(@"/cash-moves/[0-9a-f-]+/document$"), r => r.FulfillAsync(new()
        {
            Status = 404, ContentType = "application/json", Body = """{"code":"X","message":"Sin comprobante MC-1."}""",
        }));
        return sesion;
    }

    private static object Movimiento(string numero, int clase, decimal valor) =>
        new { publicId = Guid.NewGuid(), number = numero, kind = clase, amount = valor, reason = "x", movedAt = DateTime.UtcNow };

    /// <summary>Contesta por el servidor lo que termina en esa ruta y anota lo que la pantalla mandó.</summary>
    private Task ResponderAsync(string metodo, string finDeLaRuta, Func<(int Estado, object Cuerpo)> respuesta) =>
        Pagina.RouteAsync(new Regex("/api/receipts/.*" + Regex.Escape(finDeLaRuta) + "$"), async ruta =>
        {
            if (ruta.Request.Method != metodo) { await ruta.FallbackAsync(); return; }
            if (metodo != "GET")
                _enviados.Add((new Uri(ruta.Request.Url).AbsolutePath, JsonNode.Parse(ruta.Request.PostData!)!, ruta.Request.Headers["idempotency-key"]));
            var (estado, cuerpo) = respuesta();
            await ruta.FulfillAsync(new() { Status = estado, ContentType = "application/json", Body = JsonSerializer.Serialize(cuerpo) });
        });

    private (string Ruta, JsonNode Cuerpo, string Clave) Ultimo(string finDeLaRuta) => _enviados.Last(e => e.Ruta.EndsWith(finDeLaRuta, StringComparison.Ordinal));

    private static Task BotonAsync(ILocator zona, string texto) => zona.GetByRole(AriaRole.Button, new() { Name = texto, Exact = true }).First.ClickAsync();
}
