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
/// Feature 036 (T426): las ventanas de Mi caja y los otros modos del arqueo con el interruptor encendido, sobre la versión hecha con el kit. Comprueba
/// lo mismo que <see cref="VentanasDeMiCajaRecorrido"/> en lo que la pantalla manda (medio, valor, motivo, destino, custodio y clave de la operación),
/// con las mismas respuestas simuladas, y tres cosas de la versión nueva: «Reclasificar un medio» no trae el motivo del movimiento anterior, la caja
/// de otro cajero se ve y no se elige, y el cierre ciego no deja deducir el efectivo. No escribe nada en el servidor.
/// </summary>
[Collection(ColeccionDeNavegador.Nombre)]
public sealed class VentanasDeMiCajaConElKitRecorrido(ProductoCompleto producto, ITestOutputHelper salida) : RecorridoDeMiCaja(producto, salida, "ventanas-de-mi-caja-kit")
{
    private ILocator Motivo => Campo(Dialogo, "Motivo").Locator("input");

    private ILocator Valor => Dialogo.Locator(".kit-campo input[data-valor]");

    [Fact]
    public Task Con_el_kit_reclasificar_mover_recibir_y_devolver() => EncendidaAsync(MoverAsync);

    [Fact]
    public Task Con_el_kit_el_destino_del_efectivo_el_sorpresivo_y_la_correccion() => EncendidaAsync(ArquearAsync);

    [Fact]
    public Task Con_el_kit_la_caja_de_otro_no_se_elige_y_el_cierre_ciego_no_dice_el_efectivo() => EncendidaAsync(OcultarAsync);

    [Fact]
    public Task Con_el_kit_los_puntos_de_venta_y_pedir_reabrir_una_caja_cerrada() => EncendidaAsync(PanelesAsync);

    private async Task EncendidaAsync(Func<Task> recorrer)
    {
        var coop = await PilotoDeCartera.DeLasSesionesAsync(Producto);
        await VentanasDelUsuarioAsync(coop.Token, "[\"sesiones-de-caja\"]");
        try
        {
            await recorrer();
        }
        finally
        {
            await VentanasDelUsuarioAsync(coop.Token, "[]");
        }
    }

