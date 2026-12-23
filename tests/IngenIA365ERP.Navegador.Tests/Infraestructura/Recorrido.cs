using Microsoft.Playwright;
using Xunit.Abstractions;

namespace IngenIA365ERP.Navegador.Tests.Infraestructura;

/// <summary>
/// Lo común de un recorrido (contracts/recorridos.md): abre la pestaña con las reglas del piloto, entra por la pantalla, vigila la
/// consola del navegador y las respuestas 5xx de la API mientras dura, da las capturas de referencia y comprueba, después de cada
/// paso del guion de teclado, dónde quedó el cursor.
/// </summary>
public abstract class Recorrido(ProductoCompleto producto, ITestOutputHelper salida, string nombre) : IAsyncLifetime
{
    private readonly List<string> _fallas = [];
    private readonly string _nombre = nombre;
    private int _peticionesEnVuelo;
    private long _ultimaPeticion = Environment.TickCount64;

    /// <summary>Cuánto tiempo sin peticiones de datos cuenta como «la pantalla terminó» (Playwright usa 500 ms para la carga inicial).</summary>
    private const int QuietudMs = 300;

    protected ProductoCompleto Producto { get; } = producto;
    protected ITestOutputHelper Salida { get; } = salida;
    protected IPage Pagina { get; private set; } = null!;
    protected Capturas Capturas { get; } = new(producto, nombre);

    /// <summary>
    /// 036 (T431): si el recorrido lo pone, cada tecla o lectura del lector seguida de una comprobación del cursor queda medida con el nombre
    /// de su paso, sin cambiar el guion. La versión de hoy y la del kit se miden así con las mismas palabras.
    /// </summary>
    protected Tiempos? Cronometro { get; set; }

    private readonly System.Diagnostics.Stopwatch _desdeLaTecla = new();

    private void EmpezarAMedir()
    {
        if (Cronometro is not null) _desdeLaTecla.Restart();
    }

    private Task DigitarMidiendoAsync(string texto, string paso) => Cronometro is { } tiempos && texto.Length > 1
        ? tiempos.MedirAsync($"digitar: {paso}", () => Teclado.DigitarAsync(Pagina, texto), texto.Length)
        : Teclado.DigitarAsync(Pagina, texto);

    private void AnotarElPaso(string paso)
    {
        if (Cronometro is null || !_desdeLaTecla.IsRunning) return;
        _desdeLaTecla.Stop();
        Cronometro.Anotar(paso, _desdeLaTecla.Elapsed.TotalMilliseconds);
    }

    public Task InitializeAsync() => Task.CompletedTask;

    public async Task DisposeAsync()
    {
        if (Pagina is null) return;
        // Si algo falló antes de SinErrores, lo que dijo el navegador es la mejor pista.
        foreach (var falla in _fallas) Salida.WriteLine($"Falla: {falla}");
        // Cómo quedó la pantalla al terminar, pase o falle: para leer un fallo sin volver a correrlo (la sube también el flujo de CI).
        try
        {
            var carpeta = Path.Combine(SitioWeb.RaizDelRepositorio(), "TestResults", "capturas", _nombre);
            Directory.CreateDirectory(carpeta);
            await Pagina.ScreenshotAsync(new() { Path = Path.Combine(carpeta, "ultimo-estado.png") });
        }
        catch (PlaywrightException) { }
        await Pagina.Context.CloseAsync();
    }

    /// <summary>Abre la pestaña y entra con el usuario de la corrida.</summary>
    protected async Task EntrarAsync(Usuario usuario)
    {
        Pagina = await Producto.PaginaNuevaAsync();
        Pagina.Console += (_, m) =>
        {
            if (m.Type == "error" && !EsRuidoConocido(m.Text)) _fallas.Add($"consola: {m.Text}");
        };
        Pagina.PageError += (_, error) => _fallas.Add($"error de la página: {error}");
        Pagina.Response += (_, r) =>
        {
            if (r.Status >= 500) _fallas.Add($"{r.Status} {r.Request.Method} {new Uri(r.Url).PathAndQuery}");
        };
        Pagina.Request += (_, r) => { if (EsDeDatos(r)) Contar(+1); };
        Pagina.RequestFinished += (_, r) => { if (EsDeDatos(r)) Contar(-1); };
        Pagina.RequestFailed += (_, r) => { if (EsDeDatos(r)) Contar(-1); };
        await Sesion.EntrarAsync(Pagina, usuario);
    }

