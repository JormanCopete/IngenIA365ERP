using IngenIA365ERP.API.IntegrationTests.Inventory;
using IngenIA365ERP.API.IntegrationTests.Lending;
using IngenIA365ERP.Navegador.Tests.Infraestructura;
using IngenIA365ERP.Navegador.Tests.Siembra;
using Microsoft.Playwright;
using Xunit.Abstractions;
using static Microsoft.Playwright.Assertions;

namespace IngenIA365ERP.Navegador.Tests.Recorridos;

/// <summary>
/// Feature 036 (T416): el recorrido de Productos con el interruptor encendido, sobre la versión hecha con el kit. Es el mismo de
/// <see cref="ProductosRecorrido"/>, con las mismas teclas y el mismo resultado: buscar, abrir la ficha, recorrerla con Enter hasta
/// «Guardar datos», guardar con otro Enter, ver cada pestaña y volver. Además abre «Nuevo producto» y lo cierra con Esc. Cambian sólo
/// los selectores (los campos del kit llevan el rótulo unido al control, no envuelto) y las capturas, que son las suyas. Lo que pidió la
/// revisión del #505 también se exige: «Abrir» se apaga al buscar; Enter y el doble clic sobre «Estado» lo pulsan a él y no abren la
/// ficha; Ctrl+Enter en el motivo no cambia el estado; Enter en la última lista de una pestaña no la abre; y otro producto en la misma
/// ficha empieza en «Datos» con sus propias imágenes. El interruptor
/// se enciende con la preferencia del usuario y se apaga al terminar, pase o falle: los demás recorridos ven la versión de hoy. Al
/// terminar, P1 vuelve a la referencia y al peso que tenía, para que el orden de este recorrido y el de hoy no cambie lo que captura
/// el otro. En el peso, «0.125» es 0,125 kg (decisión del dueño, 2026-12-14).
/// </summary>
[Collection(ColeccionDeNavegador.Nombre)]
public sealed class ProductosConElKitRecorrido(ProductoCompleto producto, ITestOutputHelper salida) : Recorrido(producto, salida, "productos-kit")
{
    private const string Buscador = "input[placeholder^='Código, nombre, referencia, marca o código de barras']";

    private static readonly System.Text.RegularExpressions.Regex CodigoDeBarras = new(@"^\s*(770|177)\d{9}\s*$");

    [Fact]
    public async Task Con_el_kit_buscar_abrir_la_ficha_cambiar_un_dato_y_volver()
    {
        var coop = await PilotoComercial.PrepararAsync(Producto);
        var p1 = coop.Ventas.Inv.P("P1").Id;
        var (referenciaDeAntes, pesoDeAntes) = await ComoEstabaAsync(coop, p1);
        await VentanasDelUsuarioAsync(coop, "[\"productos\"]");
        try
        {
            await RecorrerAsync(coop);
        }
        finally
        {
            await VentanasDelUsuarioAsync(coop, "[]");
            await DevolverComoEstabaAsync(coop, p1, referenciaDeAntes, pesoDeAntes);
        }
    }