    private async Task MoverAsync()
    {
        var tiempos = new Tiempos("ventanas-de-mi-caja-kit");
        await EntrarEnMiCajaAsync();
        await IrAsync("/recaudo/sesiones");
        await Expect(Contenido.Locator("h1")).ToHaveTextAsync("Mi caja");
        await ListaAsync();
        await Expect(Contenido).ToContainTextAsync("CAJA2 · Ana le entregó 50.000 (E-1)");
        await Expect(Contenido).ToContainTextAsync("Entregó 20.000 a CAJA3 · Luis (E-2): por recibir");
        await CapturaAsync("mi-caja-con-entregas", Contenido.Locator(".caja-resumen"), Contenido.Locator("table.data-grid td:nth-child(2)"));

        // ---- Reclasificar: pide la aprobación de otra persona, se cancela y se repite ----
        var pideAprobacion = true;
        await ResponderAsync("POST", "/reclassifications", () => pideAprobacion
            ? (428, new { code = "Approvals.PresenceRequired", message = "Pida la aprobación.", data = new { approvalRequestPublicId = Guid.NewGuid(), contentSha256 = "abc" } })
            : (200, Movimiento("RC-1", 5, 10000m)));
        await AbrirMidiendoAsync(tiempos, "Reclasificar un medio", "Reclasificar un medio");
        var dialogo = await DialogoAbiertoAsync("Reclasificar un medio");
        await CapturaDeAsync(dialogo, "reclasificar");
        await BotonAsync(dialogo, "Reclasificar");
        await AvisoAsync("Escriba el motivo.");
        Enviados.Should().BeEmpty("sin motivo no se manda nada");
        await Valor.FillAsync("10000");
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
        var medios = Enviados.Select(e => (Desde: (string)e.Cuerpo["fromMeansPublicId"]!, Hacia: (string)e.Cuerpo["toMeansPublicId"]!)).ToList();
        medios.Should().HaveCount(2);
        medios[0].Desde.Should().NotBe(medios[0].Hacia, "viene desde el primer medio hacia el segundo");
        Enviados[1].Cuerpo["amount"]!.GetValue<decimal>().Should().Be(10000m);
        ((string)Enviados[1].Cuerpo["reason"]!).Should().Be("Se cobró con tarjeta");
        Enviados[1].Clave.Should().Be(Enviados[0].Clave, "la repetición va con la misma clave");
        await ListaAsync();

        // ---- Movimiento de efectivo: a la caja principal con un solo valor ----
        await ResponderAsync("POST", "/movements", () => (200, Movimiento("MC-1", 11, 30000m)));
        await AbrirMidiendoAsync(tiempos, "Movimiento de efectivo", "Movimiento de efectivo");
        dialogo = await DialogoAbiertoAsync("Movimiento de efectivo");
        (await OpcionesAsync(dialogo, "Movimiento")).Should().Equal("Entregar a la caja principal (CAJA2 · Ana)",
            "Llevar a la caja fuerte", "Sacar de la caja fuerte", "Pasar a otra caja");
        await Expect(dialogo).ToContainTextAsync("Saldo de la caja fuerte: 900.000");
        await CapturaDeAsync(dialogo, "movimiento");
        await BotonAsync(dialogo, "Registrar");
        await AvisoAsync("Escriba el motivo.");
        await Motivo.FillAsync("Entrega de la tarde");
        await BotonAsync(dialogo, "Registrar");
        await AvisoAsync("Escriba el valor que entrega.");
        // El punto es siempre decimal: con «50.000» no se registra nada.
        var mandados = Enviados.Count;
        await Valor.FillAsync("50.000");
        await SinEntenderAsync(Valor, dialogo, "Registrar");
        Enviados.Should().HaveCount(mandados, "con un valor que no se entiende no se manda nada");
        await Valor.FillAsync("30000");
        await BotonAsync(dialogo, "Registrar");
        await AvisoAsync("Entrega MC-1 registrada: queda por recibir hasta que la otra caja la cuente y la confirme.");
        await AvisoAsync("Sin comprobante MC-1.");
        var enviado = Ultimo("/movements");
        ((int)enviado.Cuerpo["kind"]!, (string?)enviado.Cuerpo["counterpartSessionPublicId"], (decimal?)enviado.Cuerpo["total"]).Should().Be((4, Principal.ToString(), 30000m));
        ((string?)enviado.Cuerpo["reason"]).Should().Be("Entrega de la tarde");
        enviado.Cuerpo["denominations"]!.AsArray().Should().BeEmpty();
        enviado.Clave.Should().NotBe(Enviados[0].Clave, "un registro nuevo lleva una clave nueva");
        await ListaAsync();

        // ---- A la caja fuerte: billete por billete y con su custodio ----
        await BotonAsync(Contenido, "Movimiento de efectivo");
        dialogo = await DialogoAbiertoAsync("Movimiento de efectivo, otra vez");
        await Expect(Motivo).ToHaveValueAsync("");
        await ElegirAsync(dialogo, "Movimiento", "Llevar a la caja fuerte");
        await Expect(dialogo).ToContainTextAsync("Custodio que recibe");
        await CapturaDeAsync(dialogo, "movimiento-caja-fuerte");
        await ElegirAsync(dialogo, "Custodio que recibe", "custodio");
        await Motivo.FillAsync("Cierre de la mañana");
        await dialogo.Locator("tbody input[data-valor]").First.FillAsync("2");
        await BotonAsync(dialogo, "Registrar");
        await Expect(dialogo).ToBeHiddenAsync();
        enviado = Ultimo("/movements");
        ((int)enviado.Cuerpo["kind"]!, (string?)enviado.Cuerpo["secondCustodianUserPublicId"], (decimal?)enviado.Cuerpo["total"]).Should().Be((3, Custodio.ToString(), null));
        enviado.Cuerpo["denominations"]!.AsArray().Select(d => (int)d!["quantity"]!).Should().Equal(2);
        ((string?)enviado.Cuerpo["reason"]).Should().Be("Cierre de la mañana");
        await ListaAsync();

        // ---- «Reclasificar un medio» abre con el motivo en blanco aunque se haya escrito uno en la otra ventana ----
        await BotonAsync(Contenido, "Movimiento de efectivo");
        await DialogoAbiertoAsync("Movimiento de efectivo, para dejar un motivo escrito");
        await Motivo.FillAsync("Motivo que no se registró");
        await Motivo.BlurAsync();
        await CerrarConEscAsync("Esc en el movimiento de efectivo");
        await BotonAsync(Contenido, "Reclasificar un medio");
        await DialogoAbiertoAsync("Reclasificar un medio, otra vez");
        await Expect(Motivo).ToHaveValueAsync("");
        await CerrarConEscAsync("Esc al reclasificar");

        // ---- Recibir una entrega contando distinto: pide el motivo ----
        await ResponderAsync("POST", "/receive", () => (200, Movimiento("E-1", 12, 45000m)));
        await ResponderAsync("POST", "/return", () => (200, Movimiento("E-1", 13, 50000m)));
        await AbrirMidiendoAsync(tiempos, "Recibir", "Recibir la entrega");
        dialogo = await DialogoAbiertoAsync("Recibir la entrega");
        await CapturaDeAsync(dialogo, "recibir");
        await Valor.FillAsync("45000");
        await Valor.BlurAsync();
        await Expect(dialogo).ToContainTextAsync("Contó 45.000 y le entregaron 50.000: diferencia de 5.000.");
        await BotonAsync(dialogo, "Confirmar lo recibido");
        await AvisoAsync("Escriba el motivo de la diferencia.");
        await Motivo.FillAsync("Faltó un billete");
        await BotonAsync(dialogo, "Confirmar lo recibido");
        await AvisoAsync("Entrega recibida (E-1).");
        enviado = Ultimo("/receive");
        enviado.Ruta.Should().Contain($"/deliveries/{Recibida}/");
        ((decimal?)enviado.Cuerpo["total"], (string?)enviado.Cuerpo["reason"]).Should().Be((45000m, "Faltó un billete"));
        await ListaAsync();

        // ---- Devolverla, y retirar la propia ----
        await BotonAsync(Contenido, "Recibir");
        dialogo = await DialogoAbiertoAsync("Recibir, otra vez");
        await Expect(Valor).ToHaveValueAsync("50000");
        await BotonAsync(dialogo, "Devolver sin recibir");
        await Expect(dialogo.Locator(".e-dlg-header")).ToHaveTextAsync("Devolver la entrega");
        await BotonAsync(dialogo, "Devolver");
        await AvisoAsync("Escriba por qué se devuelve.");
        await Motivo.FillAsync("No era para esta caja");
        await BotonAsync(dialogo, "Devolver");
        await AvisoAsync("Entrega devuelta.");
        ((string?)Ultimo("/return").Cuerpo["reason"]).Should().Be("No era para esta caja");
        await ListaAsync();
        await AbrirMidiendoAsync(tiempos, "Retirar la entrega", "Retirar la entrega");
        dialogo = await DialogoAbiertoAsync("Retirar la entrega");
        await CapturaDeAsync(dialogo, "retirar");
        await CerrarConEscAsync("Esc al retirar la entrega");

        Enviados.Select(e => e.Clave).Distinct().Should().HaveCount(Enviados.Count - 1, "sólo la repetición de reclasificar comparte clave");
        SinErrores();
        tiempos.Guardar(Salida);
    }