    /// <summary>
    /// Lo que la consola dice en rojo sin que sea un error del producto: el navegador anota ahí toda respuesta 4xx («Failed to load
    /// resource»), y las pantallas las esperan (una validación devuelve 400 o 422, una búsqueda sin resultado 404).
    /// </summary>
    private static bool EsRuidoConocido(string texto) =>
        texto.StartsWith("Failed to load resource: the server responded with a status of 4", StringComparison.Ordinal);

    protected Task IrAsync(string ruta) => Sesion.IrAsync(Pagina, ruta);

    /// <summary>
    /// Espera a que la pantalla termine lo que hacía: ninguna petición de datos en vuelo durante <see cref="QuietudMs"/> y ningún indicador de
    /// carga a la vista. La espera de Playwright por la red quieta sólo vale para la carga de la página: después de la primera vez responde
    /// enseguida, y una búsqueda que sale 200 ms después de la última tecla llegaba cuando el recorrido ya había seguido. Y puede no responder
    /// nunca: si se retira un marco (el de la tirilla) justo después de una petición, se queda esperando hasta que salga otra.
    /// </summary>
    protected async Task ListaAsync()
    {
        await Sesion.SinIndicadoresAsync(Pagina);
        var limite = Environment.TickCount64 + 20_000;
        while (Volatile.Read(ref _peticionesEnVuelo) > 0 || Environment.TickCount64 - Interlocked.Read(ref _ultimaPeticion) < QuietudMs)
        {
            if (Environment.TickCount64 > limite)
                throw new Xunit.Sdk.XunitException($"La pantalla siguió pidiendo datos durante 20 s ({Volatile.Read(ref _peticionesEnVuelo)} en vuelo).");
            await Task.Delay(50);
        }
        await Sesion.SinIndicadoresAsync(Pagina);
    }

    private static bool EsDeDatos(IRequest peticion) => peticion.ResourceType is "fetch" or "xhr";

    private void Contar(int cambio)
    {
        Interlocked.Add(ref _peticionesEnVuelo, cambio);
        Interlocked.Exchange(ref _ultimaPeticion, Environment.TickCount64);
    }

    /// <summary>
    /// Espera a que el cursor esté en <paramref name="selector"/> y, si no llega, dice dónde quedó. Después espera un cuadro: la capa
    /// de teclado selecciona el contenido un instante después de recibir el foco, y una tecla mandada antes se la lleva.
    /// </summary>
    protected async Task CursorEnAsync(string selector, string paso)
    {
        try
        {
            await Pagina.WaitForFunctionAsync(
                "s => { const e = document.activeElement; return !!e && e !== document.body && e.matches(s); }", selector,
                new PageWaitForFunctionOptions { Timeout = 10_000 });
        }
        catch (TimeoutException)
        {
            throw new Xunit.Sdk.XunitException($"{paso}: el cursor debía quedar en «{selector}» y quedó en «{await Teclado.FocoAsync(Pagina)}».");
        }
        await Pagina.EvaluateAsync("() => new Promise(r => requestAnimationFrame(() => requestAnimationFrame(r)))");
        AnotarElPaso(paso);
    }

    /// <summary>
    /// Lo mismo cuando el campo no tiene un selector propio: comprueba que el cursor está dentro del <paramref name="contenedor"/>
    /// más cercano (una etiqueta, una fila) cuyo texto empieza por <paramref name="texto"/>.
    /// </summary>
    protected async Task CursorDentroDeAsync(string contenedor, string texto, string paso)
    {
        try
        {
            await Pagina.WaitForFunctionAsync(
                "([c, t]) => { const e = document.activeElement; const l = e && e !== document.body && e.closest(c); return !!l && l.innerText.trim().replace(/\\s+/g, ' ').startsWith(t); }",
                new[] { contenedor, texto }, new PageWaitForFunctionOptions { Timeout = 10_000 });
        }
        catch (TimeoutException)
        {
            throw new Xunit.Sdk.XunitException($"{paso}: el cursor debía quedar en «{texto}» y quedó en «{await Teclado.FocoAsync(Pagina)}».");
        }
        await Pagina.EvaluateAsync("() => new Promise(r => requestAnimationFrame(() => requestAnimationFrame(r)))");
        AnotarElPaso(paso);
    }