    private async Task RecorrerAsync(PilotoComercial coop)
    {
        await EntrarAsync(coop.Administrador);
        await IrAsync("/inventario/productos");

        var filas = Pagina.Locator(".erp-content .e-gridcontent tr.e-row");
        var pestanaActiva = Pagina.Locator(".erp-content .e-content .e-item.e-active");
        var referencia = $"REF-{DateTime.UtcNow:HHmmss}";
        var tiempos = new Tiempos("productos-kit");

        // ---- La lista: es la del kit (molde «Lista con ficha») ----
        await Expect(Pagina.Locator(".erp-content h1").First).ToHaveTextAsync("Productos");
        await Expect(filas).ToHaveCountAsync(7);
        var codigosDeBarras = Pagina.Locator(".erp-content").GetByText(CodigoDeBarras);
        // La referencia de P1 la cambia cada corrida de un recorrido de Productos (este o el de hoy, según cuál corra antes): la columna
        // va tapada entera, tenga texto o no.
        await CapturaAsync("lista", codigosDeBarras, filas.Locator("td:nth-child(3)"));

        // ---- El alta se abre en su diálogo; Enter avanza por sus campos sin guardar (como en la versión de hoy) y Esc la cierra ----
        await Pagina.GetByRole(AriaRole.Button, new() { Name = "Nuevo producto" }).ClickAsync();
        var alta = await DialogoAbiertoAsync("Nuevo producto");
        await Expect(alta.Locator(".e-dlg-header")).ToHaveTextAsync("Nuevo producto");
        await CapturaDeAsync(alta, "alta");
        await Campo("Nombre").FocusAsync();
        await CursorEnCampoAsync("Nombre", "el nombre del alta");
        await DigitarAsync("PRODUCTO DE PRUEBA", "el nombre del alta");
        await TeclaAsync("Enter");
        await CursorEnCampoAsync("Clase", "Enter en el nombre del alta");
        // El SfDialog pulsaría su botón principal unos milisegundos después del Enter: se le da tiempo y se comprueba que no guardó
        // ni avisó nada (sin categoría, guardar avisaría lo que falta, y el aviso dura segundos). Se cuenta en ese momento, sin
        // esperar: una espera daría por bueno un aviso que ya se fue.
        await Pagina.WaitForTimeoutAsync(300);
        await ListaAsync();
        (await Pagina.Locator(".e-toast:visible").CountAsync()).Should().Be(0, "Enter en el alta sólo avanza: no intenta guardar");
        await Expect(alta).ToBeVisibleAsync();
        await CerrarConEscAsync("Esc en el alta");
        await CursorEnBotonAsync("Nuevo producto", "Esc devuelve el cursor al botón que abrió el alta");

        // ---- «Abrir» abre el producto elegido mientras siga a la vista: buscar trae otra lista y lo suelta (revisión del #505) ----
        // El nombre accesible lleva delante el glifo del ícono: se busca dentro de la barra de la lista, donde ningún otro dice «Abrir».
        var abrir = Pagina.GetByRole(AriaRole.Toolbar, new() { Name = "Acciones de productos" }).GetByRole(AriaRole.Button, new() { Name = "Abrir" });
        await Expect(abrir).ToBeDisabledAsync();
        await filas.Nth(1).Locator("td").Nth(1).ClickAsync();
        await Expect(abrir).ToBeEnabledAsync();

        // ---- La búsqueda: desde la tercera letra busca sola y resalta lo buscado ----
        await PonerCursorAsync(Buscador);
        await tiempos.MedirAsync("buscar", () => DigitarAsync("JABON", "buscar el producto"), "JABON".Length);
        await Expect(filas).ToHaveCountAsync(1);
        await Expect(filas.First).ToContainTextAsync("P1");
        (await filas.First.Locator("mark.coincidencia").First.InnerTextAsync()).Should().Be("JABON", "lo buscado queda resaltado");
        await Expect(abrir).ToBeDisabledAsync();

        // ---- Enter y el doble clic sobre un botón de la fila lo pulsan a él y no abren la ficha (revisión del #505) ----
        var botonEstado = filas.First.GetByRole(AriaRole.Button, new() { Name = "Estado", Exact = true });
        await botonEstado.FocusAsync();
        await TeclaAsync("Enter");
        var estado = await DialogoAbiertoAsync("Enter en «Estado» de la fila");
        await Expect(estado.Locator(".e-dlg-header")).ToContainTextAsync("Estado de P1");
        Pagina.Url.Should().EndWith("/inventario/productos", "Enter en «Estado» no abre la ficha");
        // Ctrl+Enter en el motivo no cambia el estado, como en la versión de hoy: lo cambia el botón.
        await estado.Locator("textarea").FocusAsync();
        await DigitarAsync("Motivo de prueba", "el motivo del estado");
        await TeclaAsync("Control+Enter");
        await Pagina.WaitForTimeoutAsync(300);
        await ListaAsync();
        (await Pagina.Locator(".e-toast:visible").CountAsync()).Should().Be(0, "Ctrl+Enter en el motivo no cambia el estado");
        await Expect(estado).ToBeVisibleAsync();
        await CerrarConEscAsync("Esc en el estado");
        await botonEstado.DblClickAsync();
        await DialogoAbiertoAsync("doble clic en «Estado» de la fila");
        Pagina.Url.Should().EndWith("/inventario/productos", "el doble clic en «Estado» no abre la ficha");
        await CerrarConEscAsync("Esc en el estado");

        // ---- La ficha ----
        await filas.First.Locator("a").ClickAsync();
        await Pagina.WaitForURLAsync(new System.Text.RegularExpressions.Regex("/inventario/productos/[0-9a-f-]{36}$"));
        await ListaAsync();
        await Expect(Pagina.Locator(".erp-content h1").First).ToHaveTextAsync("P1 · JABON EN BARRA");
        await CapturaAsync("ficha-datos", Campo("Referencia"));

        // ---- El guion de teclado, el mismo de la versión de hoy: Enter recorre la ficha hasta el botón y otro Enter guarda ----
        await Campo("Nombre").FocusAsync();
        await CursorEnCampoAsync("Nombre", "inicio");
        await tiempos.MedirAsync("Enter en «Nombre *»", async () =>
        {
            await TeclaAsync("Enter");
            await CursorEnCampoAsync("Nombre corto", "Enter en el nombre");
        });
        await tiempos.MedirAsync("Enter en «Nombre corto»", async () =>
        {
            await TeclaAsync("Enter");
            await CursorEnCampoAsync("Referencia", "Enter en el nombre corto");
        });
        await TeclaAsync("Control+A");
        await tiempos.MedirAsync("referencia", () => DigitarAsync(referencia, "referencia"), referencia.Length);
        string[] siguientes = ["Categoría", "Marca", "Peso (kg)", "Volumen (l)", "Controla lote", "Controla serie", "Se compra", "Se vende", "El precio se digita en la venta"];
        var anterior = "Referencia";
        foreach (var etiqueta in siguientes)
        {
            await tiempos.MedirAsync($"Enter en «{anterior}»", async () =>
            {
                await TeclaAsync("Enter");
                await CursorEnCampoAsync(etiqueta, $"Enter en «{anterior}»");
            });
            anterior = etiqueta;
        }
        await tiempos.MedirAsync($"Enter en «{anterior}»", async () =>
        {
            await TeclaAsync("Enter");
            await CursorEnBotonAsync("Guardar datos", "Enter en el último campo");
        });
        tiempos.Guardar(Salida);

        // 036 (decisión del dueño, 2026-12-14): en el peso, «0.125» es 0,125 kg (un número que empieza por cero no es de miles). Va
        // después de medir los tiempos, para que el guion siga igual al de la versión de hoy.
        await Campo("Peso (kg)").FocusAsync();
        await TeclaAsync("Control+A");
        await DigitarAsync("0.125", "peso con punto decimal");
        await Campo("Volumen (l)").FocusAsync();
        await Expect(Campo("Peso (kg)")).ToHaveValueAsync("0,1250");
        await Pagina.GetByRole(AriaRole.Button, new() { Name = "Guardar datos" }).FocusAsync();
        await TeclaAsync("Enter");
        await AvisoAsync("Datos guardados.");
        await ListaAsync();

        // Quedó guardado: por la API.
        using (var http = Producto.Api.CreateClient())
        {
            var id = Pagina.Url[(Pagina.Url.LastIndexOf('/') + 1)..];
            var guardado = await InventarioE2E.GetAsync(http, coop.Token, $"/api/inventory/products/{id}");
            guardado.GetProperty("reference").GetString().Should().Be(referencia);
            guardado.GetProperty("weight").GetDecimal().Should().Be(0.125m, "«0.125» en el peso es 0,125 kg, no 125");
        }

        // El aviso «Datos guardados.» dura tres segundos: se espera a que se vaya para que las capturas de las pestañas no dependan del
        // reloj (con los pasos de la revisión del #505 ya no salía en la de Impuestos y sí en las dos anteriores).
        await Expect(Pagina.Locator(".e-toast:visible")).ToHaveCountAsync(0, new() { Timeout = 10_000 });

        // ---- Cada pestaña ----
        foreach (var (pestana, captura, texto) in new[]
                 {
                     ("Unidades", "ficha-unidades", "La unidad base es UND"),
                     ("Códigos de barras", "ficha-codigos-de-barras", coop.Ventas.Inv.P("P1").CodigoDeBarras),
                     ("Impuestos", "ficha-impuestos", "IVA en la venta"),
                     ("Imágenes", "ficha-imagenes", "Sin soportes"),
                     ("Grupo contable", "ficha-grupo-contable", "Grupo vigente"),
                 })
        {
            await Pagina.Locator(".erp-content .e-tab-header .e-toolbar-item", new() { HasText = pestana }).ClickAsync();
            // Las pestañas del kit conservan lo pintado (LoadOn Demand): mientras SfTab anima el cambio, la que se va y la que llega
            // están activas a la vez. Se espera a que quede una.
            await Expect(pestanaActiva).ToHaveCountAsync(1);
            await Expect(pestanaActiva).ToContainTextAsync(texto);
            await CapturaAsync(captura, codigosDeBarras);
            // Enter en la última lista de una pestaña sin botón principal no la abre: no hace nada, como en la versión de hoy.
            if (pestana == "Códigos de barras") await EnterNoAbreLaListaAsync("Empaque");
            if (pestana == "Impuestos") await EnterNoAbreLaListaAsync("Concepto de retención");
        }

        // ---- Otro producto en la misma ficha, como al seguir un enlace de ella (la plantilla de una variante, un componente): empieza
        // en «Datos» y sus imágenes son las suyas (revisión del #505) ----
        var p2 = coop.Ventas.Inv.P("P2").Id;
        await Pagina.EvaluateAsync("u => Blazor.navigateTo(u)", $"/inventario/productos/{p2}");
        await Expect(Pagina.Locator(".erp-content h1").First).ToContainTextAsync("P2 · ");
        await ListaAsync();
        await Expect(Pagina.Locator(".erp-content .e-tab-header .e-toolbar-item.e-active")).ToHaveTextAsync("Datos");
        await Pagina.RunAndWaitForRequestAsync(
            () => Pagina.Locator(".erp-content .e-tab-header .e-toolbar-item", new() { HasText = "Imágenes" }).ClickAsync(),
            r => r.Url.Contains($"ownerEntityPublicId={p2}"), new() { Timeout = 10_000 });
        await Expect(pestanaActiva).ToHaveCountAsync(1);
        await Expect(pestanaActiva).ToContainTextAsync("Sin soportes");

        // ---- Volver a la lista ----
        await Pagina.GetByRole(AriaRole.Button, new() { Name = "Volver a productos" }).ClickAsync();
        await Pagina.WaitForURLAsync(new System.Text.RegularExpressions.Regex("/inventario/productos$"));
        await Expect(filas).ToHaveCountAsync(7);
        await Expect(filas.First).ToContainTextAsync(referencia);

        SinErrores();
    }

