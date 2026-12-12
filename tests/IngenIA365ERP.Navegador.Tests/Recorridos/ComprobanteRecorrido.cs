using System.Text.RegularExpressions;
using IngenIA365ERP.Navegador.Tests.Infraestructura;
using IngenIA365ERP.Navegador.Tests.Siembra;
using Microsoft.Playwright;
using Xunit.Abstractions;
using static Microsoft.Playwright.Assertions;

namespace IngenIA365ERP.Navegador.Tests.Recorridos;

/// <summary>
/// Recorrido 6 — Comprobante contable (<c>/contabilidad/comprobantes</c> y <c>/contabilidad/comprobantes/nuevo</c>): digitar con
/// el teclado un comprobante de tres líneas, cuadrarlo con F6, guardarlo con F9, contabilizarlo con F10 y encontrarlo en la lista.
/// </summary>
[Collection(ColeccionDeNavegador.Nombre)]
public sealed class ComprobanteRecorrido(ProductoCompleto producto, ITestOutputHelper salida) : Recorrido(producto, salida, "comprobante-contable")
{
    // Las columnas de la grilla de líneas, por posición: #, Cuenta, Tercero, Doc. cruce, Centro, Sucursal, Débito, Crédito, Base, Detalle.
    private const int Cuenta = 1, Sucursal = 5, Debito = 6, Credito = 7, Detalle = 9;

