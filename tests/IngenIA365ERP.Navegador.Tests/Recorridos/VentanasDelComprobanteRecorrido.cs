using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using IngenIA365ERP.API.IntegrationTests.Accounting;
using IngenIA365ERP.Navegador.Tests.Infraestructura;
using IngenIA365ERP.Navegador.Tests.Siembra;
using Microsoft.Playwright;
using Xunit.Abstractions;
using static Microsoft.Playwright.Assertions;

namespace IngenIA365ERP.Navegador.Tests.Recorridos;

/// <summary>
/// El comprobante contable, lo que el recorrido de la etapa 1 (<see cref="ComprobanteRecorrido"/>) no abre: el borrador que se guarda solo, los saldos de
/// la línea, F7 y F8, la selección, los errores, los soportes, descartar, anular, la búsqueda con F2 en una ventana, la apertura, el egreso por legalizar y
/// la lista con sus filtros. Casi todo contra el servidor de la prueba, comprobando lo que la pantalla manda. Se grabó con las pantallas sin partir (T435).
/// </summary>
[Collection(ColeccionDeNavegador.Nombre)]
public sealed class VentanasDelComprobanteRecorrido(ProductoCompleto producto, ITestOutputHelper salida)
    : RecorridoDelComprobante(producto, salida, "ventanas-del-comprobante")
{
    private const string Borradores = "/documents/drafts(/[0-9a-f-]+)?$";

    [Fact]
    public async Task El_borrador_se_guarda_solo_y_cada_linea_muestra_sus_saldos()
    {
        var coop = await PilotoDelComprobante.PrepararAsync(Producto);
        await EntrarAsync(coop.Administrador);
        AnotarLoQueSePide();
        await IrAsync("/contabilidad/comprobantes/nuevo");
        await CursorEnAsync("#comprobante-descripcion", "al abrir el comprobante nuevo");
        await DigitarAsync("Abono de cartera", "descripción");
        await TeclaAsync("Enter");

        // ---- F7: los terceros con saldo en la cuenta de la línea ----
        await CursorEnCeldaAsync(1, Cuenta, "Enter en la descripción");
        await TeclaAsync("F7");
        await AvisoAsync("Elija una línea cuya cuenta exija tercero.");
        await ElegirAsync(PilotoDelComprobante.Cartera, PilotoDelComprobante.Cartera, "cuenta de la línea 1");
        await CursorEnCeldaAsync(1, Tercero, "Enter en una cuenta que exige tercero");
        await Expect(Saldos).ToContainTextAsync(new Regex(@"Saldo 420[.,]000[.,]00"));
        await TeclaAsync("F8");
        await AvisoAsync("Elija una línea cuya cuenta exija documento cruce y ya tenga tercero.");
        await TeclaAsync("F7");
        var terceros = await DialogoAbiertoAsync("F7");
        await Expect(terceros.Locator(".e-dlg-header")).ToContainTextAsync("Terceros con saldo en 14050501 Créditos de consumo");
        await Expect(terceros.Locator("tr.fila-elegible")).ToHaveCountAsync(2);
        await CapturaDeAsync(terceros, "f7-terceros", Fechas(terceros));
        await terceros.Locator("input[type=search]").FillAsync(PilotoDelComprobante.NombreDeUno);
        await BotonAsync(terceros, "Buscar");
        await Expect(terceros.Locator("tr.fila-elegible")).ToHaveCountAsync(1);
        await terceros.Locator("tr.fila-elegible").ClickAsync();
        await CursorEnCeldaAsync(1, Cruce, "al elegir el tercero en F7");
        await SeAsientaElCursorAsync("F7");
        await Expect(Celda(1, Tercero)).ToContainTextAsync(PilotoDelComprobante.DocumentoDeUno);
        await Expect(Saldos).ToContainTextAsync(new Regex(@"Saldo tercero 300[.,]000[.,]00"));

        // ---- F8: los documentos cruce del tercero; cancelar el saldo trae el valor ----
        await ListaAsync();
        await TeclaAsync("F8");
        var cruces = await DialogoAbiertoAsync("F8");
        await Expect(cruces.Locator("tr.fila-elegible")).ToHaveCountAsync(1);
        await CapturaDeAsync(cruces, "f8-documentos", Fechas(cruces));
        await BotonAsync(cruces, "Elegir y cancelar el saldo");
        await CursorEnCeldaAsync(1, Detalle, "al cancelar el saldo con F8");
        await SeAsientaElCursorAsync("F8");
        await Celda(1, Detalle).Locator("input").FocusAsync();
        await Expect(Celda(1, Cruce).Locator("select")).ToHaveValueAsync("FV");
        await Expect(Celda(1, Cruce).Locator("input")).ToHaveValueAsync("900");
        await Expect(Celda(1, Credito).Locator("input")).ToHaveValueAsync(new Regex(@"^300[.,]?000$"));
        await Expect(Saldos).ToContainTextAsync(new Regex(@"Saldo doc\. 300[.,]000[.,]00"));
        await Expect(Saldos).ToContainTextAsync(new Regex(@"Quedaría 120[.,]000[.,]00"));
        await DigitarAsync("Abono", "detalle de la línea 1");

        // ---- La línea siguiente repite el tercero (el detalle recién digitado, no); con un solo centro de costo, lo pone ----
        await TeclaAsync("Enter");
        await CursorEnCeldaAsync(2, Cuenta, "Enter en el detalle");
        await Expect(Celda(2, Tercero)).ToContainTextAsync(PilotoDelComprobante.DocumentoDeUno);
        await Expect(Celda(2, Detalle).Locator("input")).ToHaveValueAsync("");
        await ElegirAsync(ContabilidadE2E.GastoAseo, ContabilidadE2E.GastoAseo, "cuenta de la línea 2");
        await Expect(Celda(2, Centro).Locator("select")).ToHaveValueAsync(coop.CentroId.ToString());
        await TeclaAsync("F6");
        await Expect(Celda(2, Debito).Locator("input")).ToHaveValueAsync(new Regex(@"^300[.,]?000$"));
        await Expect(Pie).ToContainTextAsync("Cuadrado");
        await Expect(Pie).ToContainTextAsync("Sin guardar: F9 guarda el borrador");
        Cuantos("POST", Borradores).Should().Be(0, "antes del primer F9 sólo se valida");
        await ListaAsync();
        Cuantos("POST", "/documents/validate$").Should().BePositive();
        await CapturaAsync("linea-con-saldos", LoQueCambia);

        // ---- F9 crea el borrador ----
        await TeclaAsync("F9");
        await AvisoAsync("Borrador guardado. Desde ahora cada cambio se guarda solo.");
        await Pagina.WaitForURLAsync(new Regex("/contabilidad/comprobantes/[0-9a-f-]{36}$"));
        var borrador = Regex.Match(Pagina.Url, "[0-9a-f-]{36}$").Value;
        Cuantos("POST", Borradores).Should().Be(1);
        var creado = Ultimo("POST", Borradores).Cuerpo!;
        ((string?)creado["description"]).Should().Be("Abono de cartera");
        var lineas = creado["lines"]!.AsArray();
        lineas.Should().HaveCount(2);
        Linea(lineas[0]!).Should().Be((PilotoDelComprobante.Cartera, (Guid?)coop.Uno, "FV", "900", 0m, 300_000m, "Abono"));
        ((Guid?)lineas[0]!["branchPublicId"]).Should().Be(coop.Principal);
        ((string?)lineas[1]!["accountCode"]).Should().Be(ContabilidadE2E.GastoAseo);
        ((Guid?)lineas[1]!["costCenterPublicId"]).Should().Be(coop.CentroId);
        ((decimal)lineas[1]!["debit"]!).Should().Be(300_000m);

        // ---- Desde ahí cada cambio se guarda solo ----
        await Celda(2, Detalle).Locator("input").FillAsync("Aseo de la sede");
        await Celda(2, Detalle).Locator("input").BlurAsync();
        await EsperarAsync(() => Cuantos("PUT", Borradores) > 0, "el cambio se guarda solo");
        await Expect(Pie.Locator(".estado-guardado")).ToContainTextAsync(new Regex(@"Borrador guardado \d\d:\d\d:\d\d"));
        var guardado = Ultimo("PUT", Borradores);
        guardado.Ruta.Should().EndWith(borrador);
        ((string?)guardado.Cuerpo!["lines"]![1]!["detail"]).Should().Be("Aseo de la sede");

        // ---- Una línea con valor y sin cuenta: espera; F10 lo dice y lleva a ella ----
        await Celda(2, Detalle).Locator("input").FocusAsync();
        await TeclaAsync("F3");
        await CursorEnCeldaAsync(3, Cuenta, "F3");
        await Task.Delay(1000);
        await ListaAsync();
        var antes = Cuantos("PUT", Borradores);
        await ValorEnAsync(3, Debito, "5000");
        await TeclaAsync("Enter");
        await Expect(Pie.Locator(".estado-guardado")).ToHaveTextAsync("Falta la cuenta de la línea 3: se guarda al completarla");
        await Task.Delay(1500);
        Cuantos("PUT", Borradores).Should().Be(antes, "sin cuenta no se guarda");
        await TeclaAsync("F10");
        await AvisoAsync("La línea 3 no tiene cuenta: elíjala (F2) o quítela (Ctrl+Supr).");
        await CursorEnCeldaAsync(3, Cuenta, "F10 sin la cuenta de la línea 3");
        await TeclaAsync("Control+Delete");
        await Expect(Lineas).ToHaveCountAsync(2);

        // ---- Duplicar deja los valores por digitar, y F10 con errores los dice ----
        await ListaAsync();
        await Celda(1, Detalle).Locator("input").FocusAsync();
        await TeclaAsync("Control+d");
        await CursorEnCeldaAsync(2, Debito, "Ctrl+D");
        await Expect(Lineas).ToHaveCountAsync(3);
        await Expect(Celda(2, Tercero)).ToContainTextAsync(PilotoDelComprobante.DocumentoDeUno);
        await Expect(Celda(2, Credito).Locator("input")).ToHaveValueAsync("");
        await ListaAsync();
        await TeclaAsync("F10");
        await AvisoAsync("No se contabilizó:");
        await Expect(Pie.Locator(".lista-de-errores")).ToContainTextAsync("Línea 2");
        await CapturaAsync("errores", LoQueCambia);
        await Celda(1, Detalle).Locator("input").FocusAsync();
        await Expect(Lineas.Nth(0)).ToHaveClassAsync(new Regex("linea-activa"));
        await Pie.Locator("button", new() { HasText = "Línea 2" }).First.ClickAsync();
        await Expect(Lineas.Nth(1)).ToHaveClassAsync(new Regex("linea-activa"));

        // ---- Varias líneas: Shift+↑, el encabezado y quitar con confirmación ----
        await Celda(2, Detalle).Locator("input").FocusAsync();
        await TeclaAsync("Shift+ArrowUp");
        await CursorEnCeldaAsync(1, Detalle, "Shift+↑");
        await Expect(Pie).ToContainTextAsync("2 seleccionadas");
        await TeclaAsync("Control+Delete");
        var quitar = await DialogoAbiertoAsync("Ctrl+Supr con dos líneas");
        await Expect(quitar).ToContainTextAsync("Se quitan las 2 líneas seleccionadas.");
        await BotonAsync(quitar, "Cancelar");
        await Expect(Lineas).ToHaveCountAsync(3);
        await Contenido.Locator("table.grilla-lineas thead th").First.ClickAsync();
        await Expect(Pie).ToContainTextAsync("3 seleccionadas");
        // Hoy el «×» sólo sirve en la línea activa: en otra, al presionar, la fila de saldos cambia de sitio, el cursor vuelve a la línea de antes y no hay clic.
        await Celda(2, Detalle).Locator("input").FocusAsync();
        await Lineas.Nth(1).Locator("button[title^='Quitar (Ctrl']").ClickAsync();
        await Expect(Lineas).ToHaveCountAsync(2);
        await Expect(Pie).ToContainTextAsync("Cuadrado");

        // ---- El panel de saldos y la guía, que el equipo recuerda ----
        await ListaAsync();
        await BotonAsync(Contenido, "Panel de saldos");
        await BotonAsync(Contenido, "Pasos y ayuda");
        await Celda(1, Detalle).Locator("input").FocusAsync();
        await Expect(Contenido.Locator(".panel-saldos")).ToContainTextAsync("línea 1");
        await Expect(Contenido.Locator(".guia-del-comprobante")).ToContainTextAsync("Pasos");
        await CapturaAsync("saldos-y-ayuda", [.. LoQueCambia, Contenido.Locator(".panel-saldos .texto-tenue")]);

        // ---- Volver a abrirlo: las líneas, con las reglas de sus cuentas, y lo recordado ----
        await Task.Delay(1000);
        await ListaAsync();
        await IrAsync($"/contabilidad/comprobantes/{borrador}");
        await Expect(Lineas).ToHaveCountAsync(2);
        await Expect(Celda(1, Credito).Locator("input")).ToHaveValueAsync(new Regex(@"^300[.,]?000$"));
        await Expect(Celda(1, Cruce).Locator("input")).ToBeEnabledAsync();
        await Expect(Celda(2, Cruce).Locator("input")).ToBeDisabledAsync();
        await Expect(Contenido.Locator(".panel-saldos")).ToBeVisibleAsync();
        await BotonAsync(Contenido, "Panel de saldos");
        await BotonAsync(Contenido, "Pasos y ayuda");
        await Expect(Contenido.Locator(".guia-del-comprobante")).ToHaveCountAsync(0);

        // ---- Imprimir y Excel ----
        var pdf = await Pagina.RunAndWaitForDownloadAsync(() => TeclaAsync("Control+p"));
        pdf.SuggestedFilename.Should().EndWith(".pdf");
        Ultimo("GET", "/print$").Ruta.Should().Contain(borrador);
        var excel = await Pagina.RunAndWaitForDownloadAsync(() => BotonAsync(Contenido, "Excel"));
        excel.SuggestedFilename.Should().EndWith(".xlsx");

        // ---- Los soportes, y descartar un borrador que los tiene ----
        await BotonAsync(Pie, "Soportes");
        var soportes = await DialogoAbiertoAsync("Soportes");
        await Expect(soportes).ToContainTextAsync("Sin soportes.");
        await soportes.Locator("input[type=file]").First.SetInputFilesAsync(new FilePayload
        {
            Name = "soporte.txt", MimeType = "text/plain", Buffer = Encoding.UTF8.GetBytes("Soporte de la prueba"),
        });
        await Expect(soportes.Locator(".aviso-ok, .aviso-error").First).ToBeVisibleAsync();
        (await soportes.Locator(".aviso-error").AllInnerTextsAsync()).Should().BeEmpty("el soporte sube");
        await CerrarConEscAsync("Soportes");
        await BotonAsync(Pie, "Descartar borrador");
        var descartar = await DialogoAbiertoAsync("Descartar borrador");
        await BotonAsync(descartar, "Descartar");
        await Expect(Dialogo.Locator(".e-dlg-header")).ToContainTextAsync("El borrador tiene soportes");
        await Expect(Dialogo).ToContainTextAsync("Tiene 1 soporte; se borrarán y quedarán 90 días en la papelera.");
        Ultimo("DELETE", Borradores).Consulta.Should().BeEmpty("la primera vez no pide borrar los soportes");
        await BotonAsync(Dialogo, "Descartar y borrar soportes");
        await AvisoAsync("Borrador descartado.");
        await Pagina.WaitForURLAsync(new Regex("/contabilidad/borradores$"));
        Ultimo("DELETE", Borradores).Consulta.Should().Be("?deleteAttachments=true");

        SinErrores();
    }

    [Fact]
    public async Task Contabilizado_se_anula_con_su_motivo_y_lo_de_un_modulo_solo_se_consulta()
    {
        var coop = await PilotoDelComprobante.PrepararAsync(Producto);
        Guid comprobante;
        using (var http = Producto.Api.CreateClient())
        {
            comprobante = await ContabilidadE2E.ContabilizarAsync(http, coop.Token, DateOnly.FromDateTime(DateTime.Today), "Para anular",
            [
                ContabilidadE2E.Linea(ContabilidadE2E.GastoSeguros, coop.Principal, 80_000m, 0m),
                ContabilidadE2E.Linea(ContabilidadE2E.CajaNorte, coop.Principal, 0m, 80_000m),
            ]);
        }
        await EntrarAsync(coop.Administrador);
        AnotarLoQueSePide();

        // ---- Anular pide el motivo y lleva a la reversión ----
        await IrAsync($"/contabilidad/comprobantes/{comprobante}");
        await Expect(Contenido.Locator("h3").First).ToContainTextAsync("Comprobante CG-");
        var original = (await Contenido.Locator("h3").First.InnerTextAsync()).Replace("Comprobante ", "").Trim();
        await BotonAsync(Pie, "Anular (reversar)");
        var anular = await DialogoAbiertoAsync("Anular (reversar)");
        await Expect(anular.GetByRole(AriaRole.Button, new() { Name = "Reversar", Exact = true })).ToBeDisabledAsync();
        await CapturaDeAsync(anular, "anular");
        await Campo(anular, "Motivo").FillAsync("Documento repetido");
        await Campo(anular, "Motivo").BlurAsync();
        await BotonAsync(anular, "Reversar");
        await AvisoAsync("Reversado con el comprobante CG-");
        ((string?)Ultimo("POST", "/reverse$").Cuerpo!["reason"]).Should().Be("Documento repetido");
        await Expect(Contenido).ToContainTextAsync($"Reversa a {original}.");
        Regex.Match(Pagina.Url, "[0-9a-f-]{36}$").Value.Should().NotBe(comprobante.ToString());

        // ---- El original queda reversado y ya no se anula ----
        await ListaAsync();
        await Contenido.Locator("p.aviso-info a", new() { HasText = original }).ClickAsync();
        await Pagina.WaitForURLAsync(new Regex(comprobante.ToString()));
        await Expect(Contenido).ToContainTextAsync("Motivo: Documento repetido");
        await Expect(Contenido).ToContainTextAsync($"{original} · reversado");
        await Expect(Pie.GetByRole(AriaRole.Button, new() { Name = "Anular (reversar)" })).ToHaveCountAsync(0);

        // ---- El de otro módulo (simulado): se consulta y enlaza su origen, sin anular ----
        await Pagina.RouteAsync(new Regex($"/api/accounting/documents/{coop.Contabilizado}$"), async ruta =>
        {
            var respuesta = await ruta.FetchAsync();
            var cuerpo = JsonNode.Parse(await respuesta.TextAsync())!;
            cuerpo["origin"] = JsonNode.Parse($$"""{"module":"INV","moduleName":"Inventario","sourceType":"X","sourcePublicId":"{{Guid.NewGuid()}}","link":"/contabilidad/borradores"}""");
            await ruta.FulfillAsync(new() { Response = respuesta, Body = cuerpo.ToJsonString() });
        });
        await IrAsync($"/contabilidad/comprobantes/{coop.Contabilizado}");
        await Expect(Contenido).ToContainTextAsync("Lo generó Inventario: se consulta aquí y sólo se anula desde ese módulo.");
        await Expect(Pie.GetByRole(AriaRole.Button, new() { Name = "Anular (reversar)" })).ToHaveCountAsync(0);
        await Expect(Lineas).ToHaveCountAsync(3);
        await CapturaAsync("de-otro-modulo", [.. LoQueCambia, Contenido.Locator(".ventana-aviso"), Contenido.Locator("h3").First]);
        await BotonAsync(Contenido, "Ver en Inventario");
        await Pagina.WaitForURLAsync(new Regex("/contabilidad/borradores$"));

        SinErrores();
    }

    [Fact]
    public async Task F2_busca_en_una_ventana_y_la_apertura_se_edita_sin_cambiar_su_tipo()
    {
        var coop = await PilotoDelComprobante.ConVentanaF2Async(Producto);
        await EntrarAsync(coop.Administrador);
        AnotarLoQueSePide();

        // ---- El egreso de caja por legalizar (simulado) llega propuesto ----
        var egreso = Guid.NewGuid();
        await Pagina.RouteAsync(new Regex("/cash-disbursements/to-settle"), r => r.FulfillAsync(new()
        {
            Status = 200, ContentType = "application/json", Body = JsonSerializer.Serialize(new[] { new
            {
                publicId = egreso, number = "EC-7", date = "2026-01-02", conceptCode = "VAR", conceptName = "Gastos varios", beneficiaryPersonPublicId = coop.Uno,
                beneficiaryName = "TERCEROUNO Tercero", beneficiaryTaxId = PilotoDelComprobante.DocumentoDeUno, crossDocument = "EC-7", amount = 50000m, settled = 10000m,
                pending = 40000m, daysOpen = 3, reason = "Compra de aseo", accountCode = PilotoDelComprobante.Cartera, crossDocumentTypeCode = "FV", cashBoxName = "CAJA1",
            } }),
        }));
        await IrAsync($"/contabilidad/comprobantes/nuevo?legalizar={egreso}");
        await AvisoAsync("del egreso EC-7: complete el gasto, el IVA y las retenciones y contabilice.");
        await Expect(Contenido.Locator("#comprobante-descripcion")).ToHaveValueAsync("Legalización del egreso de caja EC-7 · Gastos varios · TERCEROUNO Tercero");
        await Expect(Lineas).ToHaveCountAsync(2);
        await Expect(Celda(1, Cuenta)).ToContainTextAsync(PilotoDelComprobante.Cartera);
        await Expect(Celda(1, Credito).Locator("input")).ToHaveValueAsync(new Regex(@"^40[.,]?000$"));
        await Expect(Celda(2, Detalle).Locator("input")).ToHaveValueAsync("Compra de aseo");

        // ---- F2 en el tipo ----
        await PonerCursorAsync("#comprobante-tipo");
        await TeclaAsync("F2");
        var ventana = await DialogoAbiertoAsync("F2 en el tipo");
        await Expect(ventana.Locator(".e-dlg-header")).ToContainTextAsync("Tipo de comprobante");
        await CapturaDeAsync(ventana, "f2-tipo");
        await DigitarAsync("CG", "filtro del tipo");
        await TeclaAsync("Enter");
        await CursorEnAsync("input[id^='datepicker']", "al elegir el tipo en la ventana");
        await SeAsientaElCursorAsync("F2 tipo");
        await Expect(Contenido.Locator("#comprobante-tipo")).ToHaveValueAsync("CG");

        // ---- En la cuenta se busca por nombre, en la ventana ----
        await Celda(2, Cuenta).Locator("input").FocusAsync();
        await CursorEnCeldaAsync(2, Cuenta, "foco en la cuenta de la línea 2");
        await TeclaAsync("F2");
        ventana = await DialogoAbiertoAsync("F2 en la cuenta");
        await Expect(ventana.Locator(".e-dlg-header")).ToContainTextAsync("Buscar cuenta · línea 2");
        await ElegirAsync("Aseo y", ContabilidadE2E.GastoAseo, "nombre de la cuenta en la ventana");
        await Expect(Celda(2, Cuenta)).ToContainTextAsync(ContabilidadE2E.GastoAseo);
        await Expect(Celda(2, Centro).Locator("select")).ToHaveValueAsync(coop.CentroId.ToString());

        // ---- F4 cambia el tercero; F2 en el centro y en la sucursal ----
        await ListaAsync();
        await TeclaAsync("F4");
        ventana = await DialogoAbiertoAsync("F4");
        await Expect(ventana.Locator(".e-dlg-header")).ToContainTextAsync("Buscar tercero · línea 2");
        await ElegirAsync(PilotoDelComprobante.DocumentoDeDos, PilotoDelComprobante.NombreDeDos, "documento del tercero en la ventana");
        await Expect(Celda(2, Tercero)).ToContainTextAsync(PilotoDelComprobante.DocumentoDeDos);
        await ListaAsync();
        await Celda(2, Centro).Locator("select").FocusAsync();
        await TeclaAsync("F2");
        ventana = await DialogoAbiertoAsync("F2 en el centro");
        await Expect(ventana.Locator("[role=option]")).ToHaveCountAsync(1);
        await TeclaAsync("Enter");
        await CursorEnCeldaAsync(2, Sucursal, "al elegir el centro en la ventana");
        await SeAsientaElCursorAsync("F2 centro");
        await Celda(2, Sucursal).Locator("select").FocusAsync();
        await TeclaAsync("F2");
        await DialogoAbiertoAsync("F2 en la sucursal");
        await DigitarAsync("Nor", "filtro de la sucursal");
        await TeclaAsync("Enter");
        await CursorEnCeldaAsync(2, Debito, "al elegir la sucursal en la ventana");
        await SeAsientaElCursorAsync("F2 sucursal");
        await Celda(2, Debito).Locator("input").FocusAsync();
        await Expect(Celda(2, Sucursal).Locator("select option:checked")).ToHaveTextAsync(PilotoDelComprobante.OtraSucursal);
        await TeclaAsync("F2");
        await AvisoAsync("F2 busca en Cuenta, Tercero, Doc. cruce, Centro y Sucursal");

        // ---- Un tercero que no existe se crea desde la línea y queda en ella ----
        await Celda(2, Tercero).Locator(".persona-chip button").ClickAsync();
        // La cuenta de aseo no exige tercero: sin él, la celda dice «—» y el alta se pide desde la línea 1.
        await Expect(Celda(2, Tercero)).ToContainTextAsync("—");
        await Celda(1, Tercero).Locator(".persona-chip button").ClickAsync();
        await Celda(1, Tercero).Locator("input").FocusAsync();
        await DigitarAsync("900100399", "documento que no existe");
        await Pagina.Locator("[role=option]", new() { HasText = "Crear" }).First.WaitForAsync();
        await TeclaAsync("Enter");
        var persona = await DialogoAbiertoAsync("crear el tercero");
        await persona.Locator("input[placeholder='Primer nombre *']").FillAsync("NUEVO");
        await persona.Locator("input[placeholder='Primer apellido *']").FillAsync("TERCERO");
        await persona.Locator("input[placeholder='Primer apellido *']").BlurAsync();
        await BotonAsync(persona, "Guardar");
        await Expect(Celda(1, Tercero)).ToContainTextAsync("900100399");

        // ---- Se guarda lo propuesto con lo elegido en las ventanas ----
        await ListaAsync();
        await ValorEnAsync(2, Debito, "40000");
        await TeclaAsync("F9");
        await AvisoAsync("Borrador guardado.");
        var lineas = Ultimo("POST", Borradores).Cuerpo!["lines"]!.AsArray();
        var (cuenta, tercero, tipoDeCruce, cruce, debito, credito, detalle) = Linea(lineas[0]!);
        (cuenta, tipoDeCruce, cruce, debito, credito, detalle).Should().Be((PilotoDelComprobante.Cartera, "FV", "EC-7", 0m, 40_000m, "Legaliza el egreso EC-7"));
        tercero.Should().NotBeNull().And.NotBe(coop.Uno).And.NotBe(coop.Dos);
        ((decimal)lineas[1]!["debit"]!).Should().Be(40_000m);
        ((Guid?)lineas[1]!["personPublicId"]).Should().BeNull();
        ((Guid?)lineas[1]!["branchPublicId"]).Should().NotBeNull().And.NotBe(coop.Principal);

        // ---- La apertura: se edita como los demás, sin cambiar su tipo ----
        var apertura = await ImportarAperturaAsync(coop.Token);
        await IrAsync($"/contabilidad/comprobantes/{apertura}");
        await Expect(Contenido.Locator("#comprobante-tipo")).ToBeDisabledAsync();
        await Expect(Contenido.Locator("#comprobante-tipo")).ToHaveValueAsync("AP");
        await Expect(Lineas).ToHaveCountAsync(2);
        await CapturaAsync("apertura", LoQueCambia);
        await Contenido.Locator("#comprobante-descripcion").FillAsync("Saldos iniciales revisados");
        await Contenido.Locator("#comprobante-descripcion").BlurAsync();
        await EsperarAsync(() => Cuantos("PUT", apertura.ToString()) > 0, "el cambio de la apertura se guarda solo");
        var guardada = Ultimo("PUT", apertura.ToString()).Cuerpo!;
        ((string?)guardada["voucherTypeCode"]).Should().Be("AP");
        ((string?)guardada["description"]).Should().Be("Saldos iniciales revisados");
        await Expect(Pie.Locator(".estado-guardado")).ToContainTextAsync("Borrador guardado");

        SinErrores();
    }

    [Fact]
    public async Task La_lista_filtra_ordena_y_recuerda_sus_columnas()
    {
        var coop = await PilotoDelComprobante.PrepararAsync(Producto);
        await EntrarAsync(coop.Administrador);
        AnotarLoQueSePide();
        await IrAsync("/contabilidad/comprobantes");
        const string Lista = "/api/accounting/documents$";
        var filas = Contenido.Locator(".e-gridcontent tr.e-row");
        await Expect(filas.Filter(new() { HasText = "Cartera de los dos terceros" })).ToHaveCountAsync(1);

        // ---- Todos los filtros llegan al servidor ----
        await Campo(Contenido, "Tipo").SelectOptionAsync("CG");
        await Campo(Contenido, "Estado").SelectOptionAsync("Posted");
        await Campo(Contenido, "Origen").SelectOptionAsync("CNT");
        await Campo(Contenido, "Descripción contiene").FillAsync("los dos");
        await BotonAsync(Contenido, "Más filtros");
        var mas = Contenido.Locator(".panel-mas-filtros");
        await mas.Locator("[role=combobox]").FocusAsync();
        await ElegirAsync(PilotoDelComprobante.DocumentoDeUno, PilotoDelComprobante.NombreDeUno, "tercero del filtro");
        await Expect(mas.Locator(".persona-chip")).ToContainTextAsync(PilotoDelComprobante.DocumentoDeUno);
        await Campo(mas, "Cuenta (código").FillAsync("1405");
        await Campo(mas, "Sucursal").SelectOptionAsync(coop.Principal.ToString());
        await Campo(mas, "Documento cruce").FillAsync("900");
        await Campo(mas, "Número desde").FillAsync("1");
        await Campo(mas, "Número hasta").FillAsync("9999");
        await Campo(mas, "Valor desde").FillAsync("419999.5");
        await Campo(mas, "Valor hasta").FillAsync("420000");
        await Campo(mas, "Usuario").FillAsync("admin");
        await Campo(mas, "Usuario").BlurAsync();
        await Campo(mas, "Clase").SelectOptionAsync("Regular");
        await Expect(Contenido.Locator("button", new() { HasText = "Más filtros" })).ToContainTextAsync("(10)");
        await CapturaAsync("lista-mas-filtros", [.. Fechas(Contenido), Contenido.Locator(".e-grid"), Contenido.Locator(".toolbar").Last]);
        await BotonAsync(Contenido, "Buscar");
        await ListaAsync();
        var consulta = Ultimo("GET", Lista).Consulta;
        consulta.Should().Contain("page=1&pageSize=50&from=").And.EndWith(
            $"&voucherType=CG&status=Posted&origin=CNT&kind=Regular&number=1&numberTo=9999&person={coop.Uno}&branch={coop.Principal}&account=1405&text=los dos&user=admin&crossDocument=900&amountFrom=419999.5&amountTo=420000");
        await Expect(filas).ToHaveCountAsync(1);
        await Expect(filas.First).ToContainTextAsync("Cartera de los dos terceros");

        // ---- El encabezado ordena, invierte y vuelve al orden de siempre ----
        var debitos = Contenido.Locator("button.encabezado-ordenable", new() { HasText = "Débitos" });
        await debitos.ClickAsync();
        await ListaAsync();
        Ultimo("GET", Lista).Consulta.Should().EndWith("&sortBy=debit&sortDesc=false");
        await Expect(Contenido).ToContainTextAsync("ordenado por débitos ↑");
        await debitos.ClickAsync();
        await ListaAsync();
        Ultimo("GET", Lista).Consulta.Should().EndWith("&sortBy=debit&sortDesc=true");

        // ---- Excel lleva los mismos filtros y el mismo orden ----
        var enPantalla = Ultimo("GET", Lista).Consulta;
        var excel = await Pagina.RunAndWaitForDownloadAsync(() => BotonAsync(Contenido, "Excel"));
        excel.SuggestedFilename.Should().EndWith(".xlsx");
        Ultimo("GET", "/list-export$").Consulta.Should().Be(enPantalla);
        await debitos.ClickAsync();
        await ListaAsync();
        Ultimo("GET", Lista).Consulta.Should().NotContain("sortBy");

        // ---- Por página y limpiar ----
        await Campo(Contenido, "Por página").SelectOptionAsync("25");
        await ListaAsync();
        Ultimo("GET", Lista).Consulta.Should().Contain("pageSize=25");
        await BotonAsync(Contenido, "Limpiar");
        await ListaAsync();
        Ultimo("GET", Lista).Consulta.Should().MatchRegex(@"^\?page=1&pageSize=25&from=\d{4}-\d\d-01&to=\d{4}-\d\d-\d\d$");
        await Expect(Campo(Contenido, "Estado")).ToHaveValueAsync("");

        // ---- Las columnas quedan guardadas para el usuario ----
        var enLineas = Contenido.Locator("button.encabezado-ordenable", new() { HasText = "Líneas" });
        await Expect(enLineas).ToBeHiddenAsync();
        await BotonAsync(Contenido, "Columnas");
        var columnas = Contenido.Locator(".info-card", new() { HasText = "Columnas de la lista" });
        await CapturaDeAsync(columnas, "lista-columnas");
        await columnas.GetByLabel("Líneas", new() { Exact = true }).CheckAsync();
        await columnas.GetByLabel("Registró", new() { Exact = true }).UncheckAsync();
        await BotonAsync(columnas, "Guardar");
        await AvisoAsync("Columnas guardadas.");
        ((string?)Ultimo("PUT", "/preferencias$").Cuerpo!["preferencias"]!["contabilidad.comprobantes.columnas"]).Should()
            .Be("""["tercero","origen","estado","creditos","lineas","contabilizo"]""");
        await IrAsync("/contabilidad/comprobantes");
        await Expect(enLineas).ToBeVisibleAsync();
        await Expect(Contenido.Locator("button.encabezado-ordenable", new() { HasText = "Registró" })).ToBeHiddenAsync();

        SinErrores();
    }

    private static (string? Cuenta, Guid? Tercero, string? TipoDeCruce, string? Cruce, decimal Debito, decimal Credito, string? Detalle) Linea(JsonNode l) =>
        ((string?)l["accountCode"], (Guid?)l["personPublicId"], (string?)l["crossDocumentType"], (string?)l["crossDocumentNumber"], (decimal)l["debit"]!, (decimal)l["credit"]!,
            (string?)l["detail"]);

    /// <summary>
    /// Hoy, medio segundo después de cerrarse la ventana, el cursor que ya había llegado al campo siguiente se va: con F7 y F8 queda en la página y con F2
    /// vuelve al campo desde el que se abrió. Se espera a que pase y el recorrido lo pone a mano donde lo necesita; la salida dice dónde quedó.
    /// </summary>
    private async Task SeAsientaElCursorAsync(string ventana)
    {
        await Task.Delay(900);
        salida.WriteLine($"Al cerrar la ventana de {ventana}, el cursor queda en «{await Teclado.FocoAsync(Pagina)}».");
    }

    private static async Task EsperarAsync(Func<bool> listo, string que)
    {
        var limite = Environment.TickCount64 + 10_000;
        while (!listo())
        {
            if (Environment.TickCount64 > limite) throw new Xunit.Sdk.XunitException($"No ocurrió en 10 s: {que}.");
            await Task.Delay(50);
        }
    }

    /// <summary>Una apertura de dos líneas en borrador, desde el archivo de la plantilla.</summary>
    private async Task<Guid> ImportarAperturaAsync(string token)
    {
        using var http = Producto.Api.CreateClient();
        using var contenido = new MultipartFormDataContent();
        var csv = new ByteArrayContent(Encoding.UTF8.GetBytes(
            "cuenta;tercero;tipoDocumento;numeroDocumento;centroCosto;sucursal;debito;credito;detalle\n"
            + $"{PilotoDelComprobante.Cartera};{PilotoDelComprobante.DocumentoDeUno};FV;CR-1;;;250000;;Saldo inicial\n{ContabilidadE2E.CajaNorte};;;;;;;250000;Saldo inicial\n"));
        csv.Headers.ContentType = new("text/csv");
        contenido.Add(csv, "archivo", "apertura.csv");
        using var peticion = new HttpRequestMessage(HttpMethod.Post, "/api/accounting/opening/import") { Content = contenido };
        peticion.Headers.Authorization = new("Bearer", token);
        using var respuesta = await http.SendAsync(peticion);
        respuesta.StatusCode.Should().Be(System.Net.HttpStatusCode.Created, $"importar la apertura: «{await respuesta.Content.ReadAsStringAsync()}»");
        return (await ContabilidadE2E.LeerAsync(respuesta)).GetProperty("draftPublicId").GetGuid();
    }
}