    private async Task<(string? Referencia, decimal? Peso)> ComoEstabaAsync(PilotoComercial coop, Guid producto)
    {
        using var http = Producto.Api.CreateClient();
        var p = await InventarioE2E.GetAsync(http, coop.Token, $"/api/inventory/products/{producto}");
        return (p.GetProperty("reference").GetString(),
                p.TryGetProperty("weight", out var w) && w.ValueKind == System.Text.Json.JsonValueKind.Number ? w.GetDecimal() : null);
    }

    /// <summary>
    /// Guarda el producto con la referencia y el peso que tenía y todo lo demás como está: lo mismo que manda la ficha al guardar.
    /// </summary>
    private async Task DevolverComoEstabaAsync(PilotoComercial coop, Guid producto, string? referencia, decimal? peso)
    {
        using var http = Producto.Api.CreateClient();
        var p = await InventarioE2E.GetAsync(http, coop.Token, $"/api/inventory/products/{producto}");
        static Guid? Id(System.Text.Json.JsonElement e, string nombre) =>
            e.TryGetProperty(nombre, out var r) && r.ValueKind == System.Text.Json.JsonValueKind.Object ? r.GetProperty("publicId").GetGuid() : null;
        static decimal? Numero(System.Text.Json.JsonElement e, string nombre) =>
            e.TryGetProperty(nombre, out var n) && n.ValueKind == System.Text.Json.JsonValueKind.Number ? n.GetDecimal() : null;
        await InventarioE2E.ExitoAsync(http, coop.Token, HttpMethod.Put, $"/api/inventory/products/{producto}", new
        {
            name = p.GetProperty("name").GetString(), shortName = p.GetProperty("shortName").GetString(), description = (string?)null,
            categoryPublicId = Id(p, "category"), brandPublicId = Id(p, "brand"), baseUnitPublicId = Id(p, "baseUnit"),
            accountingGroupPublicId = Id(p, "accountingGroup"), vatSaleTreatment = p.GetProperty("vatSaleTreatment").GetInt32(),
            withholdingConceptPublicId = Id(p, "withholdingConcept"), reference = referencia,
            weight = peso, volume = Numero(p, "volume"),
            tracksLot = p.GetProperty("tracksLot").GetBoolean(), tracksSerial = p.GetProperty("tracksSerial").GetBoolean(),
            tracksExpiry = p.GetProperty("tracksExpiry").GetBoolean(), isPurchasable = p.GetProperty("isPurchasable").GetBoolean(),
            isSellable = p.GetProperty("isSellable").GetBoolean(), kind = (int?)null,
            priceEnteredAtSale = p.GetProperty("priceEnteredAtSale").GetBoolean(),
        });
    }