    [Fact]
    public async Task Digitar_cuadrar_contabilizar_y_encontrarlo()
    {
        var coop = await PilotoContable.PrepararAsync(Producto);
        await EntrarAsync(coop.Administrador);
        await IrAsync("/contabilidad/comprobantes");

        var contenido = Pagina.Locator(".erp-content");
        var pie = contenido.Locator(".ventana-pie");
        var lineas = contenido.Locator("table.grilla-lineas tbody tr:not(.fila-de-saldos)");
        var filasDeLaLista = contenido.Locator(".e-gridcontent tr.e-row");

        // ---- La lista ----
        await CapturaAsync("lista", [contenido.Locator(".e-gridcontent"), .. Fechas(contenido)]);

        // ---- El comprobante vacío: el cursor nace en la descripción ----
        await contenido.Locator("button", new() { HasText = "Nuevo comprobante" }).ClickAsync();
        await Pagina.WaitForURLAsync(new Regex("/contabilidad/comprobantes/nuevo$"));
        await ListaAsync();
        await CursorEnAsync("#comprobante-descripcion", "al abrir el comprobante nuevo");
        await Expect(lineas).ToHaveCountAsync(1);
        await CapturaAsync("comprobante-vacio", Fechas(contenido));

        // ---- El guion de teclado: tipo → fecha → descripción → la primera línea ----
        await PonerCursorAsync("#comprobante-tipo");
        await TeclaAsync("Enter");
        await CursorEnAsync("input[id^='datepicker']", "Enter en el tipo");
        await TeclaAsync("Enter");
        await CursorEnAsync("#comprobante-descripcion", "Enter en la fecha");
        await DigitarAsync("Recorrido del piloto", "descripción");
        await TeclaAsync("Enter");
        await CursorEnCeldaAsync(1, Cuenta, "Enter en la descripción");

        // Línea 1: gasto al débito. Enter salta lo que la cuenta no pide (tercero, cruce, centro, base).
        await ElegirCuentaAsync(coop.Cuentas[0], "línea 1");
        await CursorEnCeldaAsync(1, Sucursal, "Enter en la cuenta de la línea 1");
        await TeclaAsync("Enter");
        await CursorEnCeldaAsync(1, Debito, "Enter en la sucursal");
        await DigitarValorAsync("100000", "débito de la línea 1");
        await TeclaAsync("Enter");
        await CursorEnCeldaAsync(1, Credito, "Enter en el débito");
        await TeclaAsync("Enter");
        await CursorEnCeldaAsync(1, Detalle, "Enter en el crédito");
        await DigitarAsync("Seguro del mes", "detalle de la línea 1");
        // Enter en «Detalle» abre la línea siguiente.
        await TeclaAsync("Enter");
        await CursorEnCeldaAsync(2, Cuenta, "Enter en el detalle");
        await Expect(lineas).ToHaveCountAsync(2);

        // Línea 2: otro gasto al débito; F3 abre la tercera línea sin pasar por el detalle.
        await ElegirCuentaAsync(coop.Cuentas[1], "línea 2");
        await CursorEnCeldaAsync(2, Sucursal, "Enter en la cuenta de la línea 2");
        await TeclaAsync("Enter");
        await CursorEnCeldaAsync(2, Debito, "Enter en la sucursal de la línea 2");
        await DigitarValorAsync("50000", "débito de la línea 2");
        await TeclaAsync("F3");
        await CursorEnCeldaAsync(3, Cuenta, "F3");
        await Expect(lineas).ToHaveCountAsync(3);

        // Línea 3: la caja; F6 pone en el crédito lo que falta para cuadrar.
        await ElegirCuentaAsync(coop.Cuentas[2], "línea 3");
        await CursorEnCeldaAsync(3, Sucursal, "Enter en la cuenta de la línea 3");
        await TeclaAsync("Enter");
        await CursorEnCeldaAsync(3, Debito, "Enter en la sucursal de la línea 3");
        await TeclaAsync("Enter");
        await CursorEnCeldaAsync(3, Credito, "Enter en el débito de la línea 3");
        await TeclaAsync("F6");
        await Expect(lineas.Nth(2).Locator("td").Nth(Credito).Locator("input")).ToHaveValueAsync("150.000");
        await Expect(pie).ToContainTextAsync("Cuadrado");
        await Expect(pie).ToContainTextAsync("3 líneas");
        await Expect(pie).ToContainTextAsync("Sin guardar");
        await ListaAsync();
        await CapturaAsync("con-lineas-y-saldos", Fechas(contenido));

        // ---- F9 guarda el borrador ----
        await TeclaAsync("F9");
        await AvisoAsync("Borrador guardado.");
        await Pagina.WaitForURLAsync(new Regex("/contabilidad/comprobantes/[0-9a-f-]{36}$"));
        await Expect(contenido.Locator("h3").First).ToHaveTextAsync("Borrador de comprobante");

        // ---- F10 contabiliza y deja listo uno nuevo, con el cursor en la descripción ----
        await ListaAsync();
        await TeclaAsync("F10");
        var contabilizado = Pagina.Locator(".e-toast", new() { HasText = "Contabilizado con el número" }).First;
        await contabilizado.WaitForAsync();
        var numero = Regex.Match(await contabilizado.InnerTextAsync(), @"CG-\d+").Value;
        numero.Should().NotBeEmpty("el aviso dice el número con que quedó contabilizado");
        await Pagina.WaitForURLAsync(new Regex("/contabilidad/comprobantes/nuevo$"));
        await CursorEnAsync("#comprobante-descripcion", "F10 (contabilizar)");
        await Expect(lineas).ToHaveCountAsync(1);

        // ---- Encontrarlo en la lista y abrirlo ----
        await IrAsync("/contabilidad/comprobantes");
        var fila = filasDeLaLista.Filter(new() { HasText = numero });
        await Expect(fila).ToHaveCountAsync(1);
        await Expect(fila).ToContainTextAsync("Recorrido del piloto");
        await Expect(fila).ToContainTextAsync("Contabilizado");
        await fila.Locator("td").First.ClickAsync();
        await Pagina.WaitForURLAsync(new Regex("/contabilidad/comprobantes/[0-9a-f-]{36}$"));
        await Expect(contenido.Locator("h3").First).ToHaveTextAsync($"Comprobante {numero}");
        await Expect(lineas).ToHaveCountAsync(3);
        await Expect(contenido.Locator("#comprobante-descripcion")).ToBeDisabledAsync();
        await ListaAsync();
        await CapturaAsync("contabilizado", [RenglonesConFecha(contenido), .. Fechas(contenido)]);

        SinErrores();
    }

    /// <summary>Escribe el código de la cuenta, espera a que la lista la proponga y la elige con Enter.</summary>
    private async Task ElegirCuentaAsync(string codigo, string paso)
    {
        await DigitarAsync(codigo, $"cuenta de la {paso}");
        await Pagina.Locator("[role=listbox] [role=option]", new() { HasText = codigo }).First.WaitForAsync();
        await TeclaAsync("Enter");
    }

    private Task CursorEnCeldaAsync(int linea, int columna, string paso) =>
        CursorEnCeldaAsync("table.grilla-lineas", linea, columna, paso, "tr:not(.fila-de-saldos)");
}
