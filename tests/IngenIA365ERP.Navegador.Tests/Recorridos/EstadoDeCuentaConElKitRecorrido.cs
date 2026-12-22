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
/// Feature 036 (T421): el recorrido de Estado de cuenta con el interruptor encendido, sobre la versión hecha con el kit. Es el mismo de
/// <see cref="EstadoDeCuentaRecorrido"/>, con las mismas teclas y el mismo resultado: buscar a la persona, ver su resumen, abrir cada
/// detalle con su tecla y cerrarlo con Esc, abrir el crédito por dentro y volver al buscador con F2. Exige además lo de la versión nueva:
/// Enter o el doble clic en un producto abren sus cuotas pendientes; el plan suma en el pie; los movimientos se filtran; la simulación
/// calcula, y la vista guarda las columnas y los centavos del usuario. El interruptor se enciende con la preferencia del usuario y se apaga
/// al terminar, junto con la vista, pase o falle: los demás recorridos ven la versión de hoy.
/// </summary>
[Collection(ColeccionDeNavegador.Nombre)]
public sealed class EstadoDeCuentaConElKitRecorrido(ProductoCompleto producto, ITestOutputHelper salida) : Recorrido(producto, salida, "estado-de-cuenta-kit")
{
    private const string Buscador = "input[id^='buscador-persona']";

    [Fact]
    public Task Con_el_kit_buscar_a_la_persona_y_abrir_cada_detalle() => EncendidaAsync(RecorrerAsync);

    /// <summary>
    /// La persona del piloto no tiene cuentas: la de aportes, sus cuotas y su extracto los responde el recorrido, no el servidor. Las
    /// secciones por persona (Shift+F3 y las de Ctrl+Alt) sí son del servidor.
    /// </summary>
    [Fact]
    public Task Con_el_kit_una_cuenta_de_aportes_y_las_secciones_de_la_persona() => EncendidaAsync(RecorrerLaCuentaAsync);

    private async Task EncendidaAsync(Func<PilotoDeCartera, Task> recorrer)
    {
        var coop = await PilotoDeCartera.DeLaCajaAsync(Producto);
        await VentanasDelUsuarioAsync(coop.Token, "[\"estado-de-cuenta\"]");
        try
        {
            await recorrer(coop);
        }
        finally
        {
            await VentanasDelUsuarioAsync(coop.Token, "[]");
        }
    }