    /// <summary>Enciende o apaga ventanas nuevas para el administrador del piloto (su preferencia <c>ui.ventanas-nuevas</c>).</summary>
    private async Task VentanasDelUsuarioAsync(PilotoComercial coop, string ventanas)
    {
        using var http = Producto.Api.CreateClient();
        using var respuesta = await CarteraE2E.ConClaveAsync(http, coop.Token, HttpMethod.Put, "/api/profile/preferencias",
            new { preferencias = new Dictionary<string, string> { ["ui.ventanas-nuevas"] = ventanas } });
        respuesta.IsSuccessStatusCode.Should().BeTrue($"las ventanas nuevas del usuario ({ventanas}): «{await respuesta.Content.ReadAsStringAsync()}»");
    }

    /// <summary>El control de un campo del kit por su rótulo exacto (sin el asterisco de obligatorio): el rótulo dice su id en <c>for</c>.</summary>
    private ILocator Campo(string etiqueta) =>
        Pagina.Locator(".kit-campo").Filter(new()
        {
            Has = Pagina.Locator("label[for]", new() { HasTextRegex = new System.Text.RegularExpressions.Regex($@"^\s*{System.Text.RegularExpressions.Regex.Escape(etiqueta)}\s*\*?\s*$") }),
        }).First.Locator("input").First;

