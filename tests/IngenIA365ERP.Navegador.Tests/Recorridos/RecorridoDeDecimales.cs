using System.Text.Json;
using System.Text.RegularExpressions;
using IngenIA365ERP.Navegador.Tests.Infraestructura;
using Microsoft.Playwright;
using Xunit.Abstractions;
using static Microsoft.Playwright.Assertions;

namespace IngenIA365ERP.Navegador.Tests.Recorridos;

/// <summary>
/// Lo común de los recorridos que comprueban la regla del dueño (2026-12-15): el punto es siempre decimal. Con el campo numérico de
/// Syncfusion «1.5» quedaba en 15, sin aviso. En cada campo se escribe «1.5», «1500», «1,5» y «50.000», y en cada formulario se
/// comprueba lo que sale hacia el servidor y que con algo sin entender no se guarda.
/// </summary>
public abstract class RecorridoDeDecimales(ProductoCompleto producto, ITestOutputHelper salida, string nombre) : Recorrido(producto, salida, nombre)
{
    protected ILocator Contenido => Pagina.Locator(".erp-content");

    /// <summary>Los cuatro casos de la regla. El campo queda con 1,5, que es lo que después se busca en la petición.</summary>
    protected async Task ComprobarAsync(string donde, ILocator campo, int decimales, bool maximo = false)
    {
        var unoYMedio = "1." + "5".PadRight(decimales, '0');
        await EscribirAsync(campo, "7");   // Otro campo de la pantalla puede compartir el valor: con el mismo, quedaría escrito tal cual.
        await QuedaAsync("1.5", unoYMedio, null);
        await QuedaAsync("1500", "1500", maximo ? "El valor máximo es 100." : null);
        await QuedaAsync("1,5", unoYMedio, null);
        await QuedaAsync("50.000", decimales >= 3 ? "50" : "50.000", decimales >= 3 ? null : "si son miles, escriba 50000");
        await QuedaAsync("1.5", unoYMedio, null);
        Salida.WriteLine($"{donde}: comprobado");

        async Task QuedaAsync(string escrito, string mostrado, string? motivo)
        {
            await EscribirAsync(campo, escrito);
            await Expect(campo).ToHaveValueAsync(mostrado);
            await MotivoAsync(campo, motivo);
        }
    }

    /// <summary>El motivo que el campo dice debajo, o ninguno.</summary>
    protected static async Task MotivoAsync(ILocator campo, string? motivo)
    {
        var aviso = campo.Locator("xpath=following-sibling::span[@role='alert']");
        if (motivo is null) await Expect(aviso).ToHaveCountAsync(0);
        else await Expect(aviso).ToContainTextAsync(motivo);
    }

    protected async Task EscribirAsync(ILocator campo, string texto)
    {
        // El campo vecino de Syncfusion termina de tomar el foco un instante después del Tab: se espera antes de volver, como una persona.
        await Task.Delay(150);
        await campo.FocusAsync();
        await Task.Delay(50);
        await Expect(campo).ToBeFocusedAsync();
        await TeclaAsync("Control+A");
        await DigitarAsync(texto, $"«{texto}»");
        await TeclaAsync("Tab");
    }

    /// <summary>Con algo sin entender, la pantalla avisa, devuelve el cursor al campo y no manda nada; luego el campo queda en 1,5.</summary>
    protected async Task NoGuardaSinEntenderAsync(ILocator campo, string escrito, Func<Task> guardar, string ruta)
    {
        await EscribirAsync(campo, escrito);
        await NoSaleAsync(guardar, ruta);
        await SeDetuvoAsync(campo, $"guardar con «{escrito}»");
        await EscribirAsync(campo, "1.5");
    }

    /// <summary>La pantalla se detuvo (valores.js) y dice el motivo que tiene el campo.</summary>
    protected async Task SeDetuvoAsync(ILocator campo, string paso)
    {
        var motivo = await campo.GetAttributeAsync("data-sin-entender");
        motivo.Should().NotBeNullOrEmpty($"{paso}: el campo debe decir por qué no entiende lo escrito");
        await NoSeHizoNadaAsync(campo, motivo!, paso);
    }

    protected async Task NoSaleAsync(Func<Task> accion, string ruta)
    {
        var salio = false;
        void Anotar(object? _, IRequest r) => salio |= r.Method is "POST" or "PUT" && r.Url.Contains(ruta, StringComparison.Ordinal);
        Pagina.Request += Anotar;
        await accion();
        await Task.Delay(700);
        Pagina.Request -= Anotar;
        salio.Should().BeFalse($"con un valor sin entender no se manda nada a {ruta}");
    }

    protected Task EnviaAsync(string boton, string ruta, params (string Campo, decimal Valor)[] esperado) =>
        EnviaAsync(() => BotonAsync(Dialogo, boton), ruta, esperado);

