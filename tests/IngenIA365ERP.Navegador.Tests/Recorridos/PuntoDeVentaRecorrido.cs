using System.Text.RegularExpressions;
using IngenIA365ERP.Navegador.Tests.Infraestructura;
using IngenIA365ERP.Navegador.Tests.Siembra;
using Microsoft.Playwright;
using Xunit.Abstractions;
using static Microsoft.Playwright.Assertions;

namespace IngenIA365ERP.Navegador.Tests.Recorridos;

/// <summary>
/// Recorrido 9 — Punto de venta (<c>/pos</c>): leer tres productos con el lector, cambiar la cantidad de uno con F3, cobrar en
/// efectivo y empezar la venta siguiente, todo con el teclado. La siembra deja abierta la caja CJ1 del administrador.
/// </summary>
[Collection(ColeccionDeNavegador.Nombre)]
public class PuntoDeVentaRecorrido(ProductoCompleto producto, ITestOutputHelper salida) : Recorrido(producto, salida, "punto-de-venta")
{
    private const string Lectura = "#pos-lectura";

    /// <summary>Si se recorre la versión con el kit (T451), detrás del interruptor «punto-de-venta».</summary>
    protected virtual bool ConElKit => false;

    private string Foto(string nombreDeLaFoto) => ConElKit ? nombreDeLaFoto + "-kit" : nombreDeLaFoto;

