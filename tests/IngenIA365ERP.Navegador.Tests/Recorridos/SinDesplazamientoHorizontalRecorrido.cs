using IngenIA365ERP.API.IntegrationTests.Accounting;
using IngenIA365ERP.Navegador.Tests.Infraestructura;
using IngenIA365ERP.Navegador.Tests.Siembra;
using Microsoft.Playwright;
using Xunit.Abstractions;
using static Microsoft.Playwright.Assertions;

namespace IngenIA365ERP.Navegador.Tests.Recorridos;

/// <summary>
/// 2026-12-21 (pedido del dueño): el comprobante sin desplazamiento horizontal. Con las columnas automáticas cabe a 1.280 px, y en tamaño pequeño a 1.024;
/// los avisos no ensanchan ni corren las líneas; la lista de cuentas muestra al menos cinco también en la última línea; el detalle se escribe en su ventana.
/// </summary>
[Collection(ColeccionDeNavegador.Nombre)]
public sealed class SinDesplazamientoHorizontalRecorrido(ProductoCompleto producto, ITestOutputHelper salida) : RecorridoDelComprobante(producto, salida, "comprobante-sin-desplazamiento")
{
    private ILocator Tabla => Contenido.Locator("table.grilla-lineas");
    private ILocator CampoDe(int linea, string campo) => Lineas.Nth(linea - 1).Locator($"td[id$='-{campo}']");
    private Task<int> SobraAsync() => Contenido.Locator(".grilla-del-comprobante .tabla-desplazable").First.EvaluateAsync<int>("e => e.scrollWidth - e.clientWidth");
    private Task<double> AnchoAsync() => Tabla.EvaluateAsync<double>("e => e.getBoundingClientRect().width");

    private Task CursorEnElCampoAsync(int linea, string campo, string paso) =>
        CursorEnAsync($".erp-content table.grilla-lineas tr[id$='-fila-{linea - 1}'] td[id$='-{campo}'] :is(input, select)", paso);

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Cabe_avisa_y_busca_sin_correr_las_lineas(bool conElKit)
    {
        var coop = await PilotoDelComprobante.ConMuchasCuentasAsync(Producto);
        Guid borrador;
        using (var http = Producto.Api.CreateClient())
        {
            // Diez líneas a las que les falta el tercero y el cruce: más de diez cosas por corregir.
            object[] lineas = [.. Enumerable.Range(0, 10).Select(_ => ContabilidadE2E.Linea(PilotoDelComprobante.Cartera, coop.Principal, 1_234_567m, 0m))];
            borrador = await ContabilidadE2E.BorradorAsync(http, coop.Token, DateOnly.FromDateTime(DateTime.Today), "Con errores", lineas, admiteErrores: true);
        }
        await EnLaVersionAsync(coop.Token, conElKit, async () =>
        {
            await VistaDelUsuarioAsync(coop.Token, null, null);
            await RecorrerAsync(coop, borrador);
            await VistaDelUsuarioAsync(coop.Token, null, null, "pequeno");
            await TamanosAsync(borrador);
            await VistaDelUsuarioAsync(coop.Token, null, null);
        });
        SinErrores();
    }

