using IngenIA365ERP.Navegador.Tests.Infraestructura;
using Microsoft.Playwright;
using Xunit.Abstractions;

namespace IngenIA365ERP.Navegador.Tests.Kit;

/// <summary>
/// El catálogo vivo del kit (feature 036, T323) en un navegador de verdad. Saca la captura de referencia de cada componente en sus
/// estados (<c>Capturas/{plataforma}/kit/</c>) y comprueba lo que bUnit no puede: el recorrido de Enter en las líneas, el foco
/// después de agregar o quitar una línea y Esc en el diálogo. No es uno de los diez recorridos: no necesita contenedores y se corre
/// solo con <c>--filter "FullyQualifiedName~Navegador.Tests.Kit"</c>.
/// </summary>
[Collection(ColeccionDelCatalogo.Nombre)]
public sealed class CatalogoDelKitTests(SitioDelCatalogo catalogo, ITestOutputHelper salida) : IAsyncLifetime
{
    private static readonly string[] Secciones =
    [
        "botones", "texto", "dinero", "fecha", "listas", "casillas", "seleccion", "tabla-detalle", "tabla-datos", "arbol", "informe", "lineas",
        "dialogo", "pestanas",
    ];

    /// <summary>Deja a la vista sólo la sección dada (o todas, con null).</summary>
    private const string MostrarSolo =
        "clave => document.querySelectorAll('[data-catalogo]').forEach(s => s.style.display = clave === null || s.dataset.catalogo === clave ? '' : 'none')";

    private readonly List<string> _errores = [];
    private IPage _pagina = null!;

    public async Task InitializeAsync()
    {
        _pagina = await catalogo.PaginaNuevaAsync();
        _pagina.Console += (_, m) =>
        {
            // El navegador anota en rojo toda respuesta 4xx; el catálogo no pide nada, pero el arranque puede preguntar y recibir 404.
            if (m.Type == "error" && !m.Text.StartsWith("Failed to load resource: the server responded with a status of 4", StringComparison.Ordinal))
                _errores.Add(m.Text);
        };
        _pagina.PageError += (_, error) => _errores.Add($"error de la página: {error}");
        await _pagina.GotoAsync("/dev/kit");
        await Assertions.Expect(_pagina.Locator("[data-catalogo-listo='si']")).ToBeVisibleAsync();
        // Las grillas de Syncfusion pintan sus filas después del primer render.
        await Assertions.Expect(_pagina.Locator(".kit-tabla-datos .e-row")).ToHaveCountAsync(20);
        await Assertions.Expect(_pagina.Locator(".kit-arbol-datos .e-row")).ToHaveCountAsync(6);
        await _pagina.Mouse.MoveAsync(0, 0);
    }

    public async Task DisposeAsync()
    {
        try
        {
            var carpeta = Path.Combine(SitioWeb.RaizDelRepositorio(), "TestResults", "capturas", "kit");
            Directory.CreateDirectory(carpeta);
            await _pagina.ScreenshotAsync(new() { Path = Path.Combine(carpeta, "ultimo-estado.png"), FullPage = true });
        }
        catch (PlaywrightException ex)
        {
            salida.WriteLine($"No se pudo guardar cómo quedó la página: {ex.Message}");
        }
        await _pagina.Context.CloseAsync();
    }

    [Fact]
    public async Task Cada_componente_en_sus_estados_se_ve_como_su_referencia()
    {
        var capturas = new Capturas(() => catalogo.Navegador, "kit");
        await Assertions.Expect(_pagina.Locator("[data-catalogo]")).ToHaveCountAsync(Secciones.Length);

        foreach (var seccion in Secciones)
        {
            // Sólo la sección que se captura queda a la vista. Si no, su posición depende de lo que miden las de arriba, que puede
            // ser fraccionario: un cambio de medio píxel en una sección le cambiaba el alto a la captura de la siguiente.
            await _pagina.EvaluateAsync(MostrarSolo, seccion);
            var zona = _pagina.Locator($"[data-catalogo='{seccion}']");
            await zona.ScrollIntoViewIfNeededAsync();
            await capturas.CompararAsync(zona, seccion);
        }
        await _pagina.EvaluateAsync(MostrarSolo, (string?)null);

        await AbrirYCapturarAsync(capturas, "Diálogo M", ".e-dialog.kit-dialogo-m", "dialogo-m");
        await AbrirYCapturarAsync(capturas, "Diálogo esperando, con error", ".e-dialog.kit-dialogo-s", "dialogo-esperando-con-error");

        foreach (var nueva in capturas.Nuevas) salida.WriteLine($"Referencia nueva: {nueva}");
        _errores.Should().BeEmpty("la consola del navegador no debe traer errores");
    }