    /// <summary>Comprueba que el cursor quedó en un botón con ese texto.</summary>
    protected Task CursorEnBotonAsync(string texto, string paso) => CursorDentroDeAsync("button, a", texto, paso);

    /// <summary>Digita en el campo donde está el cursor y comprueba que quedó escrito lo mismo: ninguna tecla perdida.</summary>
    protected async Task DigitarAsync(string texto, string paso)
    {
        await DigitarMidiendoAsync(texto, paso);
        var escrito = await Pagina.EvaluateAsync<string>("() => document.activeElement?.value ?? ''");
        escrito.Should().Be(texto, $"{paso}: lo digitado debe llegar entero al campo «{await Teclado.FocoAsync(Pagina)}»");
    }

    /// <summary>
    /// Digita una cantidad o un valor y comprueba que llegaron todas las cifras. El campo puede pintarlas con separadores mientras
    /// se escribe: se comparan las cifras, no el formato.
    /// </summary>
    protected async Task DigitarValorAsync(string cifras, string paso)
    {
        await DigitarMidiendoAsync(cifras, paso);
        var escrito = await Pagina.EvaluateAsync<string>("() => (document.activeElement?.value ?? '').replace(/[,.]00$/, '').replace(/[^0-9]/g, '')");
        escrito.Should().Be(cifras, $"{paso}: las cifras digitadas deben llegar enteras al campo «{await Teclado.FocoAsync(Pagina)}»");
    }

    protected Task TeclaAsync(string tecla)
    {
        EmpezarAMedir();
        return Teclado.TeclaAsync(Pagina, tecla);
    }

    /// <summary>La ráfaga del lector de códigos de barras con su Enter, sobre el campo donde esté el cursor.</summary>
    protected Task LectorAsync(string codigo)
    {
        EmpezarAMedir();
        return Teclado.LectorAsync(Pagina, codigo);
    }

    /// <summary>
    /// Comprueba que el cursor está en esa fila (1, 2, 3…) y esa columna (desde 0) de una tabla de líneas. <paramref name="filas"/>
    /// dice cuáles renglones cuentan como línea (la grilla del comprobante intercala un renglón de saldos).
    /// </summary>
    protected async Task CursorEnCeldaAsync(string tabla, int fila, int columna, string paso, string filas = "tr")
    {
        const string Donde = """
            ([tabla, filas]) => {
                const e = document.activeElement; const td = e && e !== document.body && e.closest('td');
                if (!td || !td.closest(tabla)) return 'fuera de la tabla';
                const lineas = [...td.closest('tbody').children].filter(f => f.matches(filas));
                return (lineas.indexOf(td.parentElement) + 1) + ':' + [...td.parentElement.children].indexOf(td);
            }
            """;
        var argumentos = new[] { tabla, filas };
        try
        {
            await Pagina.WaitForFunctionAsync($"([a, d]) => ({Donde})(a) === d", new object[] { argumentos, $"{fila}:{columna}" },
                new PageWaitForFunctionOptions { Timeout = 10_000 });
        }
        catch (TimeoutException)
        {
            throw new Xunit.Sdk.XunitException(
                $"{paso}: el cursor debía quedar en la línea {fila}, columna {columna}, y quedó en «{await Pagina.EvaluateAsync<string>(Donde, argumentos)}» ({await Teclado.FocoAsync(Pagina)}).");
        }
        await Pagina.EvaluateAsync("() => new Promise(r => requestAnimationFrame(() => requestAnimationFrame(r)))");
        AnotarElPaso(paso);
    }

