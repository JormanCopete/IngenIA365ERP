using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using IngenIA365ERP.Navegador.Tests.Infraestructura;
using Microsoft.Playwright;
using Xunit.Abstractions;

namespace IngenIA365ERP.Navegador.Tests.Recorridos;

/// <summary>
/// Lo común de los recorridos de las ventanas del comprobante que el de la etapa 1 no abre (T435): lo que la pantalla pide y manda a Contabilidad, y
/// las celdas de la grilla de líneas por su nombre.
/// </summary>
public abstract class RecorridoDelComprobante(ProductoCompleto producto, ITestOutputHelper salida, string nombre) : Recorrido(producto, salida, nombre)
{
    protected const int Cuenta = 1, Tercero = 2, Cruce = 3, Centro = 4, Sucursal = 5, Debito = 6, Credito = 7, Detalle = 9;

    /// <summary>Lo pedido a Contabilidad, en orden: las escrituras con su cuerpo y las lecturas con su consulta.</summary>
    protected readonly List<(string Metodo, string Ruta, string Consulta, JsonNode? Cuerpo)> Pedidos = [];

    protected ILocator Contenido => Pagina.Locator(".erp-content");
    protected ILocator Pie => Contenido.Locator(".ventana-pie");
    protected ILocator Lineas => Contenido.Locator("table.grilla-lineas tbody tr:not(.fila-de-saldos), .consulta-del-kit tbody tr");
    protected ILocator Titulo => Contenido.Locator("h1, h3").First;

    /// <summary>La fecha del comprobante y la lista de su tipo, que es lo que toma el cursor en cada versión.</summary>
    protected const string FechaDelComprobante = ".encabezado-comprobante .e-date-wrapper input";
    protected string TipoDelComprobante => ConElKit ? ".encabezado-comprobante .e-ddl" : "#comprobante-tipo";

    /// <summary>Las filas que se eligen en las ventanas de F7 y F8.</summary>
    protected const string FilaElegible = "tr.fila-elegible, .kit-tabla-detalle tbody tr.clicable";
    protected ILocator Saldos => Contenido.Locator("tr.fila-de-saldos");

    /// <summary>
    /// Feature 036 (T436): el mismo recorrido corre con la versión de hoy y con la del kit: las mismas teclas llevan al mismo sitio. Cambia cómo se lee una
    /// lista o un campo, no lo que se hace. Las capturas de la del kit terminan en «-kit».
    /// </summary>
    protected bool ConElKit { get; private set; }

    /// <summary>Recorre la ventana en esa versión para ese usuario y deja el interruptor apagado al terminar, pase o falle.</summary>
    protected async Task EnLaVersionAsync(string token, bool conElKit, Func<Task> recorrer)
    {
        ConElKit = conElKit;
        await VentanasDelUsuarioAsync(token, conElKit ? "[\"comprobante-contable\"]" : "[]");
        // Con todas las columnas a la vista y el detalle en la línea, para llamar a las celdas por su posición. Lo automático lo recorre SinDesplazamientoHorizontalRecorrido.
        await VistaDelUsuarioAsync(token, "[\"cuenta\",\"tercero\",\"cruce\",\"centro\",\"sucursal\",\"base\"]", "linea");
        try { await recorrer(); }
        finally { if (conElKit) await VentanasDelUsuarioAsync(token, "[]"); }
    }

    /// <summary>2026-12-21: las columnas y el detalle que eligió el usuario; nulos, lo automático. Los tamaños quedan normales.</summary>
    protected Task VistaDelUsuarioAsync(string token, string? columnas, string? detalle, string? tamano = null) => PreferenciasAsync(token, new()
    {
        ["contabilidad.comprobante.columnas"] = columnas!, ["contabilidad.comprobante.detalle"] = detalle!,
        ["contabilidad.comprobante.ancho-de-campos"] = tamano!, ["contabilidad.comprobante.tamano-de-letra"] = tamano!, ["contabilidad.comprobante.tamano-de-botones"] = tamano!,
    });

    protected ILocator Franja => Contenido.Locator(".franja-del-comprobante");

    protected async Task FotoAsync(string nombreDeLaFoto, params ILocator[] mascaras)
    {
        // Los avisos emergentes se tapan, pero cuántos quedan depende de cuánto tardó lo anterior: en las capturas nuevas se espera a que se vayan.
        if (ConElKit) await Assertions.Expect(Pagina.Locator(".e-toast-message")).ToHaveCountAsync(0);
        // Bajo la línea activa, los saldos ya llegaron: «Consultando saldos…» mide otra cosa y dura lo que tarde el servidor.
        await Assertions.Expect(Contenido).Not.ToContainTextAsync("Consultando saldos");
        await CapturaAsync(ConElKit ? nombreDeLaFoto + "-kit" : nombreDeLaFoto, mascaras);
    }

    protected Task FotoDeAsync(ILocator elemento, string nombreDeLaFoto, params ILocator[] mascaras) =>
        CapturaDeAsync(elemento, ConElKit ? nombreDeLaFoto + "-kit" : nombreDeLaFoto, mascaras);

    protected void AnotarLoQueSePide() => Pagina.Request += (_, r) =>
    {
        var url = new Uri(r.Url);
        if (r.Method == "OPTIONS" || !Regex.IsMatch(url.AbsolutePath, "^/api/(accounting/documents|profile/preferencias|attachments)")) return;
        lock (Pedidos) Pedidos.Add((r.Method, url.AbsolutePath, Uri.UnescapeDataString(url.Query), Json(r.PostData)));
    };