    private async Task RecorrerAsync(PilotoDelComprobante coop, Guid borrador)
    {
        await EntrarAsync(coop.Administrador);
        await Pagina.SetViewportSizeAsync(1280, 720);
        await IrAsync("/contabilidad/comprobantes/nuevo");
        await CursorEnAsync("#comprobante-descripcion", "al abrir el comprobante nuevo");
        await DigitarAsync("Sin desplazamiento", "descripción");
        await TeclaAsync("Enter");
        await Expect(Tabla.Locator("th.col-base")).ToHaveCountAsync(0);
        (await SobraAsync()).Should().BeLessThanOrEqualTo(0, "con lo automático cabe a 1.280 px");
        var alto = await Contenido.Locator(".franja-del-comprobante-fila").EvaluateAsync<double>("e => e.getBoundingClientRect().height");

        // ---- La lista de cuentas flota: al menos cinco a la vista y más ancha que la celda ----
        await DigitarAsync("511010", "cuenta");
        await CuentasALaVistaAsync();
        await Pagina.Keyboard.PressAsync("Escape");
        await ElegirAsync(ContabilidadE2E.GastoAseo, ContabilidadE2E.GastoAseo, "cuenta de la línea 1");
        await ListaAsync();

        // ---- A la línea que se digita no se le dice que le falta el valor; a la que ya se dejó, sí (con una sola línea el servidor sólo pide la segunda) ----
        await TeclaAsync("F3");
        await CursorEnElCampoAsync(2, "Account", "F3");
        await ElegirAsync(ContabilidadE2E.CajaNorte, ContabilidadE2E.CajaNorte, "cuenta de la línea 2");
        await Expect(CampoDe(1, "Debit")).ToHaveClassAsync(new System.Text.RegularExpressions.Regex("celda-error"));
        await ListaAsync();
        await Expect(CampoDe(2, "Debit")).Not.ToHaveClassAsync(new System.Text.RegularExpressions.Regex("celda-error"));
        await FotoAsync("automatico-1280", LoQueCambia);
        await Expect(Contenido.Locator(".grilla-del-comprobante .hint")).ToHaveCountAsync(0);

        // ---- El detalle, en su ventana: Ctrl+E, escribir, Enter; y Enter en el crédito abre la línea siguiente ----
        await CampoDe(1, "Credit").Locator("input").FocusAsync();
        await TeclaAsync("Control+e");
        var ventana = await DialogoAbiertoAsync("Ctrl+E");
        await Expect(ventana.Locator(".e-dlg-header")).ToContainTextAsync("Detalle de la línea 1");
        await DigitarAsync("Aseo de la sede", "detalle");
        await TeclaAsync("Enter");
        await Expect(ventana.Locator("button", new() { HasText = "Aceptar" })).ToBeFocusedAsync();
        await TeclaAsync("Enter");
        await Expect(CampoDe(1, "Detail").Locator("button")).ToHaveAttributeAsync("title", "Aseo de la sede");
        await CursorEnElCampoAsync(1, "Credit", "al aceptar el detalle");
        await ElCursorSigueAsync("Ctrl+E");
        await DigitarValorAsync("20000", "crédito");
        await TeclaAsync("Enter");
        // La línea 2 ya tiene cuenta: el cursor va a su primer campo por llenar.
        await CursorEnElCampoAsync(2, "Branch", "Enter en el crédito, con el detalle aparte");
        await Expect(CampoDe(1, "Credit").Locator("input")).ToHaveValueAsync(new System.Text.RegularExpressions.Regex(@"^20[.,]?000$"));

        // ---- Diez líneas con errores: el mismo ancho, el mismo alto de la franja, y cada aviso lleva a su campo ----
        var sinErrores = await AnchoAsync();
        await IrAsync($"/contabilidad/comprobantes/{borrador}");
        await Expect(Lineas).ToHaveCountAsync(10);
        await CampoDe(1, "Credit").Locator("input").FocusAsync();
        await CampoDe(1, "Credit").Locator("input").FillAsync("5");
        await CampoDe(1, "Credit").Locator("input").BlurAsync();
        // El cambio ya se guardó y se validó: antes, la diferencia del aviso y lo que dice el pie dependían de cuánto tardara el servidor.
        await Expect(Pie.Locator(".estado-guardado")).ToContainTextAsync("Borrador guardado");
        await Expect(Franja).ToContainTextAsync("por corregir");
        (await AnchoAsync()).Should().BeApproximately(sinErrores, 1, "los avisos no ensanchan la tabla");
        (await SobraAsync()).Should().BeLessThanOrEqualTo(0);
        (await Contenido.Locator(".franja-del-comprobante-fila").EvaluateAsync<double>("e => e.getBoundingClientRect().height")).Should().Be(alto);
        var arriba = await Lineas.Nth(0).EvaluateAsync<double>("e => e.getBoundingClientRect().top");
        await Franja.Locator("button", new() { HasText = "por corregir" }).ClickAsync();
        (await Lineas.Nth(0).EvaluateAsync<double>("e => e.getBoundingClientRect().top")).Should().Be(arriba, "la lista va encima, no corre las líneas");
        await FotoAsync("avisos", LoQueCambia);
        await Franja.Locator(".lista-de-errores button", new() { HasText = "Línea 4 · Tercero" }).First.ClickAsync();
        await CursorEnElCampoAsync(4, "Person", "el aviso del tercero de la línea 4");

        // ---- En la última línea la lista abre hacia arriba si no cabe ----
        await CampoDe(10, "Credit").Locator("input").FocusAsync();
        await TeclaAsync("F3");
        await CursorEnElCampoAsync(11, "Account", "F3 en la última");
        await DigitarAsync("511010", "cuenta de la última línea");
        await CuentasALaVistaAsync();
        await FotoAsync("lista-en-la-ultima", LoQueCambia);
        await Pagina.Keyboard.PressAsync("Escape");

        // ---- «Columnas»: ocultar el centro y volver a lo automático; lo que hace falta no se puede ocultar ----
        await BotonAsync(Franja, "Columnas");
        await Franja.GetByText("Sucursal", new() { Exact = true }).ClickAsync();
        await Expect(Tabla.Locator("th.col-sucursal")).ToHaveCountAsync(0);
        await Franja.GetByText("Tercero", new() { Exact = true }).ClickAsync();
        await Expect(Tabla.Locator("th.col-tercero")).ToHaveCountAsync(1);
        await FotoAsync("columnas", LoQueCambia);
        await BotonAsync(Franja, "Volver a lo automático");
        await Expect(Tabla.Locator("th.col-sucursal")).ToHaveCountAsync(1);
        await BotonAsync(Franja, "Tamaño");
        await FotoAsync("tamano", LoQueCambia);
    }

