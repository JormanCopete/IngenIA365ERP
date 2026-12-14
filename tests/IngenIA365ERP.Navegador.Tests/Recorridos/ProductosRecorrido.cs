using IngenIA365ERP.API.IntegrationTests.Inventory;
using IngenIA365ERP.Navegador.Tests.Infraestructura;
using IngenIA365ERP.Navegador.Tests.Siembra;
using Microsoft.Playwright;
using Xunit.Abstractions;
using static Microsoft.Playwright.Assertions;

namespace IngenIA365ERP.Navegador.Tests.Recorridos;

/// <summary>
/// Recorrido 2 — Productos (<c>/inventario/productos</c> y su ficha): buscar un producto, abrir la ficha, recorrerla con Enter,
/// cambiar un dato y guardar, ver cada pestaña y volver a la lista. Anota los tiempos del guion de teclado (<see cref="Tiempos"/>) para
/// compararlos con los de la versión con el kit (<see cref="ProductosConElKitRecorrido"/>).
/// </summary>
[Collection(ColeccionDeNavegador.Nombre)]
public sealed class ProductosRecorrido(ProductoCompleto producto, ITestOutputHelper salida) : Recorrido(producto, salida, "productos")
{
    private const string Buscador = "input[placeholder^='Código, nombre, referencia, marca o código de barras']";

    private static readonly System.Text.RegularExpressions.Regex CodigoDeBarras = new(@"^\s*(770|177)\d{9}\s*$");

    [Fact]
    public async Task Buscar_abrir_la_ficha_cambiar_un_dato_y_volver()
    {
        var coop = await PilotoComercial.PrepararAsync(Producto);
        await EntrarAsync(coop.Administrador);
        await IrAsync("/inventario/productos");

        var filas = Pagina.Locator(".erp-content tbody tr");
        var pestanaActiva = Pagina.Locator(".erp-content .e-content .e-item.e-active");
        var referencia = $"REF-{DateTime.UtcNow:HHmmss}";
        var tiempos = new Tiempos("productos");

        // ---- La lista y la búsqueda: desde la tercera letra busca sola ----
        await Expect(filas).ToHaveCountAsync(7);
        // Los códigos de barras de la siembra (de unidad y de caja) cambian en cada corrida: van tapados.
        var codigosDeBarras = Pagina.Locator(".erp-content").GetByText(CodigoDeBarras);
        await CapturaAsync("lista", codigosDeBarras);
        await PonerCursorAsync(Buscador);
        await tiempos.MedirAsync("buscar", () => DigitarAsync("JABON", "buscar el producto"), "JABON".Length);
        await Expect(filas).ToHaveCountAsync(1);
        await Expect(filas.First).ToContainTextAsync("P1");
        (await filas.First.Locator("mark.coincidencia").InnerTextAsync()).Should().Be("JABON", "lo buscado queda resaltado");

        // ---- La ficha ----
        await filas.First.Locator("a").ClickAsync();
        await Pagina.WaitForURLAsync(new System.Text.RegularExpressions.Regex("/inventario/productos/[0-9a-f-]{36}$"));
        await ListaAsync();
        await Expect(Pagina.Locator(".erp-content h3").First).ToHaveTextAsync("P1 · JABON EN BARRA");
        await CapturaAsync("ficha-datos", Campo("Referencia"));

        // ---- El guion de teclado: Enter recorre la ficha hasta el botón y otro Enter guarda ----
        await Campo("Nombre *").FocusAsync();
        await CursorEnEtiquetaAsync("Nombre *", "inicio");
        await tiempos.MedirAsync("Enter en «Nombre *»", async () =>
        {
            await TeclaAsync("Enter");
            await CursorEnEtiquetaAsync("Nombre corto", "Enter en el nombre");
        });
        await tiempos.MedirAsync("Enter en «Nombre corto»", async () =>
        {
            await TeclaAsync("Enter");
            await CursorEnEtiquetaAsync("Referencia", "Enter en el nombre corto");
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
                await CursorEnEtiquetaAsync(etiqueta, $"Enter en «{anterior}»");
            });
            anterior = etiqueta;
        }
        await tiempos.MedirAsync($"Enter en «{anterior}»", async () =>
        {
            await TeclaAsync("Enter");
            await CursorEnBotonAsync("Guardar datos", "Enter en el último campo");
        });
        tiempos.Guardar(Salida);
        await TeclaAsync("Enter");
        await AvisoAsync("Datos guardados.");
        await ListaAsync();

        // Quedó guardado: por la API y al volver a abrir.
        using (var http = Producto.Api.CreateClient())
        {
            var id = Pagina.Url[(Pagina.Url.LastIndexOf('/') + 1)..];
            var guardado = await InventarioE2E.GetAsync(http, coop.Token, $"/api/inventory/products/{id}");
            guardado.GetProperty("reference").GetString().Should().Be(referencia);
        }

        // ---- Cada pestaña ----
        foreach (var (pestana, captura, texto) in new[]
                 {
                     ("Unidades", "ficha-unidades", "La unidad base es UND"),
                     ("Códigos De Barras", "ficha-codigos-de-barras", coop.Ventas.Inv.P("P1").CodigoDeBarras),
                     ("Impuestos", "ficha-impuestos", "IVA en la venta"),
                     ("Imágenes", "ficha-imagenes", "Sin soportes"),
                     ("Grupo Contable", "ficha-grupo-contable", "Grupo vigente"),
                 })
        {
            await Pagina.Locator(".erp-content .e-tab-header .e-toolbar-item", new() { HasText = pestana }).ClickAsync();
            await Expect(pestanaActiva).ToContainTextAsync(texto);
            await CapturaAsync(captura, codigosDeBarras);
        }

        // ---- Volver a la lista ----
        await Pagina.GetByRole(AriaRole.Link, new() { Name = "Volver a productos" }).ClickAsync();
        await Pagina.WaitForURLAsync(new System.Text.RegularExpressions.Regex("/inventario/productos$"));
        await Expect(filas).ToHaveCountAsync(7);
        await Expect(filas.First).ToContainTextAsync(referencia);

        SinErrores();
    }

    /// <summary>El campo de la ficha por el texto de su etiqueta (la etiqueta envuelve al campo).</summary>
    private ILocator Campo(string etiqueta) =>
        Pagina.Locator(".erp-content label", new() { HasText = etiqueta }).First.Locator("input, select").First;

    private Task CursorEnEtiquetaAsync(string etiqueta, string paso) => CursorDentroDeAsync("label", etiqueta, paso);
}