    private async Task RecorrerAsync(PilotoDeCartera coop)
    {
        var documento = coop.DocumentoDeConsulta!;
        await EntrarAsync(coop.Administrador);
        await IrAsync("/cartera/estado-de-cuenta");

        var cabecera = Pagina.Locator(".erp-content .cabecera-de-persona");
        var productos = Pagina.Locator(".erp-content table.data-grid tbody tr");
        var opciones = Pagina.Locator(".lista-de-busqueda [role=option]");
        await Expect(Pagina.Locator(".erp-content h1").First).ToHaveTextAsync("Estado de cuenta");
        await CapturaAsync("sin-persona");
        var tiempos = new Tiempos("estado-de-cuenta-kit");

        // ---- Documento completo + Enter elige a la persona de una ----
        await PonerCursorAsync(Buscador);
        await tiempos.MedirAsync("documento", () => DigitarAsync(documento, "documento de la persona"), documento.Length);
        await Expect(opciones).ToHaveCountAsync(1);
        await tiempos.MedirAsync("Enter elige a la persona", async () =>
        {
            await TeclaAsync("Enter");
            await Expect(cabecera.Locator("h4")).ToHaveTextAsync("Consulta Desembolso");
        });
        await ListaAsync();
        await Expect(cabecera).ToContainTextAsync($"Documento {documento}");
        await Expect(Kpi("Saldo de créditos")).ToHaveTextAsync("3,000,000");
        await Expect(Kpi("Total para cancelar")).ToHaveTextAsync("3,000,000");
        await Expect(Kpi("Aportes")).ToHaveTextAsync("0");
        await Expect(Kpi("Ahorros")).ToHaveTextAsync("0");
        await Expect(productos).ToHaveCountAsync(1);
        await Expect(productos.First).ToContainTextAsync("Crédito");
        await Expect(productos.First).ToHaveClassAsync(new Regex("fila-seleccionada"), new() { Timeout = 10_000 });
        await CapturaAsync("resumen", [cabecera.Locator(".texto-apoyo"), .. Fechas(Pagina.Locator(".erp-content"))]);

        // ---- El texto que cierra el estado de cuenta y los tres archivos de arriba ----
        // 2026-12-17 (pedido del dueño): el texto admite 500 caracteres con su cuenta; PDF, Word y Excel salen del servidor.
        var texto = Pagina.Locator(".erp-content textarea");
        await texto.FillAsync("Póngase al día antes del 30.");
        await Expect(Pagina.Locator(".erp-content")).ToContainTextAsync("28 de 500 caracteres");
        (await texto.GetAttributeAsync("maxlength")).Should().Be("500");
        foreach (var (boton, extension) in new[] { ("PDF", ".pdf"), ("Word", ".docx"), ("Excel", ".xlsx") })
        {
            var descarga = await Pagina.RunAndWaitForDownloadAsync(() =>
                Pagina.Locator(".page-header").GetByRole(AriaRole.Button, new() { Name = boton }).ClickAsync());
            descarga.SuggestedFilename.Should().StartWith($"estado-de-cuenta-{documento}-").And.EndWith(extension);
        }
        await ListaAsync();

        // ---- Esc cierra el diálogo aunque el cursor no esté adentro ----
        // 036 (hallazgo de la etapa 1): el diálogo atiende Esc sólo con el cursor adentro, y lo toma un instante después de abrir; antes de
        // eso Esc no hacía nada. Se saca el cursor del diálogo abierto y Esc igual lo cierra.
        await TeclaAsync("F3");
        await DialogoAbiertoAsync("F3 (cuotas pendientes), para Esc con el cursor afuera");
        (await Pagina.EvaluateAsync<string>("() => document.activeElement.textContent.trim()")).Should().Be("Imprimir", "como hoy, Enter imprime lo que se abrió");
        await Pagina.EvaluateAsync("() => document.activeElement.blur()");
        await CerrarConEscAsync("Esc con el cursor fuera del diálogo");

        // ---- Cada ventana de detalle se abre con su tecla y se cierra con Esc ----
        foreach (var (tecla, titulo, captura) in new[]
                 {
                     ("F3", "Cuotas pendientes", "cuotas-pendientes"),
                     ("F4", "Cuotas anticipadas", "cuotas-anticipadas"),
                     ("F6", "Cuotas extras", "cuotas-extras"),
                     ("F7", "Plan de pagos", "plan-de-pagos"),
                     ("F8", "Movimientos", "movimientos"),
                     ("Control+Alt+s", "Simular cuánto paga para cancelar", "simular-cancelacion"),
                 })
        {
            await tiempos.MedirAsync($"{tecla} abre", async () =>
            {
                await TeclaAsync(tecla);
                await Expect(Dialogo.Locator(".e-dlg-header")).ToContainTextAsync(titulo);
            });
            var dialogo = await DialogoAbiertoAsync($"{tecla} ({titulo})");
            (await dialogo.Locator(".e-dlg-header").InnerTextAsync()).Should().StartWith(titulo);
            // Las cifras de cada cuota dependen del día del desembolso (hoy): se tapa el cuerpo de la tabla y se deja su forma.
            await CapturaDeAsync(dialogo, captura,
                [dialogo.Locator("tbody, tfoot"), dialogo.Locator("p, .texto-apoyo").Filter(new() { HasText = "desde" }), .. Fechas(dialogo)]);
            await CerrarConEscAsync($"Esc en «{titulo}»");
        }

        // El plan trae las 36 cuotas del crédito.
        await TeclaAsync("F7");
        var plan = await DialogoAbiertoAsync("F7 (plan de pagos)");
        await Expect(plan.Locator("tbody tr")).ToHaveCountAsync(36);
        await Expect(plan.Locator("tfoot th").First).ToHaveTextAsync("Total");
        await Expect(plan.Locator("tfoot")).ToContainTextAsync("3,000,000");
        await CerrarConEscAsync("Esc en el plan de pagos");

        // ---- Enter y el doble clic en el producto abren sus cuotas pendientes ----
        await productos.First.FocusAsync();
        await TeclaAsync("Enter");
        await Expect((await DialogoAbiertoAsync("Enter en el producto")).Locator(".e-dlg-header")).ToContainTextAsync("Cuotas pendientes");
        await CerrarConEscAsync("Esc tras Enter en el producto");
        await productos.First.Locator("td").First.DblClickAsync();
        await Expect((await DialogoAbiertoAsync("doble clic en el producto")).Locator(".e-dlg-header")).ToContainTextAsync("Cuotas pendientes");
        await CerrarConEscAsync("Esc tras el doble clic en el producto");

        // ---- Los movimientos se filtran: el desembolso es un débito; con «Sólo créditos» no queda ninguno ----
        await TeclaAsync("F8");
        var movimientos = await DialogoAbiertoAsync("F8 (movimientos)");
        await Expect(movimientos.Locator("tbody tr")).ToHaveCountAsync(1);
        await movimientos.Locator(".kit-campo", new() { HasText = "Tipo" }).Locator(".e-ddl").ClickAsync();
        await Pagina.Locator(".e-popup-open li", new() { HasText = "Sólo créditos" }).ClickAsync();
        await movimientos.GetByRole(AriaRole.Button, new() { Name = "Filtrar" }).ClickAsync();
        await Expect(movimientos.Locator("tr.kit-sin-filas")).ToContainTextAsync("Sin movimientos con esos filtros.");
        await CerrarConEscAsync("Esc en los movimientos filtrados");

        // ---- La simulación calcula lo de hoy, que es lo mismo que debe ----
        await TeclaAsync("Control+Alt+s");
        var simulacion = await DialogoAbiertoAsync("Ctrl+Alt+S (simular)");
        await simulacion.GetByRole(AriaRole.Button, new() { Name = "Simular" }).ClickAsync();
        await Expect(simulacion.Locator("h4")).ToContainTextAsync("Para cancelar el");
        await Expect(simulacion.Locator("tfoot th").Last).ToHaveTextAsync("3,000,000");
        await CerrarConEscAsync("Esc en la simulación");

        // ---- La vista: sin guardar no cambia nada; guardada, cambia las columnas y los centavos ----
        await VistaAsync(coop, productos);

        // ---- F9 abre el crédito por dentro, en una ventana sobre el estado de cuenta ----
        await TeclaAsync("F9");
        var credito = await DialogoAbiertoAsync("F9 (abrir el producto)");
        await Expect(credito.Locator(".e-dlg-content")).ToContainTextAsync("Deudor: Consulta Desembolso");
        await Expect(credito.Locator(".e-dlg-content")).ToContainTextAsync("3,000,000.00 COP");
        await CapturaDeAsync(credito, "credito-por-dentro", Fechas(credito));
        await CerrarConEscAsync("Esc en el crédito");
        (await Pagina.TitleAsync()).Should().StartWith("Estado de cuenta");

        // ---- F2 vuelve al buscador; ↑ ↓ recorren la lista y Enter elige ----
        // F2 apenas cerrado el crédito con Esc, sin esperar a que el diálogo termine de cerrarse.
        await tiempos.MedirAsync("F2", async () =>
        {
            await TeclaAsync("F2");
            await CursorEnAsync(Buscador, "F2");
        });
        // El buscador busca 200 ms después de la última tecla y cada respuesta vuelve a pintar la lista con la primera elegida: las
        // flechas van después de la respuesta de lo escrito completo.
        var busqueda = Pagina.WaitForResponseAsync(r => r.Url.Contains("/api/core/people/search?q=desem"));
        await tiempos.MedirAsync("apellido", () => DigitarAsync("desem", "apellido de las personas del piloto"), "desem".Length);
        await busqueda;
        await Expect(opciones).ToHaveCountAsync(2);
        await ElegidaAsync(0, "al buscar queda elegida la primera");
        // 036 (hallazgo de la etapa 1): el diálogo que se cerraba le quitaba el cursor al buscador unos 400 ms después de Esc, y cuando
        // llegaban los resultados el cursor ya no estaba ahí. Ahora sigue en el buscador y las flechas funcionan sin volver a él.
        await CursorEnAsync(Buscador, "al llegar los resultados");
        await tiempos.MedirAsync("↓ en la lista", async () =>
        {
            await TeclaAsync("ArrowDown");
            await ElegidaAsync(1, "↓ baja a la segunda");
        });
        await TeclaAsync("ArrowDown");
        await ElegidaAsync(1, "↓ en la última se queda en la última");
        await TeclaAsync("ArrowUp");
        await ElegidaAsync(0, "↑ sube a la primera");
        var primera = (await opciones.First.InnerTextAsync()).Trim();
        await TeclaAsync("Enter");
        await Expect(cabecera).ToContainTextAsync($"Documento {primera.Split(' ', '\n')[0]}");
        tiempos.Guardar(Salida);

        SinErrores();
    }

