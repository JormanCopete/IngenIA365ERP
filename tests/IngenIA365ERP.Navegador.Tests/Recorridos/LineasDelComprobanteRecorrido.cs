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
            await SaldosALaVistaAsync(alFinal: true);
            await Task.Delay(900);
            await ListaAsync();
        }
        Cronometro = null;
        tiempos.Guardar(Salida);
        await ElegirLaCuentaEnLaUltimaAsync();
        await BajarLineaPorLineaAsync();
    }

    /// <summary>2026-12-22: en la última línea, elegida la cuenta, sus saldos siguen a la vista.</summary>
    private async Task ElegirLaCuentaEnLaUltimaAsync()
    {
        var ultima = await Lineas.CountAsync();
        await Pagina.Keyboard.TypeAsync(PilotoDelComprobante.Cartera);
        await Expect(Celda(ultima, Cuenta).Locator("li[role=option]").First).ToBeVisibleAsync();
        await Pagina.Keyboard.PressAsync("Enter");
        await Expect(Celda(ultima, Cuenta).Locator(".cuenta-elegida")).ToBeVisibleAsync();
        await SaldosALaVistaAsync(alFinal: true);
        await Expect(Saldos).ToContainTextAsync("Saldo");
        await SaldosALaVistaAsync(alFinal: true);
    }

    /// <summary>2026-12-22: al bajar por las líneas que ya existen, en cada una se ven también sus saldos; y desplazarse a mano no se deshace.</summary>
    private async Task BajarLineaPorLineaAsync()
    {
        for (var linea = 4; linea <= 20; linea += 2)
        {
            await Celda(linea, Debito).Locator("input").FocusAsync();
            await SaldosALaVistaAsync(alFinal: false);
        }
        await Saldos.EvaluateAsync($"f => {{ ({Caja})(f).scrollTop = 0; }}");
        await Task.Delay(700);
        Assert.Equal(0, await Saldos.EvaluateAsync<int>($"f => Math.round(({Caja})(f).scrollTop)"));
    }

    private const string Caja = "f => { let c = f.parentElement; while (c && !(c.scrollHeight > c.clientHeight && /auto|scroll/.test(getComputedStyle(c).overflowY))) c = c.parentElement; return c; }";

    /// <summary>La fila de saldos se ve entera dentro de la caja de las líneas; con la última línea, la caja está abajo del todo.</summary>
    private async Task SaldosALaVistaAsync(bool alFinal)
    {
        var faltan = -1d;
        for (var intento = 0; intento < 20; intento++)
        {
            faltan = await Saldos.EvaluateAsync<double>($$"""
                (f, alFinal) => { const c = ({{Caja}})(f); if (!c) return 9999;
                  const porAbajo = f.getBoundingClientRect().bottom - (c.getBoundingClientRect().top + c.clientTop + c.clientHeight);
                  return Math.max(porAbajo, alFinal ? c.scrollHeight - c.clientHeight - c.scrollTop : 0); }
                """, alFinal);
            if (faltan <= 1) return;
            await Task.Delay(50);
        }
        Assert.Fail($"A la fila de saldos le faltan {faltan:0.#} px para verse entera.");
    }
}