    protected async Task EnviaAsync(Func<Task> accion, string ruta, params (string Campo, decimal Valor)[] esperado)
    {
        IRequest peticion;
        try
        {
            peticion = await Pagina.RunAndWaitForRequestAsync(accion, r => r.Method is "POST" or "PUT" && r.Url.Contains(ruta, StringComparison.Ordinal) && r.PostData is not null);
        }
        catch (TimeoutException)
        {
            SinErrores();
            var avisos = string.Join(" | ", await Pagina.Locator(".e-toast").AllInnerTextsAsync()).Replace('\n', ' ');
            throw new Xunit.Sdk.XunitException($"No salió nada a {ruta}. Avisos en pantalla: «{avisos}».");
        }
        var cuerpo = JsonDocument.Parse(peticion.PostData!).RootElement;
        foreach (var (campo, valor) in esperado) Buscar(cuerpo, campo).Should().Be(valor, $"«{campo}» en {peticion.Method} {ruta}");
        Salida.WriteLine($"{ruta}: sale lo leído");
        await ListaAsync();
    }

    private static decimal? Buscar(JsonElement e, string campo) => e.ValueKind switch
    {
        JsonValueKind.Object => e.EnumerateObject().Select(p =>
            string.Equals(p.Name, campo, StringComparison.OrdinalIgnoreCase) && p.Value.ValueKind == JsonValueKind.Number ? p.Value.GetDecimal() : Buscar(p.Value, campo)).FirstOrDefault(v => v is not null),
        JsonValueKind.Array => e.EnumerateArray().Select(i => Buscar(i, campo)).FirstOrDefault(v => v is not null),
        _ => null,
    };

    /// <summary>El campo del diálogo cuyo rótulo contiene el texto.</summary>
    protected ILocator Campo(string rotulo) => Campo(Dialogo, rotulo);

    protected static ILocator Campo(ILocator donde, string rotulo) => donde.Locator(".campo", new() { HasText = rotulo }).Locator("input.campo-valor").First;

    /// <summary>El campo del diálogo cuyo rótulo empieza por el texto.</summary>
    protected ILocator CampoExacto(string rotulo) => CampoExacto(Dialogo, rotulo);

    protected ILocator CampoExacto(ILocator donde, string rotulo) =>
        donde.Locator(".campo", new() { Has = Pagina.Locator("label", new() { HasTextRegex = new Regex($@"^\s*{Regex.Escape(rotulo)}\b") }) }).Locator("input.campo-valor").First;

    protected static Task BotonAsync(ILocator donde, string texto) =>
        donde.Locator("button", new() { HasTextRegex = new Regex($@"^\s*{Regex.Escape(texto)}\s*$") }).First.ClickAsync();

    /// <summary>Abre un diálogo y espera a que tome el cursor: lo hace un instante después de aparecer.</summary>
    protected async Task AbrirAsync(string boton)
    {
        await BotonAsync(Contenido, boton);
        await DialogoAbiertoAsync(boton);
        await Task.Delay(300);
    }

    protected async Task ElegirPersonaAsync(ILocator donde, string documento)
    {
        await donde.Locator("input[id^='buscador-persona']").First.FocusAsync();
        await DigitarAsync(documento, "el documento");
        await Expect(Pagina.Locator(".lista-de-busqueda [role=option]")).ToHaveCountAsync(1);
        await TeclaAsync("Enter");
        await Expect(donde.Locator(".persona-chip").First).ToBeVisibleAsync();
        await ListaAsync();
    }

    protected async Task FilaAsync(string texto, string boton)
    {
        await ListaAsync();
        await Contenido.Locator("tr", new() { HasText = texto }).First.Locator(boton).First.ClickAsync();
        await ListaAsync();
    }

    /// <summary>Responde una consulta (GET) con la lista que el recorrido necesita; lo demás sigue a la API.</summary>
    protected Task PonerAsync(string ruta, object respuesta) =>
        Pagina.RouteAsync(new Regex(Regex.Escape(ruta) + @"(\?.*)?$"), r => r.Request.Method == "GET"
            ? r.FulfillAsync(new() { ContentType = "application/json", Body = JsonSerializer.Serialize(respuesta) })
            : r.FallbackAsync());

    /// <summary>Lo que se guarda en esos módulos no llega al servidor: el recorrido comprueba la petición y responde él.</summary>
    protected Task NoGuardarAsync(string modulos, Func<string, string> respuesta) =>
        Pagina.RouteAsync(new Regex($"/api/({modulos})/"), r => r.Request.Method is "POST" or "PUT"
            ? r.FulfillAsync(new() { ContentType = "application/json", Body = respuesta(r.Request.Url) })
            : r.FallbackAsync());
}
