using System.Text.RegularExpressions;
using IngenIA365ERP.Navegador.Tests.Infraestructura;
using IngenIA365ERP.Navegador.Tests.Siembra;
using Microsoft.Playwright;
using Xunit.Abstractions;
using static Microsoft.Playwright.Assertions;

namespace IngenIA365ERP.Navegador.Tests.Recorridos;

/// <summary>
/// Recorrido 7 — Solicitud de crédito (<c>/cartera/solicitudes/nueva</c> y <c>/cartera/solicitudes/{id}</c>): simular, usar la
/// simulación, completar los datos del solicitante, guardar el borrador, radicar y abrir el detalle desde la lista.
/// El monto y las cuotas del simulador son el campo de valor del kit: el monto se escribe sin puntos de miles, y «50.000» no se acepta y dice qué escribir (036).
/// </summary>
[Collection(ColeccionDeNavegador.Nombre)]
public sealed class SolicitudDeCreditoRecorrido(ProductoCompleto producto, ITestOutputHelper salida) : Recorrido(producto, salida, "solicitud-de-credito")
{
    private const string Buscador = "input[id^='buscador-persona']";

    [Fact]
    public async Task Simular_radicar_y_abrir_el_detalle()
    {
        var coop = await PilotoDeCartera.DeLaCajaAsync(Producto);
        var documento = coop.DocumentoParaSolicitar!;
        await EntrarAsync(coop.Administrador);
        await IrAsync("/cartera/solicitudes/nueva");

        var contenido = Pagina.Locator(".erp-content");
        var pasoActual = contenido.Locator("ol.pasos-solicitud li.actual");
        var simulador = contenido.Locator(".simulador-credito");
        await Expect(pasoActual).ToContainTextAsync("Simular");
        await CapturaAsync("solicitud-vacia", Fechas(contenido));

        // ---- Paso 1, con el teclado: línea, monto, cuotas y persona ----
        var linea = simulador.Locator("select[aria-label='Línea de crédito']");
        await linea.FocusAsync();
        await linea.SelectOptionAsync(new SelectOptionValue { Label = "ORIGEN · Consumo para la originación" });
        await Expect(simulador).ToContainTextAsync("plazo de 1 a 60 meses");
        await ListaAsync();
        await TeclaAsync("Enter");
        // 036 (decisión del dueño, 2026-12-15): el punto es siempre decimal, y un monto en pesos enteros no los lleva: «50.000» no se
        // acepta, ni como cincuenta ni como cincuenta mil, y el campo dice qué escribir. Al volver con el teclado queda seleccionado.
        await CursorDentroDeAsync(".kit-campo", "Monto", "Enter en la línea");
        var campoDelMonto = simulador.Locator(".kit-campo", new() { HasText = "Monto" });
        await DigitarAsync("50.000", "monto con punto");
        await TeclaAsync("Enter");
        await Expect(campoDelMonto.Locator(".kit-campo-error")).ToHaveTextAsync("El punto es el decimal y aquí no van decimales: si son miles, escriba 50000.");
        await TeclaAsync("Shift+Tab");
        await CursorDentroDeAsync(".kit-campo", "Monto", "Mayús+Tab para corregir el monto");
        await DigitarAsync("2000000", "monto");
        await TeclaAsync("Enter");
        await CursorDentroDeAsync(".kit-campo", "Cuotas", "Enter en el monto");
        await Expect(campoDelMonto.Locator("input")).ToHaveValueAsync("2000000");
        await DigitarAsync("24", "cuotas");
        await TeclaAsync("Enter");
        await CursorDentroDeAsync("label", "Periodicidad", "Enter en las cuotas");
        await TeclaAsync("Enter");
        await CursorDentroDeAsync("label", "Sistema", "Enter en la periodicidad");
        await TeclaAsync("Enter");
        await CursorDentroDeAsync("label", "Fecha de desembolso", "Enter en el sistema");
        await TeclaAsync("Enter");
        await CursorEnAsync(Buscador, "Enter en la fecha de desembolso");
        await DigitarAsync(documento, "documento del solicitante");
        await Expect(contenido.Locator(".lista-de-busqueda [role=option]")).ToHaveCountAsync(1);
        await TeclaAsync("Enter");
        await Expect(simulador.Locator(".persona-chip")).ToContainTextAsync(documento);

        // ---- Simular ----
        await simulador.Locator("button", new() { HasText = "Simular" }).First.ClickAsync();
        var plan = simulador.Locator("table.data-grid tbody tr");
        await Expect(plan).ToHaveCountAsync(24);
        await Expect(Kpi(simulador, "Tasa efectiva anual")).ToHaveTextAsync("22 %");
        await Expect(simulador).ToContainTextAsync("2.000.000 COP en 24 cuotas (Mensual)");
        // Los intereses de cada cuota dependen del día en que se simula: se tapan las cifras y queda la forma.
        await CapturaAsync("con-la-simulacion",
            [simulador.Locator("table.data-grid tbody"), Kpi(simulador, "Costo total"), simulador.Locator("p.texto-apoyo").Last, .. Fechas(contenido)]);

        // ---- Paso 2: usar la simulación y completar los datos del solicitante con el teclado ----
        await simulador.Locator("button", new() { HasText = "Usar en la solicitud" }).ClickAsync();
        await Expect(pasoActual).ToContainTextAsync("Datos del solicitante");
        await Expect(contenido).ToContainTextAsync("Para guardar falta: la oficina.");
        var oficina = contenido.Locator("label", new() { HasText = "Oficina *" }).Locator("select");
        await oficina.FocusAsync();
        await oficina.SelectOptionAsync(new SelectOptionValue { Label = "Agencia O1" });
        await Expect(contenido).Not.ToContainTextAsync("Para guardar falta");
        await TeclaAsync("Enter");
        await CursorDentroDeAsync("label", "Destino", "Enter en la oficina");
        await DigitarAsync("Libre inversion", "destino");
        await TeclaAsync("Enter");
        await CursorDentroDeAsync("label", "Forma de pago", "Enter en el destino");
        await TeclaAsync("Enter");
        await CursorDentroDeAsync("label", "Abonos extraordinarios a capital", "Enter en la forma de pago");
        await TeclaAsync("Enter");
        await CursorDentroDeAsync("label", "Ingreso mensual del solicitante", "Enter en los abonos");
        await DigitarAsync("5000000", "ingreso mensual");
        await TeclaAsync("Enter");
        await CursorDentroDeAsync("label", "Gasto mensual", "Enter en el ingreso");
        await DigitarAsync("1000000", "gasto mensual");
        await TeclaAsync("Enter");
        await CursorDentroDeAsync("label", "Cuotas que paga a otras entidades", "Enter en el gasto");
        await DigitarAsync("0", "cuotas en otras entidades");
        await TeclaAsync("Enter");
        await CursorEnAsync(Buscador, "Enter en la última cifra (buscador de codeudores)");
        // Del buscador de codeudores al botón se llega con Tab: Enter se queda en el buscador.
        await TeclaAsync("Tab");
        await CursorEnBotonAsync("Autorizaciones del titular", "Tab en el buscador de codeudores");
        await TeclaAsync("Tab");
        await CursorEnBotonAsync("Guardar borrador y adjuntar documentos", "segundo Tab");
        await TeclaAsync("Enter");
        await AvisoAsync("Borrador guardado");
        await Pagina.WaitForURLAsync(new Regex("/cartera/solicitudes/[0-9a-f-]{36}$"));
        await ListaAsync();
        await Expect(contenido.Locator("h3").First).ToHaveTextAsync("Solicitud en borrador");
        await Expect(pasoActual).ToContainTextAsync("Documentos y radicación");

        // ---- Paso 3: radicar ----
        await contenido.Locator("button", new() { HasText = "Radicar" }).First.ClickAsync();
        await AvisoAsync("Solicitud radicada con el número SOL-");
        await Expect(pasoActual).ToContainTextAsync("Decisión");
        await Expect(Kpi(contenido, "Estado")).ToHaveTextAsync("Pendiente de decisión");
        await Expect(Kpi(contenido, "Monto")).ToHaveTextAsync("2.000.000 COP");
        await ListaAsync();
        var numero = (await contenido.Locator("h3").First.InnerTextAsync()).Replace("Solicitud ", "").Trim();
        numero.Should().MatchRegex(@"^SOL-\d{6}$");
        await CapturaAsync("detalle-radicado",
            [RenglonesConFecha(contenido), contenido.Locator(".info-card .aviso span.texto-tenue"), .. Fechas(contenido)]);

        // ---- Abrir el detalle desde la lista ----
        await IrAsync("/cartera/solicitudes");
        var fila = contenido.Locator("tbody tr", new() { HasText = numero });
        await Expect(fila).ToHaveCountAsync(1);
        await Expect(fila).ToContainTextAsync("Pendiente de decisión");
        await fila.ClickAsync();
        await Pagina.WaitForURLAsync(new Regex("/cartera/solicitudes/[0-9a-f-]{36}$"));
        await Expect(contenido.Locator("h3").First).ToHaveTextAsync($"Solicitud {numero}");

        SinErrores();
    }

    private static ILocator Kpi(ILocator zona, string rotulo) =>
        zona.Locator(".kpi-card").Filter(new() { Has = zona.Page.Locator(".kpi-label", new() { HasTextRegex = new Regex($"^{Regex.Escape(rotulo)}$") }) }).Locator(".kpi-value");
}