    [Fact]
    public async Task En_las_lineas_Enter_recorre_la_linea_y_vuelve_a_la_entrada_y_el_foco_sigue_al_agregar_y_quitar()
    {
        await _pagina.Locator("#catalogo-linea-0-cantidad").ClickAsync();
        await _pagina.Keyboard.PressAsync("Enter");
        await Assertions.Expect(_pagina.Locator("#catalogo-linea-0-precio")).ToBeFocusedAsync();
        await _pagina.Keyboard.PressAsync("Enter");
        await Assertions.Expect(_pagina.Locator("#catalogo-producto")).ToBeFocusedAsync();

        // Sin Exact: el ícono del botón (e-plus) es una letra de la fuente de íconos y cuenta en su nombre accesible.
        await _pagina.GetByRole(AriaRole.Button, new() { Name = "Agregar línea" }).ClickAsync();
        await Assertions.Expect(_pagina.Locator("#catalogo-linea-2-cantidad")).ToBeFocusedAsync();

        await _pagina.Keyboard.PressAsync("Control+Delete");
        await Assertions.Expect(_pagina.Locator("[data-catalogo='lineas'] .kit-lineas").First.Locator("tbody tr")).ToHaveCountAsync(2);
        await Assertions.Expect(_pagina.Locator("#catalogo-producto")).ToBeFocusedAsync();
        _errores.Should().BeEmpty("la consola del navegador no debe traer errores");
    }

    [Fact]
    public async Task Un_campo_de_valor_queda_seleccionado_al_entrar_con_clic()
    {
        // 036 (hallazgo de la etapa 1): antes sólo se seleccionaba al entrar con el teclado; con clic se digitaba encima del valor.
        const string Seleccion = "() => { const e = document.activeElement; return e ? `${e.selectionStart}-${e.selectionEnd}-${e.value.length}` : ''; }";
        var valor = _pagina.Locator("[data-catalogo='dinero']").GetByLabel("Valor", new() { Exact = true });
        await valor.ClickAsync();
        await Assertions.Expect(valor).ToBeFocusedAsync();
        await _pagina.WaitForFunctionAsync("() => { const e = document.activeElement; return e.selectionStart === 0 && e.selectionEnd === e.value.length && e.value.length > 0; }");
        await _pagina.Keyboard.TypeAsync("75000");
        await Assertions.Expect(valor).ToHaveValueAsync("75000");

        // El segundo clic, con el cursor ya adentro, pone el cursor donde se hizo.
        await valor.ClickAsync(new() { Position = new() { X = 4, Y = 8 } });
        await _pagina.WaitForTimeoutAsync(100);
        (await _pagina.EvaluateAsync<string>(Seleccion)).Should().MatchRegex(@"^(\d+)-\1-5$", "el segundo clic no selecciona todo");

        // Un campo de texto sigue como antes: con clic no se selecciona.
        var nombre = _pagina.Locator("[data-catalogo='texto'] .kit-campo", new() { HasText = "Nombre" }).Locator("input");
        await nombre.ClickAsync();
        await Assertions.Expect(nombre).ToBeFocusedAsync();
        await _pagina.WaitForTimeoutAsync(100);
        (await _pagina.EvaluateAsync<string>(Seleccion)).Should().MatchRegex(@"^(\d+)-\1-\d+$", "un campo de texto no se selecciona con clic");
        _errores.Should().BeEmpty("la consola del navegador no debe traer errores");
    }

    [Fact]
    public async Task Cada_campo_del_kit_se_llama_como_su_rotulo()
    {
        // 036 (hallazgo de la etapa 3): Syncfusion les ponía aria-label «datepicker» o «textbox», que tapaban el rótulo en español.
        // Se mira lo que recibe el cursor: en la lista desplegable es su envoltorio (role=combobox); el input de adentro no se enfoca.
        var campos = await _pagina.EvaluateAsync<string[][]>(
            """
            () => [...document.querySelectorAll('[data-catalogo] .kit-campo > label[for]')].map((l, i) => {
                const control = document.getElementById(l.htmlFor);
                const enfocable = control && control.tabIndex < 0 ? (control.closest('[role=combobox]') ?? control) : control;
                enfocable?.setAttribute('data-prueba-nombre', String(i));
                return [String(i), l.childNodes[0].textContent.trim()];
            })
            """);
        campos.Should().HaveCountGreaterThan(10, "el catálogo muestra los campos del kit con su rótulo");
        foreach (var campo in campos)
            await Assertions.Expect(_pagina.Locator($"[data-prueba-nombre='{campo[0]}']")).ToHaveAccessibleNameAsync(campo[1]);
    }

    [Fact]
    public async Task En_la_lista_corta_Enter_pasa_al_campo_siguiente_y_con_la_lista_abierta_elige()
    {
        // 036 (T416, hallazgo de Productos con el kit): Enter abría la lista en vez de pasar al campo siguiente, como hace un select.
        var zona = _pagina.Locator("[data-catalogo='listas']");
        var banco = ListaDelCatalogo(zona, "Banco");
        var destino = ListaDelCatalogo(zona, "Banco destino");
        await banco.FocusAsync();
        await _pagina.Keyboard.PressAsync("Enter");
        await Assertions.Expect(destino).ToBeFocusedAsync();
        await Assertions.Expect(banco).ToHaveAttributeAsync("aria-expanded", "false");
        await Assertions.Expect(_pagina.Locator(".e-ddl.e-popup-open")).ToHaveCountAsync(0);

        // Con la lista abierta, Enter elige la opción marcada y el cursor se queda en la lista.
        await _pagina.Keyboard.PressAsync("Alt+ArrowDown");
        await Assertions.Expect(destino).ToHaveAttributeAsync("aria-expanded", "true");
        await _pagina.Keyboard.PressAsync("ArrowDown");
        await _pagina.Keyboard.PressAsync("Enter");
        await Assertions.Expect(destino).ToHaveAttributeAsync("aria-expanded", "false");
        await Assertions.Expect(destino).ToBeFocusedAsync();
        await Assertions.Expect(destino.Locator("input")).Not.ToHaveValueAsync("");
        _errores.Should().BeEmpty("la consola del navegador no debe traer errores");
    }

