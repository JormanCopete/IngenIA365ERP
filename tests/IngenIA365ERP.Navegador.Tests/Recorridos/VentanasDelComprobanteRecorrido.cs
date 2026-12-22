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

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task El_borrador_se_guarda_solo_y_cada_linea_muestra_sus_saldos(bool conElKit)
    {
        var coop = await PilotoDelComprobante.PrepararAsync(Producto);
        await EnLaVersionAsync(coop.Token, conElKit, () => BorradorYSaldosAsync(coop));
    }

    private async Task BorradorYSaldosAsync(PilotoDelComprobante coop)
    {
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
        await Expect(terceros.Locator(FilaElegible)).ToHaveCountAsync(2);
        await FotoDeAsync(terceros, "f7-terceros", Fechas(terceros));
        await terceros.Locator("input[type=search]").First.FillAsync(PilotoDelComprobante.NombreDeUno);
        await BotonAsync(terceros, "Buscar");
        await Expect(terceros.Locator(FilaElegible)).ToHaveCountAsync(1);
        await terceros.Locator(FilaElegible).FocusAsync();
        await TeclaAsync("Enter");
        await CursorEnCeldaAsync(1, Cruce, "al elegir el tercero en F7 con Enter");
        await ElCursorSigueAsync("F7");
        await Expect(Celda(1, Tercero)).ToContainTextAsync(PilotoDelComprobante.DocumentoDeUno);
        await Expect(Saldos).ToContainTextAsync(new Regex(@"Saldo tercero 300[.,]000[.,]00"));

        // ---- F8: los documentos cruce del tercero; cancelar el saldo trae el valor ----
        await ListaAsync();
        await TeclaAsync("F8");
        var cruces = await DialogoAbiertoAsync("F8");
        await Expect(cruces.Locator(FilaElegible)).ToHaveCountAsync(1);
        await FotoDeAsync(cruces, "f8-documentos", Fechas(cruces));
        await BotonAsync(cruces, "Elegir y cancelar el saldo");
        await CursorEnCeldaAsync(1, Detalle, "al cancelar el saldo con F8");
        await ElCursorSigueAsync("F8");
        await EnLaListaAsync(Celda(1, Cruce), "FV", "FV · ");
        await Expect(TextoDe(1, Cruce)).ToHaveValueAsync("900");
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
        await EnLaListaAsync(Celda(2, Centro), coop.CentroId.ToString(), PilotoDelComprobante.Centro);
        await TeclaAsync("F6");
        await Expect(Celda(2, Debito).Locator("input")).ToHaveValueAsync(new Regex(@"^300[.,]?000$"));
        await Expect(Pie).ToContainTextAsync("Cuadrado");
        await Expect(Pie).ToContainTextAsync("Sin guardar: F9 guarda el borrador");
        Cuantos("POST", Borradores).Should().Be(0, "antes del primer F9 sólo se valida");
        await ListaAsync();
        Cuantos("POST", "/documents/validate$").Should().BePositive();
        await Expect(Contenido).Not.ToContainTextAsync("al menos dos líneas"); // la validación con la segunda línea ya puesta
        await FotoAsync("linea-con-saldos", LoQueCambia);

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
        await FotoAsync("errores", LoQueCambia);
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
        await Celda(1, Detalle).Locator("input").FocusAsync();
        var cambiosAntesDeQuitar = Cuantos("PUT", Borradores);
        await BotonDeLineaAsync(2, "×");
        await Expect(Lineas).ToHaveCountAsync(2);
        await Expect(Pie).ToContainTextAsync("Cuadrado");

        // ---- El panel de saldos y la guía, que el equipo recuerda ----
        await ListaAsync();
        await BotonAsync(Contenido, "Panel de saldos");
        await BotonAsync(Contenido, "Pasos y ayuda");
        await Celda(1, Detalle).Locator("input").FocusAsync();
        await Expect(Contenido.Locator(".panel-saldos")).ToContainTextAsync("línea 1");
        await Expect(Contenido.Locator(".guia-del-comprobante")).ToContainTextAsync("Pasos");
        // La validación de lo que se quitó sale con el guardado, 600 ms después del último cambio: sin esperarla quedaban errores de una línea que ya no está.
        await GuardadoAsync(cambiosAntesDeQuitar);
        await FotoAsync("saldos-y-ayuda", [.. LoQueCambia, Contenido.Locator(".panel-saldos .texto-tenue")]);

        // ---- Volver a abrirlo: las líneas, con las reglas de sus cuentas, y lo recordado ----
        await Task.Delay(1000);
        await ListaAsync();
        await IrAsync($"/contabilidad/comprobantes/{borrador}");
        await Expect(Lineas).ToHaveCountAsync(2);
        await Expect(Celda(1, Credito).Locator("input")).ToHaveValueAsync(new Regex(@"^300[.,]?000$"));
        await Expect(TextoDe(1, Cruce)).ToBeEnabledAsync();
        await Expect(TextoDe(2, Cruce)).ToBeDisabledAsync();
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

    /// <summary>
    /// Los botones de una línea sirven sin tener el cursor en ella y actúan sobre ella. Antes, al presionarlos la fila de saldos cambiaba de sitio y el
    /// navegador no daba el clic. Nada se guarda: no se llega a F9.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Los_botones_sirven_en_cualquier_linea(bool conElKit)
    {
        var coop = await PilotoDelComprobante.PrepararAsync(Producto);
        await EnLaVersionAsync(coop.Token, conElKit, () => BotonesAsync(coop));
    }

    private async Task BotonesAsync(PilotoDelComprobante coop)
    {
        await EntrarAsync(coop.Administrador);
        await IrAsync("/contabilidad/comprobantes/nuevo");
        await CursorEnAsync("#comprobante-descripcion", "al abrir el comprobante nuevo");
        await DigitarAsync("Botones de la línea", "descripción");
        await TeclaAsync("Enter");
        string[] cuentas = [ContabilidadE2E.GastoSeguros, ContabilidadE2E.GastoAseo, ContabilidadE2E.CajaNorte, PilotoDelComprobante.Cartera];
        string[] debitos = ["100000", "20000", "", "5000"];
        for (var i = 0; i < cuentas.Length; i++)
        {
            if (i > 0) await TeclaAsync("F3");
            await CursorEnCeldaAsync(i + 1, Cuenta, $"la línea {i + 1}");
            await ElegirAsync(cuentas[i], cuentas[i], $"cuenta de la línea {i + 1}");
            await Expect(Celda(i + 1, Cuenta)).ToContainTextAsync(cuentas[i]);
            if (debitos[i].Length > 0) await ValorEnAsync(i + 1, Debito, debitos[i]);
        }

        // ---- ⚖ en una línea más abajo, con un valor a medio digitar en la activa: lo cuenta ----
        await ValorEnAsync(1, Debito, "150000");
        await BotonDeLineaAsync(3, "⚖");
        await Expect(Celda(3, Credito).Locator("input")).ToHaveValueAsync(new Regex(@"^175[.,]?000$"));
        await Expect(Celda(1, Debito).Locator("input")).ToHaveValueAsync(new Regex(@"^150[.,]?000$"));
        await Expect(Pie).ToContainTextAsync("Cuadrado");
        await Expect(Lineas.Nth(2)).ToHaveClassAsync(new Regex("linea-activa"));

        // ---- ⧉ en una línea más arriba, y en otra más abajo ----
        await Celda(4, Detalle).Locator("input").FocusAsync();
        await BotonDeLineaAsync(2, "⧉");
        await Expect(Lineas).ToHaveCountAsync(5);
        await CursorEnCeldaAsync(3, Debito, "⧉ en la línea 2");
        await Expect(Celda(3, Cuenta)).ToContainTextAsync(ContabilidadE2E.GastoAseo);
        await Celda(1, Detalle).Locator("input").FocusAsync();
        await BotonDeLineaAsync(4, "⧉");
        await Expect(Lineas).ToHaveCountAsync(6);
        await CursorEnCeldaAsync(5, Debito, "⧉ en la línea 4");
        await Expect(Celda(5, Cuenta)).ToContainTextAsync(ContabilidadE2E.CajaNorte);

        // ---- ≡ de la celda: los terceros con saldo de esa línea, no de la activa ----
        await Celda(1, Detalle).Locator("input").FocusAsync();
        await BotonDeLineaAsync(6, "≡", Tercero);
        var terceros = await DialogoAbiertoAsync("≡ en el tercero de la línea 6");
        await Expect(terceros.Locator(".e-dlg-header")).ToContainTextAsync(PilotoDelComprobante.Cartera);
        await CerrarConEscAsync("≡ en el tercero de la línea 6");

        // ---- × quita la suya, hacia abajo y hacia arriba ----
        await Celda(1, Detalle).Locator("input").FocusAsync();
        await BotonDeLineaAsync(5, "×");
        await Expect(Lineas).ToHaveCountAsync(5);
        await Expect(Celda(4, Cuenta)).ToContainTextAsync(ContabilidadE2E.CajaNorte);
        await Expect(Celda(5, Cuenta)).ToContainTextAsync(PilotoDelComprobante.Cartera);
        await Celda(5, Detalle).Locator("input").FocusAsync();
        await BotonDeLineaAsync(3, "×");
        await Expect(Lineas).ToHaveCountAsync(4);
        await Expect(Celda(3, Cuenta)).ToContainTextAsync(ContabilidadE2E.CajaNorte);

        // ---- El número no toma el cursor: el panel y el pie se enteran igual, sin nada por guardar que vuelva a dibujar la ventana ----
        await BotonAsync(Contenido, "Panel de saldos");
        var panel = Contenido.Locator(".panel-saldos");
        await Celda(1, Detalle).Locator("input").FocusAsync();
        await Expect(panel).ToContainTextAsync("línea 1");
        await Task.Delay(1500);
        await ListaAsync();
        await Celda(3, 0).ClickAsync();
        await Expect(panel).ToContainTextAsync("línea 3");
        await Task.Delay(1500);
        await ListaAsync();
        await Celda(1, 0).ClickAsync(new() { Modifiers = [KeyboardModifier.Shift] });
        await Expect(Pie).ToContainTextAsync("3 seleccionadas");
        await Expect(panel).ToContainTextAsync("línea 1");
        await Celda(2, 0).ClickAsync(new() { Modifiers = [KeyboardModifier.Control] });
        await Expect(Pie).ToContainTextAsync("2 seleccionadas");
        await Expect(panel).ToContainTextAsync("línea 2");
        await BotonAsync(Contenido, "Panel de saldos");

        // ---- La selección como en Excel sigue igual, y quitar varias pregunta ----
        await Celda(1, 0).ClickAsync();
        await Celda(3, 0).ClickAsync(new() { Modifiers = [KeyboardModifier.Shift] });
        await Expect(Pie).ToContainTextAsync("3 seleccionadas");
        await Celda(2, 0).ClickAsync(new() { Modifiers = [KeyboardModifier.Control] });
        await Expect(Pie).ToContainTextAsync("2 seleccionadas");
        await TeclaAsync("Control+Delete");
        var quitar = await DialogoAbiertoAsync("Ctrl+Supr con dos líneas");
        await Expect(quitar).ToContainTextAsync("Se quitan las 2 líneas seleccionadas.");
        await BotonAsync(quitar, "Quitar");
        await Expect(Lineas).ToHaveCountAsync(2);
        await Expect(Celda(1, Cuenta)).ToContainTextAsync(ContabilidadE2E.GastoAseo);
        await Expect(Celda(2, Cuenta)).ToContainTextAsync(PilotoDelComprobante.Cartera);

        SinErrores();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Contabilizado_se_anula_con_su_motivo_y_lo_de_un_modulo_solo_se_consulta(bool conElKit)
    {
        var coop = await PilotoDelComprobante.PrepararAsync(Producto);
        await EnLaVersionAsync(coop.Token, conElKit, () => AnularYConsultarAsync(coop));
    }

    private async Task AnularYConsultarAsync(PilotoDelComprobante coop)
    {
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
        await Expect(Titulo).ToContainTextAsync("Comprobante CG-");
        var original = (await Titulo.InnerTextAsync()).Replace("Comprobante ", "").Trim();
        await BotonAsync(Pie, "Anular (reversar)");
        var anular = await DialogoAbiertoAsync("Anular (reversar)");
        await Expect(anular.GetByRole(AriaRole.Button, new() { Name = "Reversar", Exact = true })).ToBeDisabledAsync();
        await FotoDeAsync(anular, "anular");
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
        await FotoAsync("de-otro-modulo", [.. LoQueCambia, Contenido.Locator(".ventana-aviso"), Titulo]);
        await BotonAsync(Contenido, "Ver en Inventario");
        await Pagina.WaitForURLAsync(new Regex("/contabilidad/borradores$"));

        SinErrores();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task F2_busca_en_una_ventana_y_la_apertura_se_edita_sin_cambiar_su_tipo(bool conElKit)
    {
        var coop = await PilotoDelComprobante.ConVentanaF2Async(Producto, conElKit);
        await EnLaVersionAsync(coop.Token, conElKit, () => VentanaF2YAperturaAsync(coop));
    }

    private async Task VentanaF2YAperturaAsync(PilotoDelComprobante coop)
    {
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
        await PonerCursorAsync(TipoDelComprobante);
        await TeclaAsync("F2");
        var ventana = await DialogoAbiertoAsync("F2 en el tipo");
        await Expect(ventana.Locator(".e-dlg-header")).ToContainTextAsync("Tipo de comprobante");
        await FotoDeAsync(ventana, "f2-tipo");
        await DigitarAsync("CG", "filtro del tipo");
        await TeclaAsync("Enter");
        await CursorEnAsync(FechaDelComprobante, "al elegir el tipo en la ventana");
        await ElCursorSigueAsync("F2 en el tipo");
        await EnLaListaAsync(Contenido.Locator(".encabezado-comprobante"), "CG", "CG · ");

        // ---- En la cuenta se busca por nombre, en la ventana ----
        await Celda(2, Cuenta).Locator("input").FocusAsync();
        await CursorEnCeldaAsync(2, Cuenta, "foco en la cuenta de la línea 2");
        await TeclaAsync("F2");
        ventana = await DialogoAbiertoAsync("F2 en la cuenta");
        await Expect(ventana.Locator(".e-dlg-header")).ToContainTextAsync("Buscar cuenta · línea 2");
        await ElegirAsync("Aseo y", ContabilidadE2E.GastoAseo, "nombre de la cuenta en la ventana");
        await Expect(Celda(2, Cuenta)).ToContainTextAsync(ContabilidadE2E.GastoAseo);
        await CursorEnCeldaAsync(2, Centro, "al elegir la cuenta en la ventana");
        await ElCursorSigueAsync("F2 en la cuenta");
        await EnLaListaAsync(Celda(2, Centro), coop.CentroId.ToString(), PilotoDelComprobante.Centro);

        // ---- F4 cambia el tercero; F2 en el centro y en la sucursal ----
        await ListaAsync();
        await TeclaAsync("F4");
        ventana = await DialogoAbiertoAsync("F4");
        await Expect(ventana.Locator(".e-dlg-header")).ToContainTextAsync("Buscar tercero · línea 2");
        await ElegirAsync(PilotoDelComprobante.DocumentoDeDos, PilotoDelComprobante.NombreDeDos, "documento del tercero en la ventana");
        await Expect(Celda(2, Tercero)).ToContainTextAsync(PilotoDelComprobante.DocumentoDeDos);
        await ListaAsync();
        await ListaDe(2, Centro).FocusAsync();
        await TeclaAsync("F2");
        ventana = await DialogoAbiertoAsync("F2 en el centro");
        await Expect(ventana.Locator("[role=option]")).ToHaveCountAsync(1);
        await TeclaAsync("Enter");
        await CursorEnCeldaAsync(2, Sucursal, "al elegir el centro en la ventana");
        await ElCursorSigueAsync("F2 en el centro");
        await TeclaAsync("F2");
        await DialogoAbiertoAsync("F2 en la sucursal");
        await DigitarAsync("Nor", "filtro de la sucursal");
        await TeclaAsync("Enter");
        await CursorEnCeldaAsync(2, Debito, "al elegir la sucursal en la ventana");
        await ElCursorSigueAsync("F2 en la sucursal");
        if (ConElKit) await EnLaListaAsync(Celda(2, Sucursal), "", PilotoDelComprobante.OtraSucursal);
        else await Expect(Celda(2, Sucursal).Locator("select option:checked")).ToHaveTextAsync(PilotoDelComprobante.OtraSucursal);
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
        await EnLaListaAsync(Contenido.Locator(".encabezado-comprobante"), "AP", "AP · ");
        await Expect(Lineas).ToHaveCountAsync(2);
        await FotoAsync("apertura", LoQueCambia);
        Cuantos("PUT", apertura.ToString()).Should().Be(0, "abrir un borrador no lo guarda");
        await Contenido.Locator("#comprobante-descripcion").FillAsync("Saldos iniciales revisados");
        await Contenido.Locator("#comprobante-descripcion").BlurAsync();
        await EsperarAsync(() => Cuantos("PUT", apertura.ToString()) > 0, "el cambio de la apertura se guarda solo");
        var guardada = Ultimo("PUT", apertura.ToString()).Cuerpo!;
        ((string?)guardada["voucherTypeCode"]).Should().Be("AP");
        ((string?)guardada["description"]).Should().Be("Saldos iniciales revisados");
        await Expect(Pie.Locator(".estado-guardado")).ToContainTextAsync("Borrador guardado");

        SinErrores();
    }

    /// <summary>Un valor que no se entiende («50.000») no se adivina: la línea conserva el anterior y ni las teclas ni los botones hacen nada con ella.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Un_valor_que_no_se_entiende_no_se_guarda_ni_se_copia(bool conElKit)
    {
        var coop = await PilotoDelComprobante.PrepararAsync(Producto);
        await EnLaVersionAsync(coop.Token, conElKit, () => ValorSinEntenderAsync(coop));
    }

    private async Task ValorSinEntenderAsync(PilotoDelComprobante coop)
    {
        Guid borrador;
        using (var http = Producto.Api.CreateClient())
        {
            borrador = await ContabilidadE2E.BorradorAsync(http, coop.Token, DateOnly.FromDateTime(DateTime.Today), "Valor sin entender",
            [
                ContabilidadE2E.Linea(ContabilidadE2E.GastoSeguros, coop.Principal, 80_000m, 0m),
                ContabilidadE2E.Linea(ContabilidadE2E.CajaNorte, coop.Principal, 0m, 80_000m),
            ], admiteErrores: true);
        }
        await EntrarAsync(coop.Administrador);
        AnotarLoQueSePide();
        await IrAsync($"/contabilidad/comprobantes/{borrador}");
        await Expect(Lineas).ToHaveCountAsync(2);
        await Celda(1, Debito).Locator("input").SelectTextAsync();
        await DigitarAsync("50.000", "débito de la línea 1");
        foreach (var tecla in new[] { "F9", "F10", "Enter" }) await TeclaAsync(tecla);
        await BotonDeLineaAsync(1, "⧉");
        await Task.Delay(900);
        await ListaAsync();
        await Expect(Lineas).ToHaveCountAsync(2);
        await Expect(Celda(1, Debito).Locator("input")).ToHaveValueAsync("50.000");
        await Expect(Celda(1, Debito)).ToContainTextAsync("50000");
        (Cuantos("PUT", Borradores) + Cuantos("POST", Borradores)).Should().Be(0, "no se guarda ni se contabiliza con un valor que no se entiende");

        // Corregido, se guarda solo con lo que ahora dice.
        await Celda(1, Debito).Locator("input").SelectTextAsync();
        await DigitarValorAsync("50000", "débito de la línea 1");
        await TeclaAsync("Enter");
        await GuardadoAsync(0);
        ((decimal)Ultimo("PUT", Borradores).Cuerpo!["lines"]![0]!["debit"]!).Should().Be(50_000m);

        SinErrores();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task La_lista_filtra_ordena_y_recuerda_sus_columnas(bool conElKit)
    {
        var coop = await PilotoDelComprobante.PrepararAsync(Producto);
        await EnLaVersionAsync(coop.Token, conElKit, () => ListaYColumnasAsync(coop));
    }

    private async Task ListaYColumnasAsync(PilotoDelComprobante coop)
    {
        // Las de por defecto: la otra versión deja guardadas las suyas.
        await PreferenciasAsync(coop.Token, new() { ["contabilidad.comprobantes.columnas"] = """["tercero","origen","estado","creditos","registro","contabilizo"]""" });
        await EntrarAsync(coop.Administrador);
        AnotarLoQueSePide();
        await IrAsync("/contabilidad/comprobantes");
        const string Lista = "/api/accounting/documents$";
        var filas = Contenido.Locator(".e-gridcontent tr.e-row");
        await Expect(filas.Filter(new() { HasText = "Cartera de los dos terceros" })).ToHaveCountAsync(1);

        // ---- Todos los filtros llegan al servidor ----
        await ElegirDeLaListaAsync(Contenido, "Tipo", "CG", "CG · ");
        await ElegirDeLaListaAsync(Contenido, "Estado", "Posted", "Contabilizado");
        await ElegirDeLaListaAsync(Contenido, "Origen", "CNT", "Contabilidad");
        await Campo(Contenido, "Descripción contiene").FillAsync("los dos");
        await BotonAsync(Contenido, "Más filtros");
        var mas = Contenido.Locator(".panel-mas-filtros");
        await mas.Locator(".person-search-picker [role=combobox]").FocusAsync();
        await ElegirAsync(PilotoDelComprobante.DocumentoDeUno, PilotoDelComprobante.NombreDeUno, "tercero del filtro");
        await Expect(mas.Locator(".persona-chip")).ToContainTextAsync(PilotoDelComprobante.DocumentoDeUno);
        await Campo(mas, "Cuenta (código").FillAsync("1405");
        await ElegirDeLaListaAsync(mas, "Sucursal", coop.Principal.ToString(), PilotoDelComprobante.SucursalPrincipal);
        await Campo(mas, "Documento cruce").FillAsync("900");
        await Campo(mas, "Número desde").FillAsync("1");
        await Campo(mas, "Número hasta").FillAsync("9999");
        await Campo(mas, "Valor desde").FillAsync("419999.5");
        await Campo(mas, "Valor hasta").FillAsync("420000");
        var usuario = await ElegirElUsuarioAsync(mas, coop);
        await ElegirDeLaListaAsync(mas, "Clase", "Regular", "Normal");
        await Expect(Contenido.Locator("button", new() { HasText = "Más filtros" })).ToContainTextAsync("(10)");
        // Debajo, la tabla mide según los comprobantes que hayan dejado los demás recorridos: en la versión nueva va sólo el panel.
        if (ConElKit) await FotoDeAsync(mas, "lista-mas-filtros");
        else await FotoAsync("lista-mas-filtros", [.. Fechas(Contenido), Contenido.Locator(".e-grid"), Contenido.Locator(".toolbar").Last]);
        await BotonAsync(Contenido, "Buscar");
        await ListaAsync();
        var consulta = Ultimo("GET", Lista).Consulta;
        consulta.Should().Contain("page=1&pageSize=50&from=").And.EndWith(
            $"&voucherType=CG&status=Posted&origin=CNT&kind=Regular&number=1&numberTo=9999&person={coop.Uno}&branch={coop.Principal}&account=1405&text=los dos&user={usuario}&crossDocument=900&amountFrom=419999.5&amountTo=420000");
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
        await ElegirDeLaListaAsync(Contenido, "Por página", "25", "25");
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
        await FotoDeAsync(columnas, "lista-columnas");
        if (ConElKit)
        {
            await columnas.GetByText("Líneas", new() { Exact = true }).ClickAsync();
            await columnas.GetByText("Registró", new() { Exact = true }).ClickAsync();
        }
        else
        {
            await columnas.GetByLabel("Líneas", new() { Exact = true }).CheckAsync();
            await columnas.GetByLabel("Registró", new() { Exact = true }).UncheckAsync();
        }
        await BotonAsync(columnas, "Guardar");
        await AvisoAsync("Columnas guardadas.");
        ((string?)Ultimo("PUT", "/preferencias$").Cuerpo!["preferencias"]!["contabilidad.comprobantes.columnas"]).Should()
            .Be("""["tercero","origen","estado","creditos","lineas","contabilizo"]""");
        await IrAsync("/contabilidad/comprobantes");
        await Expect(enLineas).ToBeVisibleAsync();
        await Expect(Contenido.Locator("button.encabezado-ordenable", new() { HasText = "Registró" })).ToBeHiddenAsync();

        SinErrores();
    }

    /// <summary>
    /// Pone al administrador en el filtro de usuario y devuelve lo que debe viajar. En la versión de hoy es el selector común: se elige por el nombre y
    /// viaja el correo. En la nueva sigue siendo un texto libre, que viaja como se escribe.
    /// </summary>
    private async Task<string> ElegirElUsuarioAsync(ILocator filtros, PilotoDelComprobante coop)
    {
        if (ConElKit)
        {
            await Campo(filtros, "Usuario").FillAsync("admin");
            await Campo(filtros, "Usuario").BlurAsync();
            return "admin";
        }
        const string Rotulo = "Usuario (registró o contabilizó)";
        var correo = coop.Administrador.Correo;
        using var http = Producto.Api.CreateClient();
        var usuarios = await ContabilidadE2E.GetAsync(http, coop.Token, "/api/core/user-filter-options");
        var nombre = usuarios.EnumerateArray().Single(u => u.GetProperty("clave").GetString() == correo).GetProperty("texto").GetString()!;
        await CamposDelKit.ElegirAsync(filtros, Rotulo, nombre);
        await Expect(CamposDelKit.Entrada(filtros, Rotulo)).ToHaveValueAsync(nombre);
        return correo;
    }

    private static (string? Cuenta, Guid? Tercero, string? TipoDeCruce, string? Cruce, decimal Debito, decimal Credito, string? Detalle) Linea(JsonNode l) =>
        ((string?)l["accountCode"], (Guid?)l["personPublicId"], (string?)l["crossDocumentType"], (string?)l["crossDocumentNumber"], (decimal)l["debit"]!, (decimal)l["credit"]!,
            (string?)l["detail"]);

    /// <summary>Pulsa un botón de la línea: ⧉, ⚖ o ×, o el ≡ de una de sus celdas.</summary>
    private Task BotonDeLineaAsync(int linea, string texto, int? columna = null) =>
        (columna is { } c ? Celda(linea, c) : Lineas.Nth(linea - 1).Locator("td.linea-acciones")).Locator("button", new() { HasText = texto }).ClickAsync();

    /// <summary>Espera a que se guarde solo lo que cambió después de <paramref name="antes"/> guardados, y lo diga el pie.</summary>
    private async Task GuardadoAsync(int antes)
    {
        await EsperarAsync(() => Cuantos("PUT", Borradores) > antes, "el cambio se guarda solo");
        await ListaAsync();
        await Expect(Pie.Locator(".estado-guardado")).ToContainTextAsync("Borrador guardado");
    }

    /// <summary>
    /// El cursor que ya llegó a su campo sigue ahí pasado un segundo. El diálogo de Syncfusion termina de cerrarse 400 ms después y se lo quitaba: con F7 y
    /// F8 quedaba en la página y con F2 volvía al campo desde el que se abrió.
    /// </summary>
    private async Task ElCursorSigueAsync(string ventana)
    {
        await Pagina.EvaluateAsync("() => { window.__cursor = document.activeElement; }");
        await Task.Delay(1100);
        (await Pagina.EvaluateAsync<bool>("() => document.activeElement === window.__cursor")).Should()
            .BeTrue($"un segundo después de cerrar la ventana de {ventana} el cursor sigue en su campo, y está en «{await Teclado.FocoAsync(Pagina)}»");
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