    /// <summary>Pone el cursor en un campo, como al llegar con Tab (el primer paso de un guion de teclado).</summary>
    protected async Task PonerCursorAsync(string selector)
    {
        await Pagina.Locator(selector).First.FocusAsync();
        await Pagina.EvaluateAsync("() => new Promise(r => requestAnimationFrame(() => requestAnimationFrame(r)))");
    }

    /// <summary>La captura de la pantalla en un momento clave, comparada con su referencia.</summary>
    protected async Task CapturaAsync(string nombreDeLaCaptura, params ILocator[] mascaras)
    {
        await AsentarAsync();
        // El aviso emergente aparece y se va solo: se tapa siempre, junto con lo que el recorrido diga que cambia entre corridas.
        ILocator[] todas = [.. mascaras, Pagina.Locator(".e-toast")];
        await Capturas.CompararAsync(Pagina, nombreDeLaCaptura, todas);
    }

    /// <summary>La captura de un solo elemento (un diálogo, un panel): lo de alrededor no entra.</summary>
    protected async Task CapturaDeAsync(ILocator elemento, string nombreDeLaCaptura, params ILocator[] mascaras)
    {
        await AsentarAsync();
        await Capturas.CompararAsync(elemento, nombreDeLaCaptura, mascaras);
    }

    /// <summary>Nada cargando, las letras ya cargadas y dos cuadros pintados: lo que se captura es lo que quedó, no lo que venía.</summary>
    private async Task AsentarAsync()
    {
        await ListaAsync();
        await Pagina.EvaluateAsync("() => document.fonts.ready.then(() => new Promise(r => requestAnimationFrame(() => requestAnimationFrame(r))))");
    }

    /// <summary>El diálogo abierto (el de encima, si hay varios).</summary>
    protected ILocator Dialogo => Pagina.Locator(".e-dialog.e-popup-open").Last;

    /// <summary>
    /// Espera a que el diálogo esté abierto y haya tomado el cursor. Hoy lo toma unas décimas de segundo después de abrirse, y
    /// mientras tanto Esc no lo cierra: por eso se espera por el cursor y no por tiempo.
    /// </summary>
    protected async Task<ILocator> DialogoAbiertoAsync(string paso)
    {
        await Dialogo.WaitForAsync();
        try
        {
            await Pagina.WaitForFunctionAsync(
                "() => { const d = [...document.querySelectorAll('.e-dialog.e-popup-open')].pop(); return !!d && d.contains(document.activeElement); }",
                null, new() { Timeout = 10_000 });
        }
        catch (TimeoutException)
        {
            throw new Xunit.Sdk.XunitException($"{paso}: el diálogo abrió y no tomó el cursor; quedó en «{await Teclado.FocoAsync(Pagina)}».");
        }
        await ListaAsync();
        return Dialogo;
    }

    /// <summary>Esc cierra el diálogo abierto.</summary>
    protected async Task CerrarConEscAsync(string paso)
    {
        var abiertos = await Pagina.Locator(".e-dialog.e-popup-open").CountAsync();
        await TeclaAsync("Escape");
        try
        {
            await Pagina.WaitForFunctionAsync("n => document.querySelectorAll('.e-dialog.e-popup-open').length < n", abiertos, new() { Timeout = 10_000 });
        }
        catch (TimeoutException)
        {
            throw new Xunit.Sdk.XunitException($"{paso}: Esc no cerró el diálogo; el cursor estaba en «{await Teclado.FocoAsync(Pagina)}».");
        }
    }

    private const string UnaFecha = @"(\d{2}/\d{2}/\d{4}|\d{4}-\d{2}-\d{2})";

    /// <summary>Lo que cambia con el día dentro de una zona: las celdas que son una fecha y los campos de fecha.</summary>
    protected static ILocator[] Fechas(ILocator zona) =>
    [
        zona.Locator("td, th, span, small, dd").Filter(new() { HasTextRegex = new System.Text.RegularExpressions.Regex($@"^\s*{UnaFecha}( \d{{2}}:\d{{2}}(:\d{{2}})?)?\s*$") }),
        zona.Locator("input[type=date], input[type=datetime-local], input[type=time], .e-date-wrapper"),
    ];