    private async Task ArquearAsync()
    {
        var sesion = await EntrarEnMiCajaAsync();
        var id = (string)sesion["publicId"]!;
        var dia = Contenido.Locator(".zona-cargable > p.texto-apoyo").First;
        var titulo = Contenido.Locator("h1");

        // ---- Al cerrar: el efectivo va a la caja principal, o a la caja fuerte con su custodio ----
        await ResponderAsync("POST", $"/{id}/count", () => (422, new { code = "Receipts.Count.ReasonRequired", message = "Hay diferencia: diga qué pasó." }));
        await IrAsync($"/recaudo/sesiones/{id}/cierre");
        await Expect(titulo).ToHaveTextAsync("Arquear y cerrar mi caja");
        await ListaAsync();
        var contado = Contenido.Locator("section.caja-medio").First.Locator("input[data-valor]");
        await contado.FillAsync("500.000");
        await SinEntenderAsync(contado, Contenido, "Siguiente: revisar");
        await Expect(Contenido.Locator("ol.caja-pasos li.activo")).ToHaveTextAsync("1. Cuente");
        await CuadrarYRevisarAsync();
        await Expect(Campo(Contenido, "Al cerrar, el efectivo").Locator("input").First).ToHaveValueAsync(new Regex("caja principal"));
        await CapturaAsync("cierre-destino", dia);
        var confirmar = Pagina.Locator("#arqueo-confirmar");
        await ElegirAsync(Contenido, "Al cerrar, el efectivo", "caja fuerte");
        await Expect(confirmar).ToBeDisabledAsync();
        await ElegirAsync(Contenido, "Custodio que recibe", "custodio");
        await confirmar.ClickAsync();
        await AvisoAsync("Hay diferencia: diga qué pasó.");
        var enviado = Ultimo("/count").Cuerpo;
        enviado["means"]!.AsArray().Select(m => (decimal)m!["total"]!).Should().Equal(500000m, 0m);
        var salida = enviado.AsObject().Select(p => p.Value).OfType<JsonObject>().Single();
        salida["destination"]!.GetValue<int>().Should().Be(2);
        salida.ToJsonString().Should().Contain(Custodio.ToString(), "va el custodio que recibe");

        // ---- El arqueo sorpresivo: testigo y acta, sin destino del efectivo ----
        await IrAsync($"/recaudo/sesiones/{id}/cierre?modo=sorpresivo");
        await Expect(titulo).ToHaveTextAsync("Arqueo sorpresivo");
        await ListaAsync();
        await CuadrarYRevisarAsync();
        await Expect(Campo(Contenido, "Al cerrar, el efectivo")).ToHaveCountAsync(0);
        await Expect(Campo(Contenido, "Testigo (opcional)")).ToHaveCountAsync(1);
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
        await Expect(titulo).ToHaveTextAsync("Corregir el arqueo de mi caja");
        await ListaAsync();
        await Expect(Contenido.Locator("section.caja-medio").First).ToContainTextAsync("antes contó 480.000 · diferencia -20.000");
        await CapturaAsync("correccion-paso-1", dia);
        await BotonAsync(Contenido, "Siguiente: revisar");
        await Expect(Contenido).ToContainTextAsync("El efectivo que entregó al cerrar (480.000) todavía no lo recibe la caja principal");
        await Expect(confirmar).ToBeDisabledAsync();
        await CapturaAsync("correccion-paso-2", dia);
        // El botón se enciende mientras se escribe, sin salir del campo.
        await Contenido.Locator("textarea").FocusAsync();
        await Pagina.Keyboard.TypeAsync("  Conté mal  ");
        await Expect(confirmar).ToBeEnabledAsync();
        await confirmar.ClickAsync();
        await AvisoAsync("No se pudo corregir.");
        ((string?)Ultimo("/count-correction").Cuerpo["reason"]).Should().Be("Conté mal");

        SinErrores();
    }