    private async Task RecorrerLaCuentaAsync(PilotoDeCartera coop)
    {
        await EntrarAsync(coop.Administrador);
        var cuenta = Guid.NewGuid();
        var hoy = DateTime.Today;
        await Pagina.RouteAsync(new Regex(@"/api/lending/person-statement\?"), async ruta =>
        {
            var original = await ruta.FetchAsync();
            var estado = JsonNode.Parse(await original.TextAsync())!;
            estado["productos"]!.AsArray().Add(JsonSerializer.SerializeToNode(new
            {
                clase = "Cuenta", publicId = cuenta, numero = "AP-000001", producto = "Aportes de prueba", naturaleza = "Aportes", rol = "Titular",
                estado = "Activa", saldo = 120000m, paraCancelar = 20000m, cuota = 35000m, valorVencido = 20000m, diasDeMora = 5,
            }));
            var totales = estado["totales"]!;
            totales["paraCancelarEnCreditos"] = totales["paraCancelar"]!.DeepClone();
            totales["aportesPendientes"] = 20000m;
            totales["paraCancelar"] = totales["paraCancelar"]!.GetValue<decimal>() + 20000m;
            await ruta.FulfillAsync(new() { Response = original, Body = estado.ToJsonString() });
        });
        object Cuota(string periodo, int dias, decimal pagado, string estado) => new
        {
            publicId = Guid.NewGuid(), accountPublicId = cuenta, accountNumber = "AP-000001", nature = "Contributions", period = periodo,
            dueDate = hoy.AddDays(dias).ToString("yyyy-MM-dd"), amount = 35000m, paid = pagado, pending = 35000m - pagado, status = estado,
            contributionShare = 30000m, permanentSavingsShare = 5000m,
        };
        await ResponderAsync("/contributions/installments", new { items = new[] { Cuota("P-1", -60, 35000m, "Paid"), Cuota("P-2", -5, 15000m, "PartiallyPaid"), Cuota("P-3", 25, 0m, "Pending") }, totalCount = 3, page = 1, pageSize = 200 });
        await ResponderAsync($"/{cuenta}/statement", new
        {
            accountPublicId = cuenta, number = "AP-000001", nature = 1, from = hoy.AddYears(-1).ToString("yyyy-MM-dd"), to = hoy.ToString("yyyy-MM-dd"),
            openingBalance = 70000m, interestCredited = 0m, withholding = 0m, gmf = 0m, closingBalance = 120000m,
            lines = new[]
            {
                new { valueDate = hoy.AddDays(-40).ToString("yyyy-MM-dd"), operationNumber = "OP-1", kind = "Deposit", amount = 60000m, withholding = 0m, gmf = 0m, balance = 130000m },
                new { valueDate = hoy.AddDays(-3).ToString("yyyy-MM-dd"), operationNumber = "OP-2", kind = "Withdrawal", amount = -10000m, withholding = 0m, gmf = 0m, balance = 120000m },
            },
            availableToday = new { balance = 120000m, holds = 0m, garnishments = 0m, pendingClearance = 0m, minimumBalance = 0m, available = 120000m },
        });

        await IrAsync("/cartera/estado-de-cuenta");
        await PonerCursorAsync(Buscador);
        await DigitarAsync(coop.DocumentoDeConsulta!, "documento de la persona");
        await Expect(Pagina.Locator(".lista-de-busqueda [role=option]")).ToHaveCountAsync(1);
        await TeclaAsync("Enter");
        var productos = Pagina.Locator(".erp-content table.data-grid tbody tr");
        await Expect(productos).ToHaveCountAsync(2);
        await ListaAsync();

        // ---- 2026-12-17 (pedido del dueño): el total para cancelar lleva los aportes pendientes y dice cuánto es de cada uno ----
        await Expect(Kpi("Total para cancelar")).ToHaveTextAsync("3,020,000");
        await Expect(Pagina.Locator(".kpi-card.destacada")).ToContainTextAsync("Créditos 3,000,000 + aportes 20,000");
        await Expect(Pagina.Locator(".conceptos-de-cuenta")).ToContainTextAsync("Cuotas de aportes pendientes");
        await CapturaAsync("con-aportes", [Pagina.Locator(".cabecera-de-persona .texto-apoyo"), .. Fechas(Pagina.Locator(".erp-content"))]);

        // ---- Ctrl+↓ y Ctrl+↑ mueven la elegida; el clic también ----
        var elegida = new Regex("fila-seleccionada");
        await Expect(productos.Nth(0)).ToHaveClassAsync(elegida);
        await TeclaAsync("Control+ArrowDown");
        await Expect(productos.Nth(1)).ToHaveClassAsync(elegida);
        await TeclaAsync("Control+ArrowUp");
        await Expect(productos.Nth(0)).ToHaveClassAsync(elegida);
        await productos.Nth(1).Locator("td").First.ClickAsync();
        await Expect(productos.Nth(1)).ToHaveClassAsync(elegida);
        await Expect(productos.Nth(0)).Not.ToHaveClassAsync(elegida);

        // ---- Las cuotas de la cuenta: pendientes con su total y lo vencido; pagadas ----
        await TeclaAsync("F3");
        var dialogo = await DialogoAbiertoAsync("F3 en la cuenta");
        await Expect(dialogo.Locator(".e-dlg-header")).ToContainTextAsync("Cuotas pendientes · Aportes de prueba AP-000001");
        await Expect(dialogo.Locator("tbody tr")).ToHaveCountAsync(2);
        await Expect(dialogo.Locator("tbody tr").First).ToContainTextAsync("Pagada en parte · vencida");
        (await dialogo.Locator("tfoot th").AllInnerTextsAsync()).Should().Equal("Total", "", "", "70,000", "60,000", "10,000", "15,000", "55,000", "");
        await CerrarConEscAsync("Esc en las cuotas de la cuenta");
        await TeclaAsync("F4");
        dialogo = await DialogoAbiertoAsync("F4 en la cuenta");
        await Expect(dialogo.Locator(".e-dlg-header")).ToContainTextAsync("Cuotas pagadas");
        await Expect(dialogo.Locator("tbody tr")).ToHaveCountAsync(1);
        await CerrarConEscAsync("Esc en las cuotas pagadas");

        // ---- Sus movimientos: saldo inicial, lo que entra y lo que sale ----
        await TeclaAsync("F8");
        dialogo = await DialogoAbiertoAsync("F8 en la cuenta");
        await Expect(dialogo.Locator("tbody tr")).ToHaveCountAsync(3);
        var celdas = (await dialogo.Locator("tbody tr").AllInnerTextsAsync()).Select(f => f.Split('\t').Select(c => c.Trim()).ToArray()).ToList();
        celdas[0][2].Should().Be("Saldo inicial");
        celdas[0][7].Should().Be("70,000");
        celdas[1][4].Should().Be("60,000", "lo que entra es crédito");
        celdas[2][3].Should().Be("10,000", "lo que sale es débito");
        celdas[2][7].Should().Be("120,000");
        await CerrarConEscAsync("Esc en los movimientos de la cuenta");

        // ---- Las secciones de la persona ----
        foreach (var (tecla, titulo) in new[]
                 {
                     ("Shift+F3", "Cuotas pendientes de todas las obligaciones"), ("Control+Alt+k", "Circulares y avisos de cobro"),
                     ("Control+Alt+g", "Gestiones de cobranza"), ("Control+Alt+o", "Solicitudes de crédito"),
                     ("Control+Alt+n", "Novedades y descuentos"), ("Control+Alt+u", "Cupo de crédito"),
                 })
        {
            await TeclaAsync(tecla);
            dialogo = await DialogoAbiertoAsync($"{tecla} ({titulo})");
            await Expect(dialogo.Locator(".e-dlg-header")).ToHaveTextAsync($"{titulo} · Consulta Desembolso");
            await CerrarConEscAsync($"Esc en «{titulo}»");
        }

        SinErrores();
    }

