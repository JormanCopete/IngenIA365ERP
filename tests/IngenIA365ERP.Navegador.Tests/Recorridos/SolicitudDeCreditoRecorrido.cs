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
/// Corre con la versión de hoy y con la del kit (T441), con las mismas teclas.
/// El monto y las cuotas del simulador son el campo de valor del kit: el monto se escribe sin puntos de miles, y «50.000» no se acepta y dice qué escribir (036).
/// </summary>
[Collection(ColeccionDeNavegador.Nombre)]
public sealed class SolicitudDeCreditoRecorrido(ProductoCompleto producto, ITestOutputHelper salida)
    : RecorridoDeSolicitud(producto, salida, "solicitud-de-credito")
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public Task Simular_radicar_y_abrir_el_detalle(bool conElKit) => EnLaVersionAsync(conElKit, RecorrerAsync);

    private async Task RecorrerAsync(PilotoDeCartera coop)
    {
        var documento = coop.DocumentoParaSolicitar!;
        await EntrarAsync(coop.Administrador);
        await IrAsync("/cartera/solicitudes/nueva");

        var contenido = Contenido;
        var pasoActual = contenido.Locator("ol.pasos-solicitud li.actual");
        var simulador = contenido.Locator(".simulador-credito");
        await Expect(pasoActual).ToContainTextAsync("Simular");
        await FotoAsync("solicitud-vacia", Fechas(contenido));

        // ---- Paso 1, con el teclado: línea, monto, cuotas y persona ----
        var tiempos = Cronometro = new Tiempos(ConElKit ? "solicitud-kit" : "solicitud");
        if (ConElKit) await ElegirAsync(Marco(simulador, "Línea de crédito"), "", "ORIGEN · Consumo para la originación");
        else
        {
            var linea = simulador.Locator("select[aria-label='Línea de crédito']");
            await linea.FocusAsync();
            await linea.SelectOptionAsync(new SelectOptionValue { Label = "ORIGEN · Consumo para la originación" });
        }
        await Expect(simulador).ToContainTextAsync("plazo de 1 a 60 meses");
        await ListaAsync();
        await TeclaAsync("Enter");
        // 036 (decisión del dueño, 2026-12-15): el punto es siempre decimal, y un monto en pesos enteros no los lleva: «50.000» no se
        // acepta, ni como cincuenta ni como cincuenta mil, y el campo dice qué escribir. Enter no avanza: el cursor se queda y lo escrito queda seleccionado.
        await CursorEnCampoAsync("Monto", "Enter en la línea");
        var campoDelMonto = simulador.Locator(".kit-campo", new() { HasTextRegex = new Regex(@"^\s*Monto") });
        await DigitarAsync("50.000", "monto con punto");
        await TeclaAsync("Enter");
        await NoSeHizoNadaAsync(campoDelMonto.Locator("input"), "El punto es el decimal y aquí no van decimales: si son miles, escriba 50000.", "Enter en el monto");
        await DigitarAsync("2000000", "monto");
        await TeclaAsync("Enter");
        await CursorEnCampoAsync("Cuotas", "Enter en el monto");
        await Expect(campoDelMonto.Locator("input")).ToHaveValueAsync("2000000");
        await DigitarAsync("24", "cuotas");
        await TeclaAsync("Enter");
        await CursorEnCampoAsync("Periodicidad", "Enter en las cuotas");
        await TeclaAsync("Enter");
        await CursorEnCampoAsync("Sistema", "Enter en la periodicidad");
        await TeclaAsync("Enter");
        await CursorEnCampoAsync("Fecha de desembolso", "Enter en el sistema");
        await TeclaAsync("Enter");
        await CursorEnAsync(Buscador, "Enter en la fecha de desembolso");
        await DigitarAsync(documento, "documento del solicitante");
        await Expect(contenido.Locator(".lista-de-busqueda [role=option]")).ToHaveCountAsync(1);
        await TeclaAsync("Enter");
        await Expect(simulador.Locator(".persona-chip")).ToContainTextAsync(documento);

        // ---- Simular ----
        await tiempos.MedirAsync("«Simular» pinta el plan", async () =>
        {
            await simulador.Locator("button", new() { HasText = "Simular" }).First.ClickAsync();
            // Cuadro por cuadro: Expect mira a los 0, 100 y 250 ms, y con esos saltos una diferencia de unos milisegundos parece del doble.
            await Pagina.WaitForFunctionAsync("() => document.querySelectorAll('.simulador-credito table.data-grid tbody tr').length === 24");
        });
        await Expect(Kpi(simulador, "Tasa efectiva anual")).ToHaveTextAsync("22 %");
        await Expect(simulador).ToContainTextAsync("2.000.000 COP en 24 cuotas (Mensual)");
        // Los intereses de cada cuota dependen del día en que se simula: se tapan las cifras y queda la forma.
        await FotoAsync("con-la-simulacion",
            [simulador.Locator("table.data-grid tbody"), Kpi(simulador, "Costo total"), simulador.Locator("p.texto-apoyo").Last, .. Fechas(contenido)]);

        // ---- Paso 2: usar la simulación y completar los datos del solicitante con el teclado ----
        await tiempos.MedirAsync("«Usar en la solicitud» abre los datos", async () =>
        {
            await simulador.Locator("button", new() { HasText = "Usar en la solicitud" }).ClickAsync();
            await Pagina.WaitForFunctionAsync("() => document.querySelector('ol.pasos-solicitud li.actual')?.textContent.includes('Datos del solicitante')");
        });
        await Expect(contenido).ToContainTextAsync("Para guardar falta: la oficina.");
        await ElegirAsync(Marco(contenido, "Oficina"), coop.Caja.Escenario.Originacion.Usuarios.O1.AgenciaPublicId.ToString(), "Agencia O1");
        if (!ConElKit) await Campo(contenido, "Oficina").FocusAsync();
        await Expect(contenido).Not.ToContainTextAsync("Para guardar falta");
        await TeclaAsync("Enter");
        await CursorEnCampoAsync("Destino", "Enter en la oficina");
        await DigitarAsync("Libre inversion", "destino");
        await TeclaAsync("Enter");
        await CursorEnCampoAsync("Forma de pago", "Enter en el destino");
        await TeclaAsync("Enter");
        await CursorEnCampoAsync("Abonos extraordinarios a capital", "Enter en la forma de pago");
        await TeclaAsync("Enter");
        await CursorEnCampoAsync("Ingreso mensual del solicitante", "Enter en los abonos");
        await DigitarAsync("5000000", "ingreso mensual");
        await TeclaAsync("Enter");
        await CursorEnCampoAsync("Gasto mensual", "Enter en el ingreso");
        await DigitarAsync("1000000", "gasto mensual");
        await TeclaAsync("Enter");
        await CursorEnCampoAsync("Cuotas que paga a otras entidades", "Enter en el gasto");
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
        tiempos.Guardar(Salida);
        Cronometro = null;
        await ListaAsync();
        await Expect(Titulo).ToHaveTextAsync("Solicitud en borrador");
        await Expect(pasoActual).ToContainTextAsync("Documentos y radicación");

        // ---- Paso 3: radicar ----
        await contenido.Locator("button", new() { HasText = "Radicar" }).First.ClickAsync();
        await AvisoAsync("Solicitud radicada con el número SOL-");
        await Expect(pasoActual).ToContainTextAsync("Decisión");
        await Expect(Kpi(contenido, "Estado")).ToHaveTextAsync("Pendiente de decisión");
        await Expect(Kpi(contenido, "Monto")).ToHaveTextAsync("2.000.000 COP");
        await ListaAsync();
        var numero = (await Titulo.InnerTextAsync()).Replace("Solicitud ", "").Trim();
        numero.Should().MatchRegex(@"^SOL-\d{6}$");
        await FotoAsync("detalle-radicado",
            [RenglonesConFecha(contenido), contenido.Locator(".info-card .aviso span.texto-tenue"), .. Fechas(contenido)]);

        // ---- Abrir el detalle desde la lista ----
        await IrAsync("/cartera/solicitudes");
        var fila = contenido.Locator("tbody tr", new() { HasText = numero });
        await Expect(fila).ToHaveCountAsync(1);
        await Expect(fila).ToContainTextAsync("Pendiente de decisión");
        await fila.ClickAsync();
        await Pagina.WaitForURLAsync(new Regex("/cartera/solicitudes/[0-9a-f-]{36}$"));
        await Expect(Titulo).ToHaveTextAsync($"Solicitud {numero}");

        SinErrores();
    }

    private static ILocator Kpi(ILocator zona, string rotulo) =>
        zona.Locator(".kpi-card").Filter(new() { Has = zona.Page.Locator(".kpi-label", new() { HasTextRegex = new Regex($"^{Regex.Escape(rotulo)}$") }) }).Locator(".kpi-value");
}