    private async Task OcultarAsync()
    {
        var sesion = await EntrarEnMiCajaAsync();
        var id = (string)sesion["publicId"]!;
        var medios = sesion["means"]!.AsArray();
        object Esperado(int i, decimal valor) => new { paymentMeansPublicId = (string)medios[i]!["paymentMeansPublicId"]!, code = "M", @base = 0m, receipts = valor, voided = 0m,
            @in = 0m, @out = 0m, expected = valor };

        // ---- El cierre ciego del efectivo: ni lo esperado, ni la diferencia, ni un total que deje calcularlos ----
        await ResponderAsync("GET", "/expected", () => (200, new { sessionPublicId = id, hidden = false, means = new[] { Esperado(1, 1500.50m) }, total = (decimal?)null,
            cashWarnCapReached = false, cashHidden = true }));
        await IrAsync($"/recaudo/sesiones/{id}/cierre");
        await ListaAsync();
        await Expect(Contenido).ToContainTextAsync("Cierre ciego del efectivo");
        await Expect(Contenido.Locator("section.caja-medio").First).Not.ToContainTextAsync("Esperado");
        await BotonAsync(Contenido, "Siguiente: revisar");
        var resumen = Contenido.Locator("section[aria-label='Resumen del arqueo'] table");
        await Expect(resumen.Locator("tbody tr").First).ToContainTextAsync("se ve al cerrar");
        // Los centavos del otro medio se ven, en toda la columna.
        await Expect(resumen.Locator("tbody tr").Nth(1)).ToContainTextAsync("1.500,50");
        (await resumen.Locator("tfoot th").AllInnerTextsAsync()).Select(t => t.Trim()).Should().Equal("Total", "", "1.500,50", "");
        await CursorDentroDeAsync(".kit-campo", "Motivo de la diferencia en", "al llegar al paso 2 con un motivo que escribir");
        await CapturaAsync("cierre-ciego", Contenido.Locator(".zona-cargable > p.texto-apoyo").First);

        // ---- Abrir la caja: la de otro cajero se ve, dice de quién es y no se elige ----
        await Pagina.RouteAsync(new Regex("/api/receipts/sessions/current$"), r => r.FulfillAsync(new() { Status = 200, ContentType = "application/json", Body = "null" }));
        await Pagina.RouteAsync(new Regex(@"/api/receipts/(.*/)?cash-boxes(\?.*)?$"), async r =>
        {
            var respuesta = await r.FetchAsync();
            var cajas = JsonNode.Parse(await respuesta.TextAsync())!.AsArray();
            var ajena = cajas[0]!.DeepClone();
            ajena["publicId"] = Guid.NewGuid().ToString();
            ajena["code"] = "AJENA";
            ajena["openableByMe"] = false;
            ajena["cashierNames"] = new JsonArray("Luis");
            cajas.Add(ajena);
            await r.FulfillAsync(new() { Status = 200, ContentType = "application/json", Body = cajas.ToJsonString() });
        });
        await IrAsync("/recaudo/sesiones");
        await ListaAsync();
        var caja = Campo(Contenido.Locator(".caja-apertura"), "La caja donde va a recibir").Locator("input").First;
        var elegida = await caja.InputValueAsync();
        elegida.Should().NotBeEmpty("viene elegida la primera que se puede abrir").And.NotContain("AJENA");
        await Campo(Contenido.Locator(".caja-apertura"), "La caja donde va a recibir").Locator(".e-ddl").ClickAsync();
        var ajenaEnLaLista = Lista.Locator("li", new() { HasText = "AJENA" });
        await Expect(ajenaEnLaLista).ToContainTextAsync("Luis");
        await Expect(ajenaEnLaLista).ToHaveClassAsync(new Regex("e-disabled"));
        await ajenaEnLaLista.ClickAsync(new() { Force = true });
        await Expect(caja).ToHaveValueAsync(elegida);

        Enviados.Should().BeEmpty("este recorrido sólo mira");
        SinErrores();
    }