    /// <summary>Enter en la lista del kit con ese rótulo, la última de su pestaña: la lista no se abre y el cursor no se mueve.</summary>
    private async Task EnterNoAbreLaListaAsync(string etiqueta)
    {
        var lista = Pagina.Locator(".kit-campo").Filter(new()
        {
            Has = Pagina.Locator("label[for]", new() { HasTextRegex = new System.Text.RegularExpressions.Regex($@"^\s*{System.Text.RegularExpressions.Regex.Escape(etiqueta)}\s*\*?\s*$") }),
        }).First.Locator(".e-ddl[role='combobox']");
        await lista.FocusAsync();
        await CursorEnCampoAsync(etiqueta, $"el cursor en «{etiqueta}»");
        await TeclaAsync("Enter");
        await Pagina.WaitForTimeoutAsync(300);
        (await Pagina.Locator(".e-ddl.e-popup-open").CountAsync()).Should().Be(0, $"Enter en «{etiqueta}», la última lista de la pestaña, no la abre");
        await CursorEnCampoAsync(etiqueta, $"Enter en «{etiqueta}»");
    }

    /// <summary>Comprueba que el cursor quedó en el campo del kit con ese rótulo exacto (sin el asterisco de obligatorio).</summary>
    private async Task CursorEnCampoAsync(string etiqueta, string paso)
    {
        try
        {
            await Pagina.WaitForFunctionAsync("""
                t => {
                  const e = document.activeElement;
                  const c = e && e !== document.body && e.closest('.kit-campo');
                  const r = c && c.querySelector('label[for], .e-label');
                  return !!r && r.innerText.replace(/\*/g, '').replace(/\s+/g, ' ').trim() === t;
                }
                """, etiqueta, new PageWaitForFunctionOptions { Timeout = 10_000 });
        }
        catch (TimeoutException)
        {
            throw new Xunit.Sdk.XunitException($"{paso}: el cursor debía quedar en «{etiqueta}» y quedó en «{await Teclado.FocoAsync(Pagina)}».");
        }
        await Pagina.EvaluateAsync("() => new Promise(r => requestAnimationFrame(() => requestAnimationFrame(r)))");
    }
}