    [Fact]
    public async Task Leer_cambiar_una_cantidad_y_cobrar_en_efectivo()
    {
        // Con el kit va en su propia cooperativa: la numeración de las ventas sale en las capturas.
        var coop = await (ConElKit ? PilotoComercial.DelPuntoDeVentaConElKitAsync(Producto) : PilotoComercial.PrepararAsync(Producto));
        await VentanasDelUsuarioAsync(coop, ConElKit ? "[\"punto-de-venta\"]" : "[]");
        var inventario = coop.Ventas.Inv;
        await EntrarAsync(coop.Administrador);
        var tiempos = Cronometro = new Tiempos(ConElKit ? "punto-de-venta-kit" : "punto-de-venta");
        await IrAsync("/pos");

        var contexto = Pagina.Locator(".pos-contexto");
        var lineas = Pagina.Locator(ConElKit ? ".pos-lineas-del-kit tbody tr" : "table.pos-lineas tbody tr");
        var derecha = Pagina.Locator(".pos-columna-derecha");

        // ---- La venta vacía: el cursor nace en el campo de lectura ----
        await Expect(contexto).ToContainTextAsync("caja CJ1");
        await CursorEnAsync(Lectura, "al abrir el punto de venta");
        await Expect(Pagina.Locator(".pos-contenido")).ToContainTextAsync("Lea el primer producto para empezar la venta.");
        await CapturaAsync(Foto("venta-vacia"), contexto);

        // ---- Tres ráfagas del lector: cada una agrega su línea y el cursor no se mueve de la lectura ----
        await LectorAsync(inventario.P("P1").CodigoDeBarras);
        await Expect(lineas).ToHaveCountAsync(1);
        await LectorAsync(inventario.P("P2").CodigoDeBarras);
        await Expect(lineas).ToHaveCountAsync(2);
        await LectorAsync(inventario.P("P3").CodigoDeBarras);
        await Expect(lineas).ToHaveCountAsync(3);
        await CursorEnAsync(Lectura, "después de las tres lecturas");
        // La última leída queda elegida.
        await Expect(lineas.Nth(2)).ToHaveClassAsync(new Regex(ConElKit ? "fila-seleccionada" : "pos-linea-elegida"));
        await Expect(lineas.Nth(0)).ToContainTextAsync("P1 · JABON EN BARRA");
        await Expect(lineas.Nth(1)).ToContainTextAsync("P2 · PRODUCTO 2");
        await Expect(lineas.Nth(2)).ToContainTextAsync("P3 · PRODUCTO 3");
        await Expect(derecha).ToContainTextAsync(new Regex(@"A pagar\s*20[.,]230"));

        // ---- ↑ elige la línea anterior y F3 le cambia la cantidad ----
        await TeclaAsync("ArrowUp");
        await Expect(lineas.Nth(1)).ToHaveClassAsync(new Regex(ConElKit ? "fila-seleccionada" : "pos-linea-elegida"));
        await TeclaAsync("F3");
        var cantidad = await DialogoAbiertoAsync("F3 (cantidad)");
        await Expect(cantidad.Locator(".e-dlg-header")).ToHaveTextAsync("Cantidad (F3)");
        await CursorEnAsync("#pos-dialogo", "F3");
        // 036 (hallazgo de la etapa 1): F10 con la ventana «Cantidad» abierta no abre el cobro encima (quedaban dos ventanas encimadas).
        await TeclaAsync("F10");
        await ListaAsync();
        await Pagina.WaitForTimeoutAsync(500);
        await Expect(Pagina.Locator(".e-dialog.e-popup-open")).ToHaveCountAsync(1);
        await Expect(cantidad.Locator(".e-dlg-header")).ToHaveTextAsync("Cantidad (F3)");
        await CursorEnAsync("#pos-dialogo", "F10 con la cantidad abierta");
        await DigitarAsync("3", "la cantidad nueva");
        await TeclaAsync("Enter");
        await CursorEnBotonAsync("Aplicar", "Enter en la cantidad");
        await TeclaAsync("Enter");
        await Expect(Pagina.Locator(".e-dialog.e-popup-open")).ToHaveCountAsync(0);
        await CursorEnAsync(Lectura, "Enter en «Aplicar»");
        await Expect(lineas.Nth(1).Locator("td").Nth(3)).ToHaveTextAsync("3");
        await Expect(derecha).ToContainTextAsync(new Regex(@"Subtotal\s*27[.,]000"));
        await Expect(derecha).ToContainTextAsync(new Regex(@"A pagar\s*32[.,]130"));
        await ListaAsync();
        await CapturaAsync(Foto("venta-con-lineas"), contexto);

        // ---- F10 cobra: el panel de medios con el cursor en el valor ----
        await TeclaAsync("F10");
        var cobro = await DialogoAbiertoAsync("F10 (cobrar)");
        await Expect(cobro.Locator(".e-dlg-header")).ToContainTextAsync("Medios de pago · venta Consumidor final");
        await CursorEnAsync("input[id^='valor-del-abono']", "F10");
        await Expect(cobro.Locator(".cobro-a-pagar strong")).ToHaveTextAsync("32,130");
        await Expect(cobro.Locator(".cobro-falta strong")).ToHaveTextAsync("32,130");
        await Expect(derecha).ToContainTextAsync("Registrando los pagos: Esc vuelve a la venta sin perderlos.");
        await CapturaDeAsync(cobro, Foto("cobro"));

        // Entrega 40.000: Enter pasa a los medios y otro Enter registra el marcado, que es el efectivo.
        await DigitarValorAsync("40000", "lo que entrega en efectivo");
        await TeclaAsync("Enter");
        await CursorEnAsync("[id^='barra-de-medios']", "Enter en el valor");
        await Expect(cobro.Locator(ConElKit ? "[data-medio=marcado]" : ".boton-de-medio.marcado")).ToHaveTextAsync("Efectivo");
        if (ConElKit) await Task.Delay(300);
        await TeclaAsync("Enter");
        await Expect(cobro.Locator(ConElKit ? ".panel-de-medios .kit-tabla-detalle tbody tr" : "table.tabla-de-pagos tbody tr")).ToHaveCountAsync(1);
        await Expect(cobro.Locator(".cobro-resumen")).ToContainTextAsync("Vueltas");
        await CursorEnAsync("#pos-confirmar", "Enter en el medio");
        await CapturaDeAsync(cobro, Foto("cobro-con-pago"));

        // ---- F10 cierra la venta: la tirilla queda a la derecha y el cursor en «Nueva venta» ----
        await TeclaAsync("F10");
        // El cursor se mira primero: lo demás se comprueba a pasos de hasta un segundo y alargaría la medida.
        await CursorEnAsync("#pos-nueva-venta", "F10 (cerrar la venta)");
        await Expect(Pagina.Locator(".e-dialog.e-popup-open")).ToHaveCountAsync(0);
        await Expect(derecha).ToContainTextAsync(new Regex(@"Total\s*32[.,]130"));
        await Expect(derecha).ToContainTextAsync(new Regex(@"Vueltas\s*7[.,]870"));
        await Expect(derecha.Locator(".tirilla")).ToBeVisibleAsync();
        await CursorEnAsync("#pos-nueva-venta", "la venta cerrada");
        // La tirilla se mandó a imprimir una vez (el navegador de pruebas no abre la impresión: la cuenta).
        (await Pagina.EvaluateAsync<int>("() => window.__impresiones || 0")).Should().Be(1, "cerrar la venta imprime la tirilla una vez");
        await ListaAsync();
        // La tirilla trae el número, la fecha y la hora de la venta: cambian en cada corrida.
        await CapturaAsync(Foto("venta-terminada"), contexto, derecha.Locator(".tirilla"), derecha.Locator(".pos-renglon").First);

        // ---- Enter empieza la venta siguiente ----
        if (ConElKit) await Task.Delay(300);
        await TeclaAsync("Enter");
        await CursorEnAsync(Lectura, "Enter en «Nueva venta»");
        await Expect(lineas).ToHaveCountAsync(0);
        await Expect(Pagina.Locator(".pos-contenido")).ToContainTextAsync("Lea el primer producto para empezar la venta.");

        // ---- 036 (decisión del dueño, 2026-12-15): en la ventana «Cantidad» el punto es decimal y mil quinientos se escribe «1500» ----
        // Va al final, para no cambiar las capturas de la venta.
        await LectorAsync(inventario.P("P1").CodigoDeBarras);
        await Expect(lineas).ToHaveCountAsync(1);
        foreach (var (escrito, mostrado, enviado) in new[] { ("1500", "1500", 1500m), ("1.500", "1.5000", 1.5m), ("1,5", "1.5000", 1.5m), ("0.125", "0.1250", 0.125m) })
        {
            await CursorEnAsync(Lectura, $"antes de F3 («{escrito}»)");
            await TeclaAsync("F3");
            await DialogoAbiertoAsync($"F3 («{escrito}»)");
            await CursorEnAsync("#pos-dialogo", "F3");
            await DigitarAsync(escrito, $"cantidad «{escrito}»");
            await TeclaAsync("Enter");
            await CursorEnBotonAsync("Aplicar", $"Enter en «{escrito}»");
            await Expect(Pagina.Locator("#pos-dialogo")).ToHaveValueAsync(mostrado);
            var peticion = await Pagina.RunAndWaitForRequestAsync(() => TeclaAsync("Enter"), r => r.Method == "PATCH" && r.Url.Contains("/lines/"));
            System.Text.Json.JsonDocument.Parse(peticion.PostData!).RootElement.GetProperty("quantity").GetDecimal().Should().Be(enviado);
            await ListaAsync();
            // La unidad del producto no admite decimales: el servidor rechaza 1,5 y 0,125, y la ventana sigue abierta.
            if (enviado == 1500m) await Expect(lineas.First.Locator("td").Nth(3)).ToHaveTextAsync(new Regex(@"^1[.,]?500$"));
            else await CerrarConEscAsync("la cantidad rechazada");
        }
        // Lo que no se entiende no se aplica: avisa y la ventana sigue abierta.
        await CursorEnAsync(Lectura, "Esc en la cantidad");
        await TeclaAsync("F3");
        await DialogoAbiertoAsync("F3 (cantidad mal escrita)");
        await CursorEnAsync("#pos-dialogo", "F3");
        await DigitarAsync("1,23456", "cantidad con cinco decimales");
        await TeclaAsync("Enter");
        await NoSeHizoNadaAsync(Pagina.Locator("#pos-dialogo"), "Admite hasta 4 decimales.", "Enter en la cantidad mal escrita");
        await Dialogo.GetByRole(AriaRole.Button, new() { Name = "Aplicar" }).ClickAsync();
        await NoSeHizoNadaAsync(Pagina.Locator("#pos-dialogo"), "Admite hasta 4 decimales.", "clic en «Aplicar»");
        await CerrarConEscAsync("la cantidad mal escrita");

        // ---- 036 (2026-12-15): quien digita apenas abre la ventana no pierde el cursor cuando ésta termina de abrir (unos 400 ms) ----
        const int TerminoDeAbrir = 900;
        await AbrirDeUnaAsync("F3");
        (await Pagina.EvaluateAsync<string>("() => { const c = document.activeElement; return c.value.slice(c.selectionStart, c.selectionEnd); }"))
            .Should().Be("1500", "al abrir «Cantidad» el valor queda seleccionado: lo que se digita lo reemplaza");
        await Pagina.Keyboard.PressAsync("1");
        await Pagina.Keyboard.PressAsync("2");
        await Pagina.Keyboard.PressAsync("Enter");
        await Task.Delay(TerminoDeAbrir);
        await CursorEnBotonAsync("Aplicar", "la ventana terminó de abrir después del Enter");
        await Expect(Pagina.Locator("#pos-dialogo")).ToHaveValueAsync("12");
        await CerrarConEscAsync("la cantidad digitada apenas abrió");

        // El primer dígito antes de que termine de abrir y el segundo después: quedan los dos.
        await AbrirDeUnaAsync("F3");
        await Pagina.Keyboard.PressAsync("1");
        await Task.Delay(TerminoDeAbrir);
        await Pagina.Keyboard.PressAsync("2");
        await Expect(Pagina.Locator("#pos-dialogo")).ToHaveValueAsync("12");
        await CerrarConEscAsync("la cantidad digitada en dos tiempos");

        await AbrirDeUnaAsync("F8");
        await Pagina.Keyboard.PressAsync("M");
        await Pagina.Keyboard.PressAsync("Enter");
        await Task.Delay(TerminoDeAbrir);
        await CursorEnBotonAsync("Suspender", "la ventana terminó de abrir después del Enter");
        await CerrarConEscAsync("el rótulo digitado apenas abrió");

        // «Descuento» abre en «Porcentaje» y se queda ahí (decisión del dueño, 2026-12-15): antes saltaba a «A la línea elegida».
        var alcance = Dialogo.Locator("input[name='alcance']");
        await AbrirDeUnaAsync("F7");
        await Pagina.Keyboard.PressAsync("1");
        await Pagina.Keyboard.PressAsync("0");
        await Task.Delay(TerminoDeAbrir);
        await CursorEnAsync("#pos-dialogo", "F7, cuando la ventana terminó de abrir");
        await Expect(Pagina.Locator("#pos-dialogo")).ToHaveValueAsync("10");
        if (ConElKit)
        {
            // Con el teclado, Mayús+Tab vuelve a «Se aplica» y las flechas lo cambian.
            await TeclaAsync("Shift+Tab");
            await CursorDentroDeAsync(".kit-campo", "Se aplica", "Mayús+Tab desde el porcentaje");
            await TeclaAsync("ArrowDown");
            await Expect(Dialogo).Not.ToContainTextAsync("Precio digitado");
            await TeclaAsync("ArrowUp");
            await Expect(Dialogo).ToContainTextAsync("Precio digitado");
        }
        else
        {
            await Expect(alcance.Nth(0)).ToBeCheckedAsync();
            // Con el teclado, Mayús+Tab vuelve a la opción y las flechas la cambian.
            await TeclaAsync("Shift+Tab");
            await Expect(alcance.Nth(0)).ToBeFocusedAsync();
            await TeclaAsync("ArrowDown");
            await Expect(alcance.Nth(1)).ToBeCheckedAsync();
            await Expect(Dialogo).Not.ToContainTextAsync("Precio digitado");
            await TeclaAsync("ArrowUp");
            await Expect(alcance.Nth(0)).ToBeCheckedAsync();
            await Expect(Dialogo).ToContainTextAsync("Precio digitado");
        }
        await TeclaAsync("Tab");
        await CursorEnAsync("#pos-dialogo", "Tab desde la opción del descuento");
        await Expect(Pagina.Locator("#pos-dialogo")).ToHaveValueAsync("10");
        await CerrarConEscAsync("el descuento");

        tiempos.Guardar(Salida);
        SinErrores();

        async Task AbrirDeUnaAsync(string tecla)
        {
            await CursorEnAsync(Lectura, $"antes de {tecla}");
            await ListaAsync();
            await Pagina.Keyboard.PressAsync(tecla);
            await Pagina.WaitForFunctionAsync("() => document.activeElement?.id === 'pos-dialogo'");
        }
    }
}