    private async Task PanelesAsync()
    {
        await EntrarEnMiCajaAsync();
        var cerrada = Guid.NewGuid();
        var solicitud = Guid.NewGuid();
        var pedida = false;
        var hora = DateTime.UtcNow;
        object Solicitud() => new { publicId = solicitud, sessionPublicId = cerrada, collectionPointCode = "P1", cashBoxCode = "CAJA9", cashierName = "Ana", businessDate = "2026-12-01",
            reason = "Faltó un recibo", requestedAt = hora, status = 1, canDecide = false };
        await ResponderAsync("GET", "/mine/closed", () => (200, new object[]
        {
            new { sessionPublicId = cerrada, cashBoxCode = "CAJA9", collectionPointCode = "P1", businessDate = "2026-12-01", status = 3, closedAt = hora, totalCounted = 120000m,
                totalDifference = -0.50m, canCorrect = false, canRequestReopening = !pedida, pendingDeliveryToMainBox = 80000m, lastRequest = pedida ? Solicitud() : null },
        }));
        await ResponderAsync("GET", "/points-of-sale", () => (200, new { applies = true, asOf = hora, points = new[]
        {
            new { point = new { sessionPublicId = Guid.NewGuid(), cashRegisterCode = "POS1", pointOfSaleName = "Almacén", cashierName = "Luis", openedAt = hora, salesCount = 3,
                salesTotal = 90000m, creditSalesTotal = 15000m, cashInRegister = 75000m, cashWithdrawn = 20000m,
                byMeans = new[] { new { paymentMeansPublicId = Guid.NewGuid(), code = "EF", name = "Efectivo", sold = 75000m } } }, pendingToReceive = 20000m },
        } }));
        await ResponderAsync("POST", "/reopen-requests", () => { pedida = true; return (200, Solicitud()); });
        await IrAsync("/recaudo/sesiones");
        await ListaAsync();

        // ---- Los puntos de venta de la oficina, sólo para ver ----
        var puntos = Contenido.Locator("section[aria-label='Puntos de venta abiertos']");
        var fila = puntos.Locator("tbody tr");
        await Expect(fila).ToHaveCountAsync(1);
        (await fila.Locator("td").AllInnerTextsAsync()).Select(t => Regex.Replace(t.Trim(), @"\s+", " ")).Where((_, i) => i != 2).Should()
            .Equal("POS1 · Almacén", "Luis", "3 · 90.000", "Efectivo: 75.000 A crédito: 15.000", "75.000", "20.000", "20.000");

        // ---- Pedir reabrir: el botón espera el motivo, lo manda y después queda la solicitud pendiente ----
        var cerradas = Contenido.Locator("section[aria-label='Mis cajas cerradas de hoy']");
        await Expect(cerradas.Locator("tbody tr")).ToContainTextAsync("120.000,00");
        await Expect(cerradas.Locator("tbody tr")).ToContainTextAsync("-0,50");
        await BotonAsync(cerradas, "Pedir reabrir");
        await Expect(cerradas).ToContainTextAsync("¿Por qué necesita reabrir la caja CAJA9?");
        await Expect(cerradas).ToContainTextAsync("La entrega de 80.000 a la caja principal se devuelve a su caja.");
        var enviar = cerradas.GetByRole(AriaRole.Button, new() { Name = "Enviar la solicitud" });
        await Expect(enviar).ToBeDisabledAsync();
        await cerradas.Locator("textarea").FocusAsync();
        await Pagina.Keyboard.TypeAsync(" Faltó un recibo ");
        await Expect(enviar).ToBeEnabledAsync();
        await enviar.ClickAsync();
        await AvisoAsync("Solicitud enviada");
        var enviado = Ultimo("/reopen-requests");
        enviado.Ruta.Should().Contain($"/sessions/{cerrada}/");
        ((string?)enviado.Cuerpo["reason"]).Should().Be("Faltó un recibo");
        enviado.Clave.Should().NotBeNullOrEmpty("toda escritura lleva su clave");
        await Expect(cerradas).ToContainTextAsync("Solicitud de reapertura: Pendiente");
        await Expect(cerradas.GetByRole(AriaRole.Button, new() { Name = "Retirar la solicitud" })).ToBeVisibleAsync();
        await Expect(cerradas.GetByRole(AriaRole.Button, new() { Name = "Pedir reabrir" })).ToHaveCountAsync(0);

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

    private async Task SinEntenderAsync(ILocator campo, ILocator zona, string boton)
    {
        await BotonAsync(zona, boton);
        await Expect(campo).ToHaveAttributeAsync("data-sin-entender", new Regex("."));
        await NoSeHizoNadaAsync(campo, (await campo.GetAttributeAsync("data-sin-entender"))!, $"«{boton}»");
    }

    private ILocator Lista => Pagina.Locator(".e-ddl.e-popup-open");

    private static ILocator Campo(ILocator zona, string texto) => zona.Locator(".kit-campo", new() { HasText = texto });

    /// <summary>El campo por su rótulo: «Movimiento» no debe tomar otro campo que sólo lo mencione.</summary>
    private static ILocator PorRotulo(ILocator zona, string rotulo) =>
        zona.Locator(".kit-campo").Filter(new() { Has = zona.Page.Locator("label", new() { HasTextRegex = new Regex($"^{Regex.Escape(rotulo)}\\*?$") }) });

    private async Task ElegirAsync(ILocator zona, string rotulo, string opcion)
    {
        await PorRotulo(zona, rotulo).Locator(".e-ddl").ClickAsync();
        await Lista.Locator("li", new() { HasText = opcion }).First.ClickAsync();
        await Expect(Lista).ToHaveCountAsync(0);
    }

    private async Task<IReadOnlyList<string>> OpcionesAsync(ILocator zona, string rotulo)
    {
        await PorRotulo(zona, rotulo).Locator(".e-ddl").ClickAsync();
        await Expect(Lista.Locator("li").First).ToBeVisibleAsync();
        var opciones = await Lista.Locator("li").AllInnerTextsAsync();
        // Se cierra eligiendo la que ya estaba.
        await Lista.Locator("li").First.ClickAsync();
        await Expect(Lista).ToHaveCountAsync(0);
        return opciones.Select(o => o.Trim()).ToList();
    }
}