    /// <summary>Los renglones de texto de una zona que traen una fecha entre otras palabras («Desembolso previsto: 12/12/2026 · …»).</summary>
    protected static ILocator RenglonesConFecha(ILocator zona) =>
        zona.Locator("p, li, dd, small").Filter(new() { HasTextRegex = new System.Text.RegularExpressions.Regex(UnaFecha) });

    /// <summary>El texto del último aviso emergente (el más reciente).</summary>
    protected async Task<string> UltimoAvisoAsync()
    {
        var avisos = Pagina.Locator(".e-toast");
        await avisos.Last.WaitForAsync();
        return (await avisos.Last.InnerTextAsync()).Replace('\n', ' ');
    }

    /// <summary>
    /// 036 (2026-12-15): con un valor que no se entiende, la tecla o el clic no hicieron nada: el motivo está a la vista bajo el campo y en
    /// el aviso de encima, y el cursor quedó en el campo.
    /// </summary>
    protected async Task NoSeHizoNadaAsync(ILocator campo, string motivo, string paso)
    {
        Salida.WriteLine($"Sin entender: {paso}");
        await Assertions.Expect(Pagina.Locator(".aviso-de-valor")).ToContainTextAsync("No se hizo nada: corrija primero este valor." + motivo);
        await Assertions.Expect(campo).ToBeFocusedAsync();
        await Assertions.Expect(campo).ToHaveAttributeAsync("data-sin-entender", motivo);
        await Assertions.Expect(campo.Locator("xpath=following-sibling::span[@role='alert']")).ToHaveTextAsync(motivo);
        // Se quita para que el intento siguiente no pase con el aviso de éste.
        await Pagina.EvaluateAsync("() => document.querySelector('.aviso-de-valor').remove()");
    }

    /// <summary>Espera a que aparezca un aviso emergente con ese texto (los avisos se apilan: se busca en todos).</summary>
    protected Task AvisoAsync(string texto) =>
        Pagina.Locator(".e-toast", new PageLocatorOptions { HasText = texto }).First.WaitForAsync();

    /// <summary>
    /// Enciende o apaga ventanas nuevas para el administrador del piloto (su preferencia <c>ui.ventanas-nuevas</c>): los recorridos de una
    /// ventana con el kit la encienden al empezar y la apagan al terminar, pase o falle (T416, T411).
    /// </summary>
    protected Task VentanasDelUsuarioAsync(Siembra.PilotoComercial coop, string ventanas) => VentanasDelUsuarioAsync(coop.Token, ventanas);

    /// <summary>Lo mismo con el testigo de sesión del administrador de otro piloto (T421, el de Cartera).</summary>
    protected Task VentanasDelUsuarioAsync(string token, string ventanas) =>
        PreferenciasAsync(token, new() { ["ui.ventanas-nuevas"] = ventanas });

    /// <summary>Escribe preferencias del administrador del piloto por la API, para dejarlas como las espera otro recorrido.</summary>
    protected async Task PreferenciasAsync(string token, Dictionary<string, string> preferencias)
    {
        using var http = Producto.Api.CreateClient();
        using var respuesta = await IngenIA365ERP.API.IntegrationTests.Lending.CarteraE2E.ConClaveAsync(http, token, HttpMethod.Put,
            "/api/profile/preferencias", new { preferencias });
        respuesta.IsSuccessStatusCode.Should().BeTrue($"las preferencias del usuario ({string.Join(", ", preferencias)}): «{await respuesta.Content.ReadAsStringAsync()}»");
    }

    /// <summary>El cierre del recorrido: ni errores en la consola ni respuestas 5xx mientras duró.</summary>
    protected void SinErrores()
    {
        foreach (var nueva in Capturas.Nuevas) Salida.WriteLine($"Captura de referencia nueva: {nueva}");
        _fallas.Should().BeEmpty("un recorrido falla con un error en la consola del navegador o una respuesta 5xx de la API");
    }
}