    [Fact]
    public async Task En_la_lista_de_una_linea_el_teclado_es_el_de_siempre()
    {
        // 036 (2026-12-16): dentro de una línea la lista es el select del navegador. Alt+↓ no se le puede quitar: es la tecla que lo abre.
        var unidad = _pagina.Locator("[data-catalogo='lineas'] select[aria-label='Unidad']").First;
        await unidad.FocusAsync();
        await _pagina.Keyboard.PressAsync("ArrowDown");
        await Assertions.Expect(unidad).ToHaveValueAsync("CAJA");
        await _pagina.Keyboard.PressAsync("b");
        await Assertions.Expect(unidad).ToHaveValueAsync("BULTO");
        await _pagina.WaitForTimeoutAsync(1500); // dos letras seguidas se buscan juntas, «bu»
        await _pagina.Keyboard.PressAsync("u");
        await Assertions.Expect(unidad).ToHaveValueAsync("UND");
        await _pagina.Keyboard.PressAsync("Enter");
        await Assertions.Expect(_pagina.Locator("#catalogo-linea-0-cantidad")).ToBeFocusedAsync();

        (await unidad.EvaluateAsync<bool>("s => s.dispatchEvent(new KeyboardEvent('keydown', { key: 'ArrowDown', altKey: true, bubbles: true, cancelable: true }))"))
            .Should().BeTrue("nadie cancela Alt+↓ sobre el select");
        _errores.Should().BeEmpty("la consola del navegador no debe traer errores");
    }

    /// <summary>Lo que recibe el cursor en una lista corta del kit: su envoltorio (role=combobox), no el input de adentro.</summary>
    private ILocator ListaDelCatalogo(ILocator zona, string rotulo) =>
        zona.Locator(".kit-campo").Filter(new()
        {
            Has = _pagina.Locator("label[for]", new() { HasTextRegex = new System.Text.RegularExpressions.Regex($@"^\s*{System.Text.RegularExpressions.Regex.Escape(rotulo)}\s*$") }),
        })
            .Locator(".e-ddl[role='combobox']");

    [Fact]
    public async Task En_la_tabla_de_datos_Enter_abre_la_fila_y_las_flechas_cambian_de_fila()
    {
        // 036 (hallazgo de la etapa 3): Enter bajaba a la fila siguiente; con AlAbrir abre la fila donde está el cursor, como el doble clic.
        var filas = _pagina.Locator("[data-catalogo='tabla-datos'] .e-gridcontent tr.e-row");
        var abierto = _pagina.Locator("[data-catalogo='tabla-datos'] [data-abierto]");
        await filas.Nth(2).Locator("td").Nth(1).ClickAsync();
        await _pagina.Keyboard.PressAsync("Enter");
        await Assertions.Expect(abierto).ToHaveTextAsync($"Abrió la ficha de {await filas.Nth(2).Locator("td").Nth(1).InnerTextAsync()}.");
        await Assertions.Expect(filas.Nth(2)).ToHaveAttributeAsync("aria-selected", "true");

        await _pagina.Keyboard.PressAsync("ArrowDown");
        await Assertions.Expect(filas.Nth(3)).ToHaveAttributeAsync("aria-selected", "true");
        await _pagina.Keyboard.PressAsync("Enter");
        await Assertions.Expect(abierto).ToHaveTextAsync($"Abrió la ficha de {await filas.Nth(3).Locator("td").Nth(1).InnerTextAsync()}.");
        _errores.Should().BeEmpty("la consola del navegador no debe traer errores");
    }

    private async Task AbrirYCapturarAsync(Capturas capturas, string boton, string selector, string nombre)
    {
        await _pagina.GetByRole(AriaRole.Button, new() { Name = boton, Exact = true }).ClickAsync();
        var dialogo = _pagina.Locator(selector);
        await Assertions.Expect(dialogo).ToBeVisibleAsync();
        // Syncfusion pone el foco en el primer campo (o en el diálogo) cuando termina de abrirlo, no cuando se ve: la primera vez
        // tarda más de un segundo. Antes de eso Esc le llega al botón que lo abrió, detrás del velo.
        await _pagina.WaitForFunctionAsync("s => document.querySelector(s)?.contains(document.activeElement)", selector);
        await _pagina.Mouse.MoveAsync(0, 0);
        await capturas.CompararAsync(dialogo, nombre);
        await _pagina.Keyboard.PressAsync("Escape");
        await Assertions.Expect(dialogo).ToBeHiddenAsync();
    }
}