    private static JsonNode? Json(string? texto) => texto is { Length: > 0 } && texto[0] is '{' or '[' ? JsonNode.Parse(texto) : null;

    protected (string Metodo, string Ruta, string Consulta, JsonNode? Cuerpo) Ultimo(string metodo, string ruta)
    {
        lock (Pedidos) return Pedidos.Last(p => p.Metodo == metodo && Regex.IsMatch(p.Ruta, ruta));
    }

    protected int Cuantos(string metodo, string ruta)
    {
        lock (Pedidos) return Pedidos.Count(p => p.Metodo == metodo && Regex.IsMatch(p.Ruta, ruta));
    }

    protected ILocator Celda(int linea, int columna) => Lineas.Nth(linea - 1).Locator("> td").Nth(columna);

    protected ILocator Campo(ILocator zona, string etiqueta) => ConElKit
        ? zona.Locator(".kit-campo", new() { HasText = etiqueta }).Locator("input:not([type=hidden]), textarea").First
        : zona.Locator("label", new() { HasText = etiqueta }).Locator("input:not([type=checkbox]), select, textarea").First;

    /// <summary>Elige en la lista desplegable con ese rótulo: en la de hoy por su valor, en la del kit por lo que se lee.</summary>
    protected async Task ElegirDeLaListaAsync(ILocator zona, string etiqueta, string valor, string texto)
    {
        if (!ConElKit) { await Campo(zona, etiqueta).SelectOptionAsync(valor); return; }
        await zona.Locator(".kit-campo", new() { HasText = etiqueta }).Locator(".e-ddl").First.ClickAsync();
        var abierta = Pagina.Locator(".e-ddl.e-popup-open");
        await abierta.Locator("li", new() { HasText = texto }).First.ClickAsync();
        await Assertions.Expect(abierta).ToHaveCountAsync(0);
    }

    /// <summary>Lo elegido en la lista de esa zona (una celda o un campo): su valor en la de hoy, lo que se lee en la del kit.</summary>
    protected async Task EnLaListaAsync(ILocator zona, string valor, string texto)
    {
        var select = zona.Locator("select").First;
        if (!ConElKit) await Assertions.Expect(select).ToHaveValueAsync(valor);
        else if (await select.CountAsync() > 0) await Assertions.Expect(select.Locator("option:checked")).ToContainTextAsync(texto);
        else await Assertions.Expect(zona.Locator(".e-ddl input").First).ToHaveValueAsync(new Regex(Regex.Escape(texto)));
    }

    /// <summary>La lista desplegable de una celda, que toma el cursor.</summary>
    protected ILocator ListaDe(int linea, int columna) => Celda(linea, columna).Locator("select, .e-ddl").First;

    /// <summary>El campo de texto de una celda que además tiene una lista (el número del documento cruce).</summary>
    protected ILocator TextoDe(int linea, int columna) => Celda(linea, columna).Locator(ConElKit ? "input.e-textbox, .e-control.e-textbox" : "input").First;

    /// <summary>Por su texto y no por su nombre accesible, que en los botones con ícono incluye el carácter del ícono.</summary>
    protected static Task BotonAsync(ILocator zona, string texto) =>
        zona.Locator("button", new() { HasTextRegex = new Regex($@"^\s*{Regex.Escape(texto)}\s*$") }).First.ClickAsync();

    protected Task CursorEnCeldaAsync(int linea, int columna, string paso) =>
        CursorEnCeldaAsync("table.grilla-lineas", linea, columna, paso, "tr:not(.fila-de-saldos)");

    /// <summary>Escribe en el buscador donde está el cursor, espera a que proponga <paramref name="esperado"/> y lo elige con Enter.</summary>
    protected async Task ElegirAsync(string texto, string esperado, string paso)
    {
        await DigitarAsync(texto, paso);
        await Pagina.Locator("[role=listbox] [role=option]", new() { HasText = esperado }).First.WaitForAsync();
        await TeclaAsync("Enter");
    }

    /// <summary>Digita un valor en una celda de importe, desde cualquier sitio.</summary>
    protected async Task ValorEnAsync(int linea, int columna, string cifras)
    {
        await Celda(linea, columna).Locator("input").FocusAsync();
        await CursorEnCeldaAsync(linea, columna, "foco en el importe");
        await DigitarValorAsync(cifras, $"importe de la línea {linea}");
    }

    /// <summary>
    /// El cursor que ya llegó a su campo sigue ahí pasado un segundo. El diálogo de Syncfusion termina de cerrarse 400 ms después y se lo quitaba: con F7 y
    /// F8 quedaba en la página y con F2 volvía al campo desde el que se abrió.
    /// </summary>
    protected async Task ElCursorSigueAsync(string ventana)
    {
        await Pagina.EvaluateAsync("() => { window.__cursor = document.activeElement; }");
        await Task.Delay(1100);
        (await Pagina.EvaluateAsync<bool>("() => document.activeElement === window.__cursor")).Should()
            .BeTrue($"un segundo después de cerrar la ventana de {ventana} el cursor sigue en su campo, y está en «{await Teclado.FocoAsync(Pagina)}»");
    }

    /// <summary>Lo que cambia con el día o la hora: las fechas y el «Borrador guardado 10:20:30».</summary>
    protected ILocator[] LoQueCambia => [.. Fechas(Contenido), RenglonesConFecha(Contenido), Contenido.Locator(".estado-guardado")];
}