    private Task ResponderAsync(string finDeLaRuta, object respuesta) =>
        Pagina.RouteAsync(new Regex(Regex.Escape(finDeLaRuta) + @"(\?.*)?$"), r => r.Request.Method == "GET"
            ? r.FulfillAsync(new() { ContentType = "application/json", Body = JsonSerializer.Serialize(respuesta) })
            : r.FallbackAsync());

    private async Task VistaAsync(PilotoDeCartera coop, ILocator productos)
    {
        var titulos = Pagina.Locator(".erp-content table.data-grid thead th");
        var antes = await titulos.AllInnerTextsAsync();
        try
        {
            await TeclaAsync("Control+Alt+c");
            var vista = await DialogoAbiertoAsync("Ctrl+Alt+C (vista)");
            await Pagina.Mouse.MoveAsync(0, 0); // el cursor del doble clic deja resaltada la casilla que le queda debajo
            await CapturaDeAsync(vista, "vista");
            await vista.GetByText("Ver centavos").ClickAsync();
            await vista.GetByRole(AriaRole.Button, new() { Name = "Cancelar" }).ClickAsync();
            await vista.WaitForAsync(new() { State = WaitForSelectorState.Hidden });
            await Expect(Kpi("Saldo de créditos")).ToHaveTextAsync("3,000,000");

            await Pagina.Locator(".page-header").GetByRole(AriaRole.Button, new() { Name = "Vista" }).ClickAsync();
            vista = await DialogoAbiertoAsync("Vista (con el ratón)");
            await vista.GetByText("Ver centavos").ClickAsync();
            await vista.Locator(".rejilla-checks .e-checkbox-wrapper:has(.e-check)").First.ClickAsync();
            await vista.GetByRole(AriaRole.Button, new() { Name = "Guardar" }).ClickAsync();
            await vista.WaitForAsync(new() { State = WaitForSelectorState.Hidden });
            await Expect(Kpi("Saldo de créditos")).ToHaveTextAsync("3,000,000.00");
            await Expect(productos.First).ToContainTextAsync("3,000,000.00");
            await Expect(titulos).ToHaveCountAsync(antes.Count - 1);

            // 2026-12-17: en la hoja vertical de fábrica no cabe otra columna ancha; en la horizontal, sí.
            await TeclaAsync("Control+Alt+c");
            vista = await DialogoAbiertoAsync("Ctrl+Alt+C (la hoja)");
            var oficina = vista.Locator(".rejilla-checks").Nth(1).Locator(".e-checkbox-wrapper", new() { HasText = "Oficina" }).Locator("input");
            await Expect(oficina).ToBeDisabledAsync();
            await vista.Locator(".kit-campo", new() { HasText = "Hoja" }).Locator(".e-ddl").ClickAsync();
            await Pagina.Locator(".e-popup-open li", new() { HasText = "Horizontal" }).ClickAsync();
            await Expect(oficina).ToBeEnabledAsync();
            await vista.GetByRole(AriaRole.Button, new() { Name = "Cancelar" }).ClickAsync();
            await vista.WaitForAsync(new() { State = WaitForSelectorState.Hidden });
        }
        finally
        {
            await PreferenciasAsync(coop.Token, new()
            {
                ["cartera.estado-de-cuenta.columnas"] = "[]",
                ["cartera.estado-de-cuenta.decimales"] = "no",
                ["cartera.estado-de-cuenta.columnas-hoja"] = "[]",
                ["cartera.estado-de-cuenta.hoja"] = "vertical",
            }); // sin columnas elegidas valen las de por defecto
        }
    }

    private ILocator Kpi(string rotulo) =>
        Pagina.Locator(".erp-content .kpi-card").Filter(new() { Has = Pagina.Locator(".kpi-label", new() { HasTextRegex = new Regex($"^{Regex.Escape(rotulo)}$") }) }).Locator(".kpi-value");

    /// <summary>Comprueba cuál opción de la lista del buscador quedó elegida (después de que la pantalla se asiente).</summary>
    private async Task ElegidaAsync(int esperada, string paso)
    {
        await Pagina.EvaluateAsync("() => new Promise(r => requestAnimationFrame(() => requestAnimationFrame(r)))");
        const string Guion = "() => [...document.querySelectorAll('.lista-de-busqueda [role=option]')].findIndex(e => e.getAttribute('aria-selected') === 'true')";
        try
        {
            await Pagina.WaitForFunctionAsync($"n => ({Guion})() === n", esperada, new() { Timeout = 5_000 });
        }
        catch (TimeoutException)
        {
            throw new Xunit.Sdk.XunitException($"{paso}: debía quedar elegida la opción {esperada} y quedó la {await Pagina.EvaluateAsync<int>(Guion)}.");
        }
    }
}
