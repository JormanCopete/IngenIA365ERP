using IngenIA365ERP.API.IntegrationTests.Accounting;
using IngenIA365ERP.Navegador.Tests.Infraestructura;
using IngenIA365ERP.Navegador.Tests.Siembra;
using Microsoft.Playwright;
using Xunit.Abstractions;
using static Microsoft.Playwright.Assertions;

namespace IngenIA365ERP.Navegador.Tests.Recorridos;

/// <summary>
/// Feature 036 (T436): cuánto cuesta digitar en un comprobante de 30 líneas, con la pantalla de hoy y con la del kit, que lleva tres listas
/// desplegables por línea (90). Es el mismo borrador en las dos. Sólo mide: no pone un límite; las cifras van a la lista de aprobación.
/// </summary>
[Collection(ColeccionDeNavegador.Nombre)]
public sealed class LineasDelComprobanteRecorrido(ProductoCompleto producto, ITestOutputHelper salida) : RecorridoDelComprobante(producto, salida, "lineas-del-comprobante")
{
    private const int Cuantas = 30;

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Digitar_en_treinta_lineas(bool conElKit)
    {
        var coop = await PilotoDelComprobante.PrepararAsync(Producto);
        Guid borrador;
        using (var http = Producto.Api.CreateClient())
        {
            // De a tres: la que pide tercero y cruce, la que pide centro y la que no pide nada.
            object[] lineas = [.. Enumerable.Range(0, Cuantas).Select(i => (i % 3) switch
            {
                0 => ContabilidadE2E.Linea(PilotoDelComprobante.Cartera, coop.Principal, 1000m, 0m, coop.Uno, "FV", $"{800 + i}", $"Línea {i + 1}"),
                1 => ContabilidadE2E.Linea(ContabilidadE2E.GastoSeguros, coop.Principal, 1000m, 0m, detalle: $"Línea {i + 1}"),
                _ => ContabilidadE2E.Linea(ContabilidadE2E.CajaNorte, coop.Principal, 0m, 2000m, detalle: $"Línea {i + 1}"),
            })];
            borrador = await ContabilidadE2E.BorradorAsync(http, coop.Token, DateOnly.FromDateTime(DateTime.Today), "Treinta líneas", lineas, admiteErrores: true);
        }
        await EnLaVersionAsync(coop.Token, conElKit, async () =>
        {
            await EntrarAsync(coop.Administrador);
            await RecorrerAsync(borrador, new Tiempos(conElKit ? "comprobante-30-lineas-kit" : "comprobante-30-lineas"));
        });
        SinErrores();
    }

    private async Task RecorrerAsync(Guid borrador, Tiempos tiempos)
    {
        await IrAsync($"/contabilidad/comprobantes/{borrador}");
        await Expect(Lineas).ToHaveCountAsync(Cuantas);
        await Expect(Contenido.Locator(".ventana-del-kit")).ToHaveCountAsync(ConElKit ? 1 : 0);
        await Expect(Lineas.Locator("select, .e-ddl")).ToHaveCountAsync(Cuantas * 3);
        await ListaAsync();
        Cronometro = tiempos;
        foreach (var linea in (int[])[1, 2, 3, 14, 15])
        {
            await ListaDe(linea, Sucursal).FocusAsync();
            await CursorEnCeldaAsync(linea, Sucursal, $"foco en la sucursal de la línea {linea}");
            await TeclaAsync("Enter");
            await CursorEnCeldaAsync(linea, Debito, "Enter en la sucursal");
            await DigitarValorAsync("125000", "débito");
            await TeclaAsync("Enter");
            await CursorEnCeldaAsync(linea, Credito, "Enter en el débito cambiado");
            await TeclaAsync("Enter");
            await CursorEnCeldaAsync(linea, Detalle, "Enter en el crédito");
            await DigitarAsync("Detalle de la prueba", "detalle");
            // Lo que valida y se guarda solo sale 600 ms después: que no caiga en la medida de la línea siguiente.
            await Celda(linea, Detalle).Locator("input").BlurAsync();
            await Task.Delay(900);
            await ListaAsync();
        }
        // Enter en el detalle de la última línea abre otra: se dibuja una línea nueva con sus tres listas.
        for (var ultima = Cuantas; ultima < Cuantas + 5; ultima++)
        {
            await Celda(ultima, Detalle).Locator("input").FocusAsync();
            await TeclaAsync("Enter");
            await CursorEnCeldaAsync(ultima + 1, Cuenta, "Enter en el detalle de la última: línea nueva");
            await Task.Delay(900);
            await ListaAsync();
        }
        Cronometro = null;
        tiempos.Guardar(Salida);
    }
}