    private async Task TamanosAsync(Guid borrador)
    {
        await Pagina.SetViewportSizeAsync(1024, 720);
        await IrAsync($"/contabilidad/comprobantes/{borrador}");
        await Pagina.ReloadAsync();
        await Expect(Lineas).ToHaveCountAsync(10);
        await Expect(Contenido.Locator(".campos-pequeno.letra-pequeno.botones-pequeno")).ToHaveCountAsync(1);
        (await SobraAsync()).Should().BeLessThanOrEqualTo(0, "en tamaño pequeño cabe a 1.024 px");
        await FotoAsync("pequeno-1024", LoQueCambia);
    }

    /// <summary>Al menos cinco opciones enteras dentro de la lista y de la ventana, sin desplazar, y una lista más ancha que la celda.</summary>
    private async Task CuentasALaVistaAsync()
    {
        await Pagina.Locator(".lista-de-cuentas [role=option]").Nth(4).WaitForAsync();
        await Expect(Pagina.Locator(".lista-de-cuentas.lista-flotante")).ToHaveCountAsync(1);
        var aLaVista = await Pagina.EvaluateAsync<int>("""
            () => { const l = document.querySelector('.lista-de-cuentas'), c = l.getBoundingClientRect();
                return [...l.querySelectorAll('[role=option]')].filter(o => { const r = o.getBoundingClientRect();
                    return r.top >= c.top - 1 && r.bottom <= c.bottom + 1 && r.top >= 0 && r.bottom <= innerHeight
                        && l.contains(document.elementFromPoint(r.left + 20, (r.top + r.bottom) / 2)); }).length; }
            """);
        aLaVista.Should().BeGreaterThanOrEqualTo(5, "se ven al menos cinco cuentas sin desplazar");
        (await Pagina.Locator(".lista-de-cuentas").EvaluateAsync<double>("e => e.getBoundingClientRect().width")).Should().BeGreaterThan(400);
    }
}
