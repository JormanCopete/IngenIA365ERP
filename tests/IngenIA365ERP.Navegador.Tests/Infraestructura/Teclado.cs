using Microsoft.Playwright;

namespace IngenIA365ERP.Navegador.Tests.Infraestructura;

/// <summary>
/// El guion de teclado de los recorridos: teclas sueltas, texto digitado y la ráfaga del lector de códigos de barras.
/// </summary>
public static class Teclado
{
    /// <summary>
    /// La ráfaga del lector: los caracteres con <paramref name="entreTeclasMs"/> entre uno y otro (el lector real manda uno cada
    /// 5 a 15 ms; <c>teclado.js</c> y <c>pos.js</c> la reconocen por debajo de 30 ms) y Enter al final. Las teclas salen a su
    /// ritmo SIN esperar a que la aplicación atienda la anterior, que es lo que hace un lector: si la pantalla es lenta, las
    /// teclas se encolan, no se frenan.
    /// </summary>
    public static async Task LectorAsync(IPage pagina, string codigo, int entreTeclasMs = 8)
    {
        var sesion = await pagina.Context.NewCDPSessionAsync(pagina);
        try
        {
            var envios = new List<Task>();
            var reloj = System.Diagnostics.Stopwatch.StartNew();
            var turno = 0;
            foreach (var caracter in codigo)
            {
                await EsperarHastaAsync(reloj, turno++ * entreTeclasMs);
                envios.Add(TeclaDeTextoAsync(sesion, caracter));
            }
            await EsperarHastaAsync(reloj, turno * entreTeclasMs);
            envios.Add(EnterAsync(sesion));
            await Task.WhenAll(envios);
        }
        finally
        {
            await sesion.DetachAsync();
        }
    }

    /// <summary>Digita como una persona rápida: una tecla cada <paramref name="entreTeclasMs"/>, esperando a que el navegador la reciba.</summary>
    public static Task DigitarAsync(IPage pagina, string texto, int entreTeclasMs = 40) =>
        pagina.Keyboard.TypeAsync(texto, new KeyboardTypeOptions { Delay = entreTeclasMs });

    public static Task TeclaAsync(IPage pagina, string tecla) => pagina.Keyboard.PressAsync(tecla);

    /// <summary>El campo donde quedó el cursor: su id o, si no tiene, su etiqueta y clases (para los mensajes de las pruebas).</summary>
    public static Task<string> FocoAsync(IPage pagina) => pagina.EvaluateAsync<string>("""
        () => {
          const e = document.activeElement;
          if (!e || e === document.body) return '(ninguno)';
          if (e.id) return '#' + e.id;
          const nombre = e.getAttribute('aria-label') || e.getAttribute('name') || e.getAttribute('placeholder') || '';
          return e.tagName.toLowerCase() + (e.className ? '.' + String(e.className).trim().split(/\s+/).join('.') : '') + (nombre ? `[${nombre}]` : '');
        }
        """);

    private static async Task EsperarHastaAsync(System.Diagnostics.Stopwatch reloj, long ms)
    {
        var falta = ms - reloj.ElapsedMilliseconds;
        if (falta > 0) await Task.Delay((int)falta);
    }

    private static async Task TeclaDeTextoAsync(ICDPSession sesion, char caracter)
    {
        var texto = caracter.ToString();
        var (codigo, virtualKey) = CodigoDe(caracter);
        await sesion.SendAsync("Input.dispatchKeyEvent", new Dictionary<string, object>
        {
            ["type"] = "keyDown", ["key"] = texto, ["code"] = codigo, ["text"] = texto, ["unmodifiedText"] = texto,
            ["windowsVirtualKeyCode"] = virtualKey, ["nativeVirtualKeyCode"] = virtualKey,
        });
        await sesion.SendAsync("Input.dispatchKeyEvent", new Dictionary<string, object>
        {
            ["type"] = "keyUp", ["key"] = texto, ["code"] = codigo, ["windowsVirtualKeyCode"] = virtualKey, ["nativeVirtualKeyCode"] = virtualKey,
        });
    }

    private static async Task EnterAsync(ICDPSession sesion)
    {
        await sesion.SendAsync("Input.dispatchKeyEvent", new Dictionary<string, object>
        {
            ["type"] = "keyDown", ["key"] = "Enter", ["code"] = "Enter", ["text"] = "\r", ["unmodifiedText"] = "\r",
            ["windowsVirtualKeyCode"] = 13, ["nativeVirtualKeyCode"] = 13,
        });
        await sesion.SendAsync("Input.dispatchKeyEvent", new Dictionary<string, object>
        {
            ["type"] = "keyUp", ["key"] = "Enter", ["code"] = "Enter", ["windowsVirtualKeyCode"] = 13, ["nativeVirtualKeyCode"] = 13,
        });
    }

    private static (string Codigo, int VirtualKey) CodigoDe(char c) => c switch
    {
        >= '0' and <= '9' => ($"Digit{c}", c),
        >= 'a' and <= 'z' => ($"Key{char.ToUpperInvariant(c)}", char.ToUpperInvariant(c)),
        >= 'A' and <= 'Z' => ($"Key{c}", c),
        '-' => ("Minus", 189),
        '*' => ("NumpadMultiply", 106),
        '.' => ("Period", 190),
        ' ' => ("Space", 32),
        _ => ("", 0),
    };
}
